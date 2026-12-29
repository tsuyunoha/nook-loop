using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NookLoop
{
    class BackgroundInput : IInput
    {
        readonly IntPtr window;
        readonly List<int> held = new List<int>();
        readonly GameHook hook;
        bool mouseHeld, rightHeld, hasPoint;
        int lastX, lastY;

        public BackgroundInput(string title)
        {
            var found = new List<IntPtr>();
            Native.EnumWindows((hwnd, p) =>
            {
                var text = new StringBuilder(512);
                Native.GetWindowText(hwnd, text, text.Capacity);
                if (Native.IsWindowVisible(hwnd) && text.ToString() == title) found.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            if (title.Length == 0) throw new Exception("巨集沒有設定目標視窗");
            if (found.Count == 0) throw new Exception("找不到目標視窗：" + title);
            if (found.Count > 1) throw new Exception("有多個同名視窗：" + title);
            window = found[0];
            uint pid;
            Native.GetWindowThreadProcessId(window, out pid);
            hook = GameHook.Attach(pid);
        }

        public void Check()
        {
            if (!Native.IsWindow(window)) throw new Exception("目標視窗已關閉");
        }

        public void KeyDown(int vk)
        {
            if (held.Count == 0) PrepareKeyboard();
            held.Add(vk);
            hook.SetKey(window, vk, true);
            long param = KeyParam(vk);
            Post(0x0100, vk, param);
            PostRaw(vk, false);
            if ((vk >= '0' && vk <= '9') || (vk >= 'A' && vk <= 'Z') || vk == 0x20) Post(0x0102, vk, param);
        }

        public void KeyUp(int vk)
        {
            hook.SetKey(window, vk, false);
            Post(0x0101, vk, KeyParam(vk) | (1L << 30) | (1L << 31));
            PostRaw(vk, true);
            held.Remove(vk);
            // 放開後虛擬游標再留一下，慢一拍處理按鍵的遊戲才仍然認得自己在前景
            if (held.Count == 0 && !mouseHeld && !rightHeld) Fake(lastX, lastY, 500);
        }

        // 很多遊戲要「滑鼠在自己視窗裡、自己在前景」才收鍵盤，所以按鍵前做和滑鼠一樣的準備
        void PrepareKeyboard()
        {
            if (!hasPoint)
            {
                // 巨集還沒用過滑鼠：虛擬游標放在遊戲畫面中央
                Native.RECT rect;
                if (Native.GetClientRect(window, out rect)) { lastX = rect.right / 2; lastY = rect.bottom / 2; }
                hasPoint = true;
            }
            Fake(lastX, lastY, 600000);
            Post(0x0200, Buttons(), Point(lastX, lastY));          // WM_MOUSEMOVE
            if (Native.GetForegroundWindow() != window)
            {
                Post(0x001C, 1, 0);     // WM_ACTIVATEAPP
                Post(0x0006, 1, 0);     // WM_ACTIVATE
                Post(0x0007, 0, 0);     // WM_SETFOCUS
            }
            Thread.Sleep(30);           // 讓遊戲先處理完上面的訊息
        }

        public void MouseMove(int x, int y)
        {
            lastX = x; lastY = y; hasPoint = true;
            Fake(x, y, mouseHeld || rightHeld || held.Count > 0 ? 600000 : 400);
            Post(0x0200, Buttons(), Point(x, y));
        }

        // 移動訊息要帶上目前按著的滑鼠鍵
        int Buttons() { return (mouseHeld ? 1 : 0) | (rightHeld ? 2 : 0); }

        public void MouseDown(int x, int y)
        {
            MouseMove(x, y);
            Post(0x0006, 1, 0);
            Thread.Sleep(20);
            mouseHeld = true;
            Fake(x, y, 600000);      // 按住期間持續有效
            Post(0x0201, 1, Point(x, y));
        }

        public void MouseUp(int x, int y)
        {
            lastX = x; lastY = y; hasPoint = true;
            Fake(x, y, held.Count > 0 || rightHeld ? 600000 : 400);
            Post(0x0202, 0, Point(x, y));
            mouseHeld = false;
        }

        public void RightDown(int x, int y)
        {
            MouseMove(x, y);
            Post(0x0006, 1, 0);
            Thread.Sleep(20);
            rightHeld = true;
            Fake(x, y, 600000);
            Post(0x0204, 2, Point(x, y));      // WM_RBUTTONDOWN
        }

        public void RightUp(int x, int y)
        {
            lastX = x; lastY = y; hasPoint = true;
            Fake(x, y, held.Count > 0 || mouseHeld ? 600000 : 400);
            Post(0x0205, 0, Point(x, y));      // WM_RBUTTONUP
            rightHeld = false;
        }

        public void ClickCurrent() { throw new Exception("點擊目前位置只支援前景模式"); }

        public void ReleaseAll()
        {
            if (!Native.IsWindow(window)) return;
            foreach (int vk in held.AsEnumerable().Reverse().ToArray()) KeyUp(vk);
            if (mouseHeld) MouseUp(lastX, lastY);
            if (rightHeld) RightUp(lastX, lastY);
        }

        void Fake(int x, int y, int milliseconds)
        {
            var screen = new System.Drawing.Point(x, y);
            if (!Native.ClientToScreen(window, ref screen)) throw new Exception("無法轉換滑鼠座標");
            hook.SetCursor(window, screen.X, screen.Y, x, y, milliseconds);
        }

        // 有些遊戲用 Raw Input 讀鍵盤。送一個帶記號的 WM_INPUT，遊戲裡的元件認得記號後會填上按鍵內容
        void PostRaw(int vk, bool up)
        {
            uint mark = 0x4E4C0000u | (up ? 0x200u : 0u) | (Keys.IsExtended(vk) ? 0x100u : 0u) | (uint)vk;
            Post(0x00FF, 0, mark);
        }

        static long KeyParam(int vk)
        {
            long param = 1L | ((long)Native.MapVirtualKey((uint)vk, 0) << 16);
            return Keys.IsExtended(vk) ? param | (1L << 24) : param;
        }

        static long Point(int x, int y) { return ((long)(y & 0xFFFF) << 16) | (long)(x & 0xFFFF); }

        void Post(uint message, long wParam, long lParam)
        {
            if (Native.PostMessage(window, message, new IntPtr(wParam), new IntPtr(lParam))) return;
            if (Marshal.GetLastWin32Error() == 5) throw new Exception("權限不足，請用系統管理員身分執行本程式");
            throw new Exception("無法傳送視窗訊息");
        }
    }
}
