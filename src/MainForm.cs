using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    class MainForm : Form
    {
        readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly Runner runner;
        readonly Api api;
        readonly Recorder recorder;
        readonly Hotkeys hotkeys;
        readonly int edge;          // 視窗四邊可以拖拉縮放的寬度
        readonly int radius;        // 四個角的圓角大小
        EdgeLine outline;           // 平滑的圓角外框
        Color lineColor;

        public MainForm()
        {
            Text = "NookLoop";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Color.FromArgb(0x22, 0x27, 0x2E);
            float scale;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            edge = (int)(5 * scale);
            radius = (int)(16 * scale);
            Padding = new Padding(edge);
            // 寬度讓右側的滑鼠指令排成一行，高度讓設定加執行日誌放得下；都不超過螢幕
            var area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min((int)(1360 * scale), area.Width), Math.Min((int)(830 * scale), area.Height));
            MinimumSize = new Size((int)(800 * scale), (int)(480 * scale));
            StartPosition = FormStartPosition.CenterScreen;
            runner = new Runner(message => Notify("log", DateTime.Now.ToString("HH:mm:ss ") + message));
            runner.Changed = () =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => hotkeys.Sync()));
                Notify("changed", null);
            };
            hotkeys = new Hotkeys(runner, () => Handle, message => Notify("log", message));
            recorder = new Recorder(message => Notify("log", DateTime.Now.ToString("HH:mm:ss ") + message), () => Handle);
            recorder.Changed = () =>
            {
                runner.Changed();
                // 停止錄製後把本程式叫回前面
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(ComeBack));
            };
            runner.Blocked = recorder.IsRecording;
            hotkeys.IsRecording = recorder.IsRecording;
            hotkeys.StopRecording = recorder.Stop;
            api = new Api(runner, hotkeys, recorder);
            Controls.Add(view);
            Load += (s, e) => { CutCorners(); TitleBar(Look.Config()); Start(); hotkeys.Sync(); };
            Shown += (s, e) => { outline = new EdgeLine(); Outline(true); };
            FormClosing += (s, e) => { recorder.Stop(null); runner.Shutdown(); };
        }

        // 視窗外框和上緣跟著主題。顏色要和 style.css 的 --bg 一樣
        void TitleBar(Json config)
        {
            var settings = (Json)config["settings"];
            string theme = MacroStore.Text(settings, "theme", "night");
            int dark = theme == "night" || theme == "sea" || theme == "dark" ? 1 : 0;
            Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            BackColor = ColorTranslator.FromHtml(theme == "sea" ? "#161d27" : theme == "paper" ? "#f3ede2"
                : theme == "celadon" || theme == "light" ? "#ebf0ed" : "#232624");
            lineColor = ColorTranslator.FromHtml(theme == "sea" ? "#344154" : theme == "paper" ? "#d8ccb8"
                : theme == "celadon" || theme == "light" ? "#c6d3cb" : "#454b46");
            Outline(true);
        }

        // 讓外框跟著主視窗
        void Outline(bool redraw = false)
        {
            if (outline == null || outline.IsDisposed) return;
            if (!Visible || WindowState != FormWindowState.Normal) { outline.Hide(); return; }
            if (!outline.Visible) outline.Show(this);
            if (redraw || outline.Size != Size) outline.Draw(Bounds, radius, lineColor, radius / 10f);
            else outline.Location = Location;
        }

        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); Outline(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Outline(); }

        // 系統內建的圓角很小，所以自己把四個角剪成大圓角。最大化時不剪
        void CutCorners()
        {
            if (radius == 0) return;
            if (WindowState != FormWindowState.Normal) { Region = null; return; }
            // 留 1 像素給外框蓋住，鋸齒才不會露出來
            using (var path = RecordBar.Rounded(new Rectangle(1, 1, Width - 2, Height - 2), radius - 1))
                Region = new Region(path);
        }

        void ComeBack()
        {
            if (Native.IsIconic(Handle)) Native.ShowWindow(Handle, 9);      // 從最小化還原
            TopMost = true;         // 先置頂再取消，避免被目標視窗蓋住
            TopMost = false;
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        // 畫面上的縮到最小、最大化、關閉、拖動
        void WindowButton(string action)
        {
            if (action == "min") WindowState = FormWindowState.Minimized;
            else if (action == "max") WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal : FormWindowState.Maximized;
            else if (action == "drag") Drag();
            else if (action == "close") Close();
        }

        // 設定下方要顯示日誌、視窗不夠高時，暫時加高。height 是 0 就恢復原本的高度
        int grown;
        void FitHeight(int height)
        {
            if (WindowState != FormWindowState.Normal) return;
            var area = Screen.FromControl(this).WorkingArea;
            int original = Height - grown;
            int next = Math.Max(original, Math.Min(height, area.Height));
            grown = next - original;
            SetBounds(Left, Math.Max(area.Top, Math.Min(Top, area.Bottom - next)), Width, next);
        }

        // 做法跟按住系統標題列一樣，所以貼齊、拖離最大化都可以用
        void Drag()
        {
            int button = SystemInformation.MouseButtonsSwapped ? 2 : 1;
            if (Native.GetAsyncKeyState(button) >= 0) return;       // 已經放開了
            Native.ReleaseCapture();
            var at = Cursor.Position;
            Native.SendMessage(Handle, 0x00A1, (IntPtr)2, (IntPtr)((at.Y << 16) | (at.X & 0xFFFF)));   // WM_NCLBUTTONDOWN, HTCAPTION
        }

        protected override void OnResize(EventArgs e)
        {
            // 最大化時不需要拖拉邊緣
            Padding = new Padding(WindowState == FormWindowState.Maximized ? 0 : edge);
            base.OnResize(e);
            if (IsHandleCreated) { CutCorners(); Outline(); }
        }

        async void Start()
        {
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(Program.LibDir);
                string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NookLoop");
                var environment = await CoreWebView2Environment.CreateAsync(null, cache);
                await view.EnsureCoreWebView2Async(environment);
                // 讓 F5、Ctrl+P 等按鍵能輸入到按鍵欄
                view.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
                // 讓畫面上的標題列可以拖動視窗
                view.CoreWebView2.Settings.IsNonClientRegionSupportEnabled = true;
                view.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "nookloop.local", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web"), CoreWebView2HostResourceAccessKind.Allow);
                view.CoreWebView2.WebMessageReceived += Receive;
                view.CoreWebView2.Navigate("https://nookloop.local/index.html");
            }
            catch (Exception error)
            {
                MessageBox.Show("畫面無法啟動，請確認已安裝 Microsoft Edge WebView2 Runtime。\n" + error.Message);
                Close();
            }
        }

        void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            var message = (Json)serializer.DeserializeObject(e.WebMessageAsJson);
            string method = (string)message["method"];
            var args = (object[])message["args"];
            // 關閉視窗不能在這個事件裡做，也不用回覆
            if (method == "window" && (string)args[0] == "fit") BeginInvoke(new Action(() => FitHeight(Convert.ToInt32(args[1]))));
            else if (method == "window") BeginInvoke(new Action(() => WindowButton((string)args[0])));
            // 選座標會開新視窗，要等這個事件結束後再做
            else if (method == "pick") BeginInvoke(new Action(() => Reply(message["id"], () => Pick((string)args[0]))));
            // 判定執行的框選和測試
            else if (method == "grab") BeginInvoke(new Action(() => Reply(message["id"], () => Grab((string)args[0], (string)args[1]))));
            else if (method == "testCheck") BeginInvoke(new Action(() => Reply(message["id"], () => TestCheck((string)args[0], (Json)args[1]))));
            // 檔案視窗也要等這個事件結束後再開
            else if (method == "importFont" || method == "exportBackup" || method == "importBackup")
                BeginInvoke(new Action(() => Reply(message["id"], () =>
                {
                    var result = api.Call(method, args);
                    hotkeys.Sync();             // 匯入的巨集可能有啟用的熱鍵
                    TitleBar(Look.Config());
                    return result;
                })));
            else Reply(message["id"], () =>
            {
                if (method == "run") YieldFocus((string)args[0]);
                var result = api.Call(method, args);
                if (method == "setConfig") TitleBar(Look.Config());
                if (method != "list" && method != "get" && method != "windows") hotkeys.Sync();
                return result;
            });
        }

        void Reply(object id, Func<object> work)
        {
            var reply = new Json { { "id", id } };
            try { reply["result"] = work(); }
            catch (Exception error) { reply["error"] = error.Message; }
            view.CoreWebView2.PostWebMessageAsJson(serializer.Serialize(reply));
        }

        // 手動執行前景巨集時，先切回上一個視窗，按鍵才不會打在本程式上
        void YieldFocus(string macro)
        {
            var data = MacroStore.Load(MacroStore.FilePath(macro));
            if (MacroStore.Text(data, "execution_mode", "background") == "foreground") PreviousWindow.Activate(Handle);
        }

        object Pick(string macro)
        {
            var data = MacroStore.Load(MacroStore.FilePath(macro));
            Hide();
            try
            {
                var point = CoordinatePicker.Pick(MacroStore.Text(data, "execution_mode", "background") == "background",
                    MacroStore.Text(data, "window_title", ""));
                return point == null ? null : new Json { { "x", point.Value.X }, { "y", point.Value.Y } };
            }
            finally { Show(); Activate(); }
        }

        object Grab(string macro, string kind)
        {
            var data = MacroStore.Load(MacroStore.FilePath(macro));
            Hide();
            try
            {
                System.Threading.Thread.Sleep(300);     // 等本視窗消失，才不會被截進去
                return ScreenPick.Pick(kind, MacroStore.Text(data, "execution_mode", "background") == "background",
                    MacroStore.Text(data, "window_title", ""));
            }
            finally { Show(); Activate(); }
        }

        // 照目前畫面判定一次，方便調整相似度
        object TestCheck(string macro, Json command)
        {
            var data = MacroStore.Load(MacroStore.FilePath(macro));
            bool background = MacroStore.Text(data, "execution_mode", "background") == "background";
            if (!background) Hide();
            try
            {
                if (!background) System.Threading.Thread.Sleep(300);
                double score = Vision.Score(command, background, MacroStore.Text(data, "window_title", ""));
                double need = Vision.Threshold(command);
                return "相似度 " + Math.Floor(score) + "%（要達到 " + need + "%）：" + (score >= need ? "符合" : "不符合");
            }
            finally { if (!background) { Show(); Activate(); } }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0083 && m.WParam != IntPtr.Zero)     // WM_NCCALCSIZE
            {
                // 平常整個視窗都是畫面，沒有系統外框（才不會出現白邊）
                if (Native.IsZoomed(m.HWnd)) RemoveCaption(ref m); else m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == 0x0086) m.LParam = new IntPtr(-1);     // WM_NCACTIVATE：切換視窗時不要重畫系統外框
            if (m.Msg == 0x0312 && hotkeys != null) hotkeys.Press(m.WParam.ToInt32());   // WM_HOTKEY
            base.WndProc(ref m);
            if (m.Msg == 0x0084 && m.Result == (IntPtr)1) Edges(ref m);   // WM_NCHITTEST
        }

        // 最大化時拿掉系統標題列
        void RemoveCaption(ref Message m)
        {
            var before = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
            base.WndProc(ref m);
            var after = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
            // 最大化時視窗會超出螢幕一個外框的寬度，上面要扣回來
            after.top = before.top + (Native.IsZoomed(m.HWnd) ? after.left - before.left : 0);
            Marshal.StructureToPtr(after, m.LParam, false);
        }

        // 四邊和四個角可以拖拉縮放
        void Edges(ref Message m)
        {
            long position = m.LParam.ToInt64();
            var point = PointToClient(new Point((short)position, (short)(position >> 16)));
            if (WindowState == FormWindowState.Maximized) return;
            bool left = point.X < edge, right = point.X >= ClientSize.Width - edge;
            bool top = point.Y < edge, bottom = point.Y >= ClientSize.Height - edge;
            if (!(left || right || top || bottom)) return;
            // 角被剪圓了，角落的判定範圍要大一點
            int corner = radius * 2;
            left = point.X < corner; right = point.X >= ClientSize.Width - corner;
            bool atTop = point.Y < corner, atBottom = point.Y >= ClientSize.Height - corner;
            m.Result = (IntPtr)(atTop && left ? 13 : atTop && right ? 14 : atBottom && left ? 16 : atBottom && right ? 17
                : top ? 12 : bottom ? 15 : point.X < edge ? 10 : 11);
        }

        // 可從任何執行緒呼叫
        void Notify(string name, object data)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || view.CoreWebView2 == null) return;
                view.CoreWebView2.PostWebMessageAsJson(serializer.Serialize(new Json { { "event", name }, { "data", data } }));
            }));
        }
    }
}
