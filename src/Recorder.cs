using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    enum RecordKind { Key, Mouse, Move }

    class RecordEvent { public double Time; public RecordKind Kind; public int Code; public bool Down; public Point At; }

    // 用鍵盤、滑鼠掛鉤錄製。要在主視窗的執行緒使用
    class Recorder
    {
        readonly Action<string> log;
        readonly Func<IntPtr> window;
        readonly List<RecordEvent> events = new List<RecordEvent>();
        readonly HashSet<int> held = new HashSet<int>();
        readonly Stopwatch clock = new Stopwatch();
        // 回呼函式要存在欄位裡，否則會被回收而當掉
        readonly Native.HookProc keyboardProc, mouseProc;
        IntPtr keyboardHook, mouseHook, target;
        RecordBar bar;
        string path;            // 正在錄的巨集檔，沒在錄是 null
        bool background, leftHeld, rightHeld, unsupported;
        Point lastPoint;

        public Action Changed;

        public Recorder(Action<string> log, Func<IntPtr> window)
        {
            this.log = log; this.window = window;
            keyboardProc = Keyboard; mouseProc = Mouse;
        }

        public bool IsRecording(string file) { return string.Equals(path, file, StringComparison.OrdinalIgnoreCase); }

        public void Start(string file)
        {
            if (path != null) throw new Exception("正在錄製中，請先停止");
            var data = MacroStore.Load(file);
            background = MacroStore.Text(data, "execution_mode", "background") == "background";
            if (background)
            {
                target = CoordinatePicker.Find(MacroStore.Text(data, "window_title", ""));
                if (Native.IsIconic(target)) Native.ShowWindow(target, 9);
                Native.SetForegroundWindow(target);
            }
            else PreviousWindow.Activate(window());

            events.Clear(); held.Clear();
            leftHeld = rightHeld = unsupported = false;
            clock.Restart();
            IntPtr module = Native.GetModuleHandle(null);
            keyboardHook = Native.SetWindowsHookEx(13, keyboardProc, module, 0);
            mouseHook = Native.SetWindowsHookEx(14, mouseProc, module, 0);
            if (keyboardHook == IntPtr.Zero || mouseHook == IntPtr.Zero) { Unhook(); throw new Exception("無法開始錄製"); }

            path = file;
            bar = new RecordBar(() => Stop(null));
            bar.Show();
            log("開始錄製");
        }

        // hotkey：用熱鍵停止時傳入，這組按鍵不錄進去
        public void Stop(string hotkey)
        {
            if (path == null) return;
            double end = clock.Elapsed.TotalSeconds;
            Unhook();
            if (bar != null) { bar.Close(); bar = null; }
            if (!string.IsNullOrEmpty(hotkey)) Remove(hotkey);
            string file = path;
            path = null;
            try
            {
                var added = RecordBuilder.Build(events, end);
                if (added.Length > 0) Append(file, added);
                log("錄製結束，新增 " + added.Length + " 個指令");
                if (unsupported) log("有不支援的按鍵（例如符號、Win、數字鍵盤），沒有錄下");
            }
            catch (Exception error) { log("錄製存檔失敗 - " + error.Message); }
            if (Changed != null) Changed();
        }

        void Unhook()
        {
            if (keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboardHook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            keyboardHook = mouseHook = IntPtr.Zero;
        }

        void Remove(string hotkey)
        {
            foreach (int vk in hotkey.Split('+').SelectMany(Keys.Parse))
            {
                int at = events.FindLastIndex(e => e.Kind == RecordKind.Key && e.Code == vk && e.Down);
                if (at < 0) continue;
                for (int i = events.Count - 1; i >= at; i--)
                    if (events[i].Kind == RecordKind.Key && events[i].Code == vk) events.RemoveAt(i);
            }
        }

        static void Append(string file, Json[] added)
        {
            var data = MacroStore.Load(file);
            var list = MacroStore.Commands(data).ToList();
            // 原有的範圍重複不可以把新錄的指令包進去
            for (int i = 0; i < list.Count; i++)
            {
                string type = MacroStore.Text(list[i], "type", "");
                if (type != "repeat_range" && type != "check") continue;
                int rest = list.Count - i - 1;
                if (MacroStore.Number(list[i], "range_count", 0) > rest) list[i]["range_count"] = rest;
            }
            // 同一次錄下來的指令做相同標記，畫面才能整段框起來、整段刪除
            string take = DateTime.Now.Ticks.ToString();
            foreach (var command in added) command["take"] = take;
            list.AddRange(added);
            data["commands"] = list.ToArray();
            MacroStore.Save(file, data);
        }

        IntPtr Keyboard(int code, IntPtr message, IntPtr info)
        {
            if (code >= 0)
            {
                var key = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(info);
                int msg = message.ToInt32();
                if ((key.flags & 0x10) == 0) Key((int)key.vk, msg == 0x100 || msg == 0x104);   // 忽略程式送出的
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, info);
        }

        void Key(int vk, bool down)
        {
            if (vk >= 0xA0 && vk <= 0xA5) vk = 0x10 + (vk - 0xA0) / 2;   // 左右 SHIFT、CTRL、ALT
            if (down)
            {
                if (held.Contains(vk)) return;          // 按住時 Windows 會重複送出
                IntPtr front = Native.GetForegroundWindow();
                if (background ? front != target : Own(front)) return;
                if (Keys.Name(vk) == null) { unsupported = true; return; }
                held.Add(vk);
            }
            else if (!held.Remove(vk)) return;
            Add(RecordKind.Key, vk, down, Point.Empty);
        }

        IntPtr Mouse(int code, IntPtr message, IntPtr info)
        {
            if (code >= 0)
            {
                var mouse = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(info);
                int msg = message.ToInt32();
                if ((mouse.flags & 0x01) == 0)
                {
                    // 左鍵的 Code 是 0，右鍵是 1
                    if (msg == 0x201 && Accept(mouse.pt)) { leftHeld = true; Add(RecordKind.Mouse, 0, true, Local(mouse.pt)); }
                    else if (msg == 0x204 && Accept(mouse.pt)) { rightHeld = true; Add(RecordKind.Mouse, 1, true, Local(mouse.pt)); }
                    else if (msg == 0x200 && (leftHeld || rightHeld)) Add(RecordKind.Move, 0, false, Local(mouse.pt));
                    else if (msg == 0x202 && leftHeld) { leftHeld = false; Add(RecordKind.Mouse, 0, false, Local(mouse.pt)); }
                    else if (msg == 0x205 && rightHeld) { rightHeld = false; Add(RecordKind.Mouse, 1, false, Local(mouse.pt)); }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, info);
        }

        void Add(RecordKind kind, int code, bool down, Point at)
        {
            if (kind != RecordKind.Key) lastPoint = at;
            events.Add(new RecordEvent { Time = clock.Elapsed.TotalSeconds, Kind = kind, Code = code, Down = down, At = at });
        }

        // 本程式的視窗（包含小工具列）不錄
        static bool Own(IntPtr hwnd)
        {
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            return pid == (uint)Process.GetCurrentProcess().Id;
        }

        bool Accept(Point screen)
        {
            IntPtr hit = Native.GetAncestor(Native.WindowFromPoint(screen), 2);
            if (!background) return !Own(hit);
            if (hit != target) return false;
            var origin = Point.Empty;
            Native.ClientToScreen(target, ref origin);
            Native.RECT rect;
            Native.GetClientRect(target, out rect);
            return new Rectangle(origin.X, origin.Y, rect.right, rect.bottom).Contains(screen);
        }

        // 背景模式換算成內容區座標
        Point Local(Point screen)
        {
            if (!background) return screen;
            var origin = Point.Empty;
            Native.ClientToScreen(target, ref origin);
            Native.RECT rect;
            Native.GetClientRect(target, out rect);
            return new Point(Math.Max(0, Math.Min(screen.X - origin.X, rect.right - 1)),
                Math.Max(0, Math.Min(screen.Y - origin.Y, rect.bottom - 1)));
        }
    }
}
