using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 錄製時右上角的小工具列。可以拖動，點了不會搶走目前視窗
    class RecordBar : Form
    {
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer timer = new Timer { Interval = 40 };
        readonly Font font = new Font("Microsoft JhengHei UI", 10f);
        readonly float scale;
        readonly Color text, line;
        readonly Rectangle button;
        readonly Action stop;
        Point grab;
        bool hover, pressed;

        public RecordBar(Action stop)
        {
            this.stop = stop;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;

            // 顏色跟著主題（和 style.css 的 --panel、--text、--line 一樣）
            string theme = MacroStore.Text((Json)Look.Config()["settings"], "theme", "night");
            string[] c = theme == "sea" ? new[] { "#1e2734", "#d9e1ea", "#344154" }
                : theme == "paper" ? new[] { "#fbf7ef", "#40382e", "#d8ccb8" }
                : theme == "celadon" || theme == "light" ? new[] { "#f7faf8", "#2f3b35", "#c6d3cb" }
                : new[] { "#2c302d", "#cfcdc4", "#454b46" };
            BackColor = ColorTranslator.FromHtml(c[0]);
            text = ColorTranslator.FromHtml(c[1]);
            line = ColorTranslator.FromHtml(c[2]);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Size = new Size(Px(224), Px(48));
            button = new Rectangle(Px(114), Px(8), Px(102), Px(32));
            var area = Screen.FromHandle(Native.GetForegroundWindow()).WorkingArea;
            Location = new Point(area.Right - Width - Px(16), area.Top + Px(96));

            timer.Tick += (s, e) => Invalidate();
            timer.Start();
            FormClosed += (s, e) => { timer.Dispose(); font.Dispose(); };
        }

        int Px(float value) { return (int)(value * scale); }

        // Windows 11：圓角和細外框
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2, border = line.R | line.G << 8 | line.B << 16;
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 紅燈：外圈光暈每兩秒呼吸一次
            float wave = (float)(1 - Math.Cos(clock.Elapsed.TotalSeconds * Math.PI)) / 2;
            var center = new PointF(Px(22), Height / 2f);
            Dot(g, center, Px(7) + wave * Px(6), Color.FromArgb((int)(100 - wave * 70), 0xF0, 0x52, 0x4F));
            Dot(g, center, Px(6), Color.FromArgb(0xF0, 0x52, 0x4F));

            var time = ((int)clock.Elapsed.TotalMinutes).ToString("00") + ":" + clock.Elapsed.Seconds.ToString("00");
            TextRenderer.DrawText(g, time, font, new Rectangle(Px(38), 0, Px(70), Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 淡紅色的停止按鈕
            var ink = Color.FromArgb(0x57, 0x1A, 0x1A);
            using (var path = Rounded(button, Px(10)))
            using (var fill = new SolidBrush(ColorTranslator.FromHtml(pressed ? "#e79797" : hover ? "#f7bdbd" : "#f2a9a9")))
                g.FillPath(fill, path);
            using (var square = Rounded(new Rectangle(button.X + Px(13), button.Y + Px(11), Px(10), Px(10)), Px(2)))
            using (var brush = new SolidBrush(Color.FromArgb(0xB3, 0x30, 0x2C)))
                g.FillPath(brush, square);
            TextRenderer.DrawText(g, "停止錄製", font, new Rectangle(button.X + Px(24), button.Y, button.Width - Px(26), button.Height), ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        static void Dot(Graphics g, PointF center, float radius, Color color)
        {
            using (var brush = new SolidBrush(color))
                g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        internal static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // 按鈕以外的地方可以拖動
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (button.Contains(e.Location)) pressed = true;
            else grab = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            hover = button.Contains(e.Location);
            Cursor = hover ? Cursors.Hand : Cursors.SizeAll;
            if (e.Button == MouseButtons.Left && !pressed) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool clicked = pressed && button.Contains(e.Location);
            pressed = false;
            if (clicked) stop();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = false; }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000;    // WS_EX_NOACTIVATE
                return p;
            }
        }
    }
}
