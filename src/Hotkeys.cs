using System;
using System.Collections.Generic;
using System.Linq;

namespace NookLoop
{
    // 全域熱鍵。只註冊「已啟用」或「執行中」的巨集
    class Hotkeys
    {
        readonly Runner runner;
        readonly Func<IntPtr> window;
        readonly Action<string> log;
        readonly Dictionary<int, string> registered = new Dictionary<int, string>();
        readonly HashSet<string> failed = new HashSet<string>();
        public Func<string, bool> IsRecording = path => false;
        public Action<string> StopRecording;
        public bool Suspended;   // 正在輸入按鍵時暫停，畫面才收得到

        public Hotkeys(Runner runner, Func<IntPtr> window, Action<string> log)
        {
            this.runner = runner; this.window = window; this.log = log;
        }

        // 整理成固定順序，例如 CTRL+SHIFT+F9
        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var parts = text.ToUpperInvariant().Split('+').Select(p => p.Trim()).Distinct().ToList();
            var result = new[] { "CTRL", "ALT", "SHIFT" }.Where(parts.Remove).ToList();
            if (parts.Count != 1) throw new Exception("熱鍵要有一個一般按鍵，可搭配 CTRL、ALT、SHIFT");
            Keys.Parse(parts[0]);
            result.Add(parts[0]);
            return string.Join("+", result);
        }

        bool Register(int id, string hotkey)
        {
            var parts = hotkey.Split('+');
            uint modifiers = 0x4000;   // MOD_NOREPEAT
            foreach (var part in parts.Take(parts.Length - 1))
                modifiers |= part == "ALT" ? 1u : part == "CTRL" ? 2u : 4u;
            return Native.RegisterHotKey(window(), id, modifiers, (uint)Keys.Parse(parts.Last())[0]);
        }

        // 設定前先試，失敗就保留原本的熱鍵
        public void CheckAvailable(string hotkey)
        {
            if (hotkey.Length == 0 || registered.ContainsValue(hotkey)) return;
            if (!Register(9999, hotkey)) throw new Exception("熱鍵 " + hotkey + " 已被其他程式使用");
            Native.UnregisterHotKey(window(), 9999);
        }

        IEnumerable<string> AllMacros()
        {
            return MacroStore.Macros("").Concat(MacroStore.Folders().SelectMany(MacroStore.Macros));
        }

        // 回傳這個巨集的熱鍵；不需要註冊就回傳空字串
        string Active(string id, out bool enabled, out bool running)
        {
            enabled = running = false;
            try
            {
                string path = MacroStore.FilePath(id);
                var data = MacroStore.Load(path);
                object value;
                enabled = data.TryGetValue("enabled", out value) && value is bool && (bool)value;
                running = runner.IsRunning(path);
                return enabled || running || IsRecording(path) ? Normalize(MacroStore.Text(data, "hotkey", "")) : "";
            }
            catch (Exception) { return ""; }
        }

        public void Sync()
        {
            foreach (int id in registered.Keys) Native.UnregisterHotKey(window(), id);
            registered.Clear();
            if (Suspended) return;
            bool enabled, running;
            int next = 1;
            foreach (string hotkey in AllMacros().Select(m => Active(m, out enabled, out running)).Where(h => h != "").Distinct().ToArray())
            {
                if (Register(next, hotkey)) { registered[next++] = hotkey; failed.Remove(hotkey); }
                else if (failed.Add(hotkey)) log("熱鍵 " + hotkey + " 註冊失敗，可能被其他程式使用");
            }
        }

        // 有執行中的就全部停止，否則啟動所有已啟用的
        public void Press(int number)
        {
            string hotkey;
            if (!registered.TryGetValue(number, out hotkey)) return;
            // 錄製中巨集的熱鍵是「停止錄製」
            foreach (string id in AllMacros())
            {
                bool enabled, running;
                if (!IsRecording(MacroStore.FilePath(id)) || Active(id, out enabled, out running) != hotkey) continue;
                StopRecording(hotkey);
                return;
            }
            var stop = new List<string>();
            var start = new List<string>();
            foreach (string id in AllMacros())
            {
                bool enabled, running;
                if (Active(id, out enabled, out running) != hotkey) continue;
                if (running) stop.Add(MacroStore.FilePath(id));
                else if (enabled) start.Add(MacroStore.FilePath(id));
            }
            if (stop.Count > 0) stop.ForEach(runner.Stop);
            else start.ForEach(runner.Start);
        }
    }
}
