using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 判定執行：擷取畫面，比對文字、顏色、圖片
    static class Vision
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        // 背景模式抓目標視窗的內容區（被蓋住也可以），前景模式抓螢幕
        public static Bitmap Capture(bool background, string title, Rectangle area)
        {
            if (!background)
            {
                var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
                using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                return shot;
            }
            var window = CoordinatePicker.Find(title);
            if (Native.IsIconic(window)) throw new Exception("目標視窗最小化了，看不到畫面");
            Native.RECT rect;
            Native.GetClientRect(window, out rect);
            if (rect.right <= 0 || rect.bottom <= 0) throw new Exception("目標視窗沒有畫面");
            using (var full = new Bitmap(rect.right, rect.bottom, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(full))
                {
                    IntPtr hdc = g.GetHdc();
                    bool ok = PrintWindow(window, hdc, 3);   // 只抓內容區，包含硬體加速畫面
                    g.ReleaseHdc(hdc);
                    if (!ok) throw new Exception("無法擷取目標視窗的畫面");
                }
                area.Intersect(new Rectangle(0, 0, full.Width, full.Height));
                if (area.Width <= 0 || area.Height <= 0) throw new Exception("判定範圍超出目標視窗，請重新框選");
                return full.Clone(area, PixelFormat.Format32bppRgb);
            }
        }

        public static double Threshold(Json command)
        {
            string mode = MacroStore.Text(command, "mode", "text");
            return MacroStore.Number(command, "similarity", mode == "text" ? 80 : mode == "image" ? 95 : 90);
        }

        // 回傳相似度 0～100
        public static double Score(Json command, bool background, string title)
        {
            var region = MacroStore.Child(command, "region");
            if (!region.ContainsKey("w")) throw new Exception("判定執行還沒框選判定範圍");
            var area = new Rectangle((int)MacroStore.Required(region, "x"), (int)MacroStore.Required(region, "y"),
                (int)MacroStore.Required(region, "w"), (int)MacroStore.Required(region, "h"));
            string mode = MacroStore.Text(command, "mode", "text");
            if (mode == "image")
            {
                string image = MacroStore.Text(command, "image", "");
                if (image == "") throw new Exception("判定執行還沒框選圖片");
                using (var memory = new MemoryStream(Convert.FromBase64String(image)))
                using (var wanted = new Bitmap(memory))
                {
                    if (MacroStore.Text(command, "anywhere", "") == "True")     // 位置會移動：整個視窗（前景是整個螢幕）都找
                        area = background ? new Rectangle(0, 0, int.MaxValue, int.MaxValue) : SystemInformation.VirtualScreen;
                    else if (wanted.Size == area.Size) area.Inflate(Shift, Shift);
                    // 大小不同是舊的設定（範圍和截圖分開框），照舊在範圍裡找
                    using (var shot = Capture(background, title, area)) return ImageScore(shot, wanted);
                }
            }
            using (var shot = Capture(background, title, area))
            {
                if (mode == "color")
                {
                    string color = MacroStore.Text(command, "color", "");
                    if (color == "") throw new Exception("判定執行還沒選顏色");
                    return ColorScore(shot, ColorTranslator.FromHtml(color));
                }
                string text = Clean(MacroStore.Text(command, "text", ""));
                if (text == "") throw new Exception("判定執行還沒填文字");
                return TextScore(Clean(Read(shot)), text);
            }
        }

        static int[] Pixels(Bitmap image)
        {
            var data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var pixels = new int[image.Width * image.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            image.UnlockBits(data);
            return pixels;
        }

        // 範圍裡最接近的那一點
        static double ColorScore(Bitmap shot, Color wanted)
        {
            int best = int.MaxValue;
            foreach (int p in Pixels(shot))
            {
                int r = ((p >> 16) & 255) - wanted.R, g = ((p >> 8) & 255) - wanted.G, b = (p & 255) - wanted.B;
                best = Math.Min(best, r * r + g * g + b * b);
            }
            return 100 - Math.Sqrt(best) / Math.Sqrt(3 * 255 * 255) * 100;
        }

        static int Difference(int a, int b)
        {
            return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) + Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255))
                + Math.Abs((a & 255) - (b & 255));
        }

        const int Shift = 3;        // 圖片判定容許畫面偏移幾個像素
        const int SameColor = 90;   // 紅綠藍的差加起來在這以內，算同一個顏色

        // 先用抽樣點找最像的位置，再算整張有百分之幾的像素相同
        static double ImageScore(Bitmap shot, Bitmap wanted)
        {
            int w = wanted.Width, h = wanted.Height, width = shot.Width;
            if (w > width || h > shot.Height) throw new Exception("圖片超出目前的畫面，視窗大小可能變了，請重新框選");
            int[] screen = Pixels(shot), template = Pixels(wanted);
            int step = Math.Max(1, template.Length / 199);
            int best = int.MaxValue, at = 0;
            for (int y = 0; y <= shot.Height - h; y++)
                for (int x = 0; x <= width - w; x++)
                {
                    int sum = 0;
                    for (int i = 0; i < template.Length && sum < best; i += step)
                        sum += Difference(screen[(y + i / w) * width + x + i % w], template[i]);
                    if (sum < best) { best = sum; at = y * width + x; }
                }
            int same = 0;
            for (int i = 0; i < template.Length; i++)
                if (Difference(screen[at + i / w * width + i % w], template[i]) <= SameColor) same++;
            return same * 100.0 / template.Length;
        }

        static string Clean(string text)
        {
            return new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        }

        // 要找的字和畫面上最像的一段差幾個字
        static double TextScore(string seen, string wanted)
        {
            var row = Enumerable.Range(0, wanted.Length + 1).ToArray();
            int best = wanted.Length;
            foreach (char c in seen)
            {
                int diagonal = row[0];
                for (int i = 1; i <= wanted.Length; i++)
                {
                    int old = row[i];
                    row[i] = Math.Min(diagonal + (wanted[i - 1] == c ? 0 : 1), Math.Min(row[i], row[i - 1]) + 1);
                    diagonal = old;
                }
                best = Math.Min(best, row[wanted.Length]);
            }
            return 100 - best * 100.0 / wanted.Length;
        }

        // ---- Windows 內建的文字辨識。用反射呼叫，編譯不用另外裝東西 ----
        static Type WinRt(string name, string assembly)
        {
            return Type.GetType(name + ", " + assembly + ", ContentType=WindowsRuntime", true);
        }

        static Type Bridge(string name)
        {
            return Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")
                .GetType(name, true);
        }

        static object Await(object operation, Type result)
        {
            var method = Bridge("System.WindowsRuntimeSystemExtensions").GetMethods().First(m => m.Name == "AsTask"
                && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            var task = (Task)method.MakeGenericMethod(result).Invoke(null, new[] { operation });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        static string Read(Bitmap shot)
        {
            // 放到背景執行緒做，才不會和畫面互相等待
            return Task.Run(() => Recognize(shot)).GetAwaiter().GetResult();
        }

        static string Recognize(Bitmap shot)
        {
            var engineType = WinRt("Windows.Media.Ocr.OcrEngine", "Windows.Foundation");
            var language = Activator.CreateInstance(WinRt("Windows.Globalization.Language", "Windows.Globalization"), "zh-Hant-TW");
            var engine = engineType.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { language })
                ?? engineType.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null);
            if (engine == null) throw new Exception("Windows 沒有安裝文字辨識，請到語言設定加裝「光學字元辨識」");

            // 小字放大後比較認得出來
            double scale = Math.Min(3.0, 2400.0 / Math.Max(shot.Width, shot.Height));
            int w = (int)(shot.Width * scale), h = (int)(shot.Height * scale);
            using (var large = new Bitmap(Math.Max(64, w + 32), Math.Max(64, h + 32)))
            using (var memory = new MemoryStream())
            {
                using (var g = Graphics.FromImage(large))
                {
                    g.Clear(shot.GetPixel(0, 0));
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(shot, new Rectangle(16, 16, w, h));
                }
                large.Save(memory, ImageFormat.Png);
                memory.Position = 0;
                var stream = Bridge("System.IO.WindowsRuntimeStreamExtensions").GetMethods()
                    .First(m => m.Name == "AsRandomAccessStream").Invoke(null, new object[] { memory });
                var decoderType = WinRt("Windows.Graphics.Imaging.BitmapDecoder", "Windows.Graphics");
                var create = decoderType.GetMethods().First(m => m.Name == "CreateAsync" && m.GetParameters().Length == 1);
                var decoder = Await(create.Invoke(null, new[] { stream }), decoderType);
                var bitmap = Await(decoderType.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes).Invoke(decoder, null),
                    WinRt("Windows.Graphics.Imaging.SoftwareBitmap", "Windows.Graphics"));
                var resultType = WinRt("Windows.Media.Ocr.OcrResult", "Windows.Foundation");
                var result = Await(engineType.GetMethod("RecognizeAsync").Invoke(engine, new[] { bitmap }), resultType);
                return (string)resultType.GetProperty("Text").GetValue(result, null);
            }
        }
    }

    // 先把畫面定格，再讓使用者在上面點顏色或框範圍。Esc 或右鍵取消
    class ScreenPick : Form
    {
        readonly Bitmap frozen;
        readonly bool point;
        Point start, end;
        bool dragging, done;

        ScreenPick(Bitmap frozen, Rectangle area, bool point)
        {
            this.frozen = frozen; this.point = point;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = area;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Shown += (s, e) => { Bounds = area; Activate(); };
        }

        Rectangle Selected()
        {
            var r = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            r.Intersect(new Rectangle(0, 0, frozen.Width, frozen.Height));
            return r;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImage(frozen, new Rectangle(0, 0, frozen.Width, frozen.Height));
            using (var pen = new Pen(Color.FromArgb(0xA3, 0xC4, 0xAA), 2))
            {
                g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
                if (dragging) g.DrawRectangle(pen, Selected());
            }
            string hint = point ? "點一下要判定的顏色（Esc 取消）" : "按住左鍵拖曳框選（Esc 取消）";
            var size = TextRenderer.MeasureText(hint, Font);
            var box = new Rectangle((Width - size.Width) / 2 - 8, 8, size.Width + 16, size.Height + 8);
            g.FillRectangle(Brushes.Black, box);
            TextRenderer.DrawText(g, hint, Font, box, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == System.Windows.Forms.Keys.Escape) Close();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            start = end = e.Location;
            dragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            end = e.Location;
            Invalidate();
        }

        // 放開才關閉，避免這次點擊傳到下面的視窗
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging || e.Button != MouseButtons.Left) return;
            end = e.Location;
            dragging = false;
            var r = Selected();
            done = point || (r.Width >= 4 && r.Height >= 4);
            if (done) Close(); else Invalidate();
        }

        static string Png(Bitmap image)
        {
            using (var memory = new MemoryStream())
            {
                image.Save(memory, ImageFormat.Png);
                return Convert.ToBase64String(memory.ToArray());
            }
        }

        // kind：region 判定範圍、color 顏色、image 圖片（同時回傳位置和截圖）。取消回傳 null
        public static Json Pick(string kind, bool background, string title)
        {
            var area = SystemInformation.VirtualScreen;
            var origin = area.Location;      // 存檔座標和定格畫面的差距
            var source = area;
            if (background)
            {
                var window = CoordinatePicker.Find(title);
                if (Native.IsIconic(window)) Native.ShowWindow(window, 9);
                Native.SetForegroundWindow(window);
                System.Threading.Thread.Sleep(300);
                Native.RECT rect;
                Native.GetClientRect(window, out rect);
                var corner = Point.Empty;
                Native.ClientToScreen(window, ref corner);
                area = new Rectangle(corner.X, corner.Y, rect.right, rect.bottom);
                source = new Rectangle(0, 0, rect.right, rect.bottom);
                origin = Point.Empty;
            }
            using (var frozen = Vision.Capture(background, title, source))
            using (var form = new ScreenPick(frozen, area, kind == "color"))
            {
                form.ShowDialog();
                if (!form.done) return null;
                if (kind == "color")
                {
                    var at = form.end;
                    var c = frozen.GetPixel(Math.Max(0, Math.Min(at.X, frozen.Width - 1)),
                        Math.Max(0, Math.Min(at.Y, frozen.Height - 1)));
                    return new Json { { "color", "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2") } };
                }
                var r = form.Selected();
                using (var part = frozen.Clone(r, PixelFormat.Format32bppRgb))
                {
                    double shrink = Math.Min(1.0, 240.0 / Math.Max(part.Width, part.Height));
                    using (var small = new Bitmap(part, Math.Max(1, (int)(part.Width * shrink)), Math.Max(1, (int)(part.Height * shrink))))
                    {
                        var region = new Json { { "x", r.X + origin.X }, { "y", r.Y + origin.Y }, { "w", r.Width }, { "h", r.Height },
                            { "preview", Png(small) } };
                        return kind == "image" ? new Json { { "region", region }, { "image", Png(part) } } : region;
                    }
                }
            }
        }
    }
}
