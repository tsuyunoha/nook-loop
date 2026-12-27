using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace NookLoop
{
    // 蓋一層很淡的視窗，點一下取得座標，Esc 取消
    static class CoordinatePicker
    {
        public static Point? Pick(bool background, string title)
        {
            var area = SystemInformation.VirtualScreen;
            var origin = Point.Empty;
            if (background)
            {
                var window = Find(title);
                if (Native.IsIconic(window)) Native.ShowWindow(window, 9);
                Native.SetForegroundWindow(window);
                Native.RECT rect;
                Native.GetClientRect(window, out rect);
                Native.ClientToScreen(window, ref origin);
                area = new Rectangle(origin.X, origin.Y, rect.right, rect.bottom);
                if (area.Width <= 0 || area.Height <= 0) throw new Exception("目標視窗沒有可選取的區域");
            }
            using (var overlay = new Form
            {
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = area,
                AutoScaleMode = AutoScaleMode.None, BackColor = Color.Black, Opacity = 0.15,
                TopMost = true, ShowInTaskbar = false, Cursor = Cursors.Cross, KeyPreview = true
            })
            {
                Point? result = null;
                overlay.Shown += (s, e) => { overlay.Bounds = area; overlay.Activate(); };
                overlay.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Escape) overlay.Close(); };
                overlay.MouseDown += (s, e) =>
                {
                    if (e.Button != MouseButtons.Left) return;
                    var at = Cursor.Position;
                    result = new Point(at.X - origin.X, at.Y - origin.Y);
                };
                // 放開才關閉，避免這次點擊傳到下面的視窗
                overlay.MouseUp += (s, e) => { if (result != null) overlay.Close(); };
                overlay.ShowDialog();
                return result;
            }
        }

        public static IntPtr Find(string title)
        {
            var found = new List<IntPtr>();
            Native.EnumWindows((hwnd, p) =>
            {
                var text = new StringBuilder(512);
                Native.GetWindowText(hwnd, text, text.Capacity);
                if (Native.IsWindowVisible(hwnd) && text.ToString() == title) found.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            if (title.Length == 0 || found.Count != 1) throw new Exception("找不到目標視窗，或有多個同名視窗");
            return found[0];
        }
    }
}
