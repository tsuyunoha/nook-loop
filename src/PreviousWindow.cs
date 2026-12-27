using System;
using System.Text;
using System.Threading;

namespace NookLoop
{
    // 切回使用本程式之前的那個視窗
    static class PreviousWindow
    {
        public static void Activate(IntPtr self)
        {
            IntPtr window = Find(self);
            if (window == IntPtr.Zero) return;
            Native.SetForegroundWindow(window);
            // 等到真的切換過去才開始，通常只要幾毫秒，最多等 0.3 秒
            for (int i = 0; i < 30 && Native.GetForegroundWindow() != window; i++) Thread.Sleep(10);
        }

        // 視窗是由上往下排的，本程式下面第一個看得到的就是上一個視窗
        static IntPtr Find(IntPtr self)
        {
            uint own, pid;
            Native.GetWindowThreadProcessId(self, out own);
            for (IntPtr hwnd = Native.GetWindow(self, 2); hwnd != IntPtr.Zero; hwnd = Native.GetWindow(hwnd, 2))
            {
                if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) continue;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == own) continue;
                int hidden;     // Windows 會保留一些看不見的 App 視窗
                if (Native.DwmGetWindowAttribute(hwnd, 14, out hidden, 4) == 0 && hidden != 0) continue;
                var title = new StringBuilder(256);
                Native.GetWindowText(hwnd, title, title.Capacity);
                if (title.Length > 0 && title.ToString() != "Program Manager") return hwnd;
            }
            return IntPtr.Zero;
        }
    }
}
