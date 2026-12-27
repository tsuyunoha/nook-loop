using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NookLoop
{
    // 蓋在主視窗邊緣的透明層，只畫一條平滑的圓角外框，把剪圓角的鋸齒蓋掉。滑鼠會穿透它
    class EdgeLine : Form
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct Blend { public byte op, flags, alpha, format; }

        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref Point position,
            ref Size size, IntPtr source, ref Point sourcePosition, int key, ref Blend blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        public EdgeLine()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                // LAYERED、TRANSPARENT（滑鼠穿透）、NOACTIVATE、TOOLWINDOW
                p.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80;
                return p;
            }
        }

        public void Draw(Rectangle bounds, int radius, Color color, float width)
        {
            using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                using (var pen = new Pen(color, width))
                using (var path = new GraphicsPath())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float half = width / 2, d = radius * 2 - width;
                    float right = bounds.Width - half - d, bottom = bounds.Height - half - d;
                    path.AddArc(half, half, d, d, 180, 90);
                    path.AddArc(right, half, d, d, 270, 90);
                    path.AddArc(right, bottom, d, d, 0, 90);
                    path.AddArc(half, bottom, d, d, 90, 90);
                    path.CloseFigure();
                    g.DrawPath(pen, path);
                }
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero), image = bitmap.GetHbitmap(Color.FromArgb(0));
                IntPtr old = SelectObject(dc, image);
                Point position = bounds.Location, zero = Point.Empty;
                var size = bounds.Size;
                var blend = new Blend { alpha = 255, format = 1 };
                UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref size, dc, ref zero, 0, ref blend, 2);
                SelectObject(dc, old);
                DeleteObject(image);
                DeleteDC(dc);
            }
        }
    }
}
