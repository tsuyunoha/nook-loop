using System;
using System.Linq;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 畫面呼叫的功能
    class Api
    {
        readonly Runner runner;
        readonly Hotkeys hotkeys;
        readonly Recorder recorder;
        public Api(Runner runner, Hotkeys hotkeys, Recorder recorder)
        {
            this.runner = runner; this.hotkeys = hotkeys; this.recorder = recorder;
        }

        public object Call(string method, object[] a)
        {
            Func<int, string> s = i => (string)a[i];
            switch (method)
            {
                case "list":
                    return new Json
                    {
                        { "folders", MacroStore.Folders().Select(f => new Json
                            { { "name", f }, { "macros", MacroStore.Macros(f).Select(Item).ToArray() } }).ToArray() },
                        { "macros", MacroStore.Macros("").Select(Item).ToArray() }
                    };
                case "get": return MacroStore.Load(MacroStore.FilePath(s(0)));
                case "save":
                    Idle(s(0));
                    if (!System.IO.File.Exists(MacroStore.FilePath(s(0)))) throw new Exception("巨集檔已不存在");
                    MacroStore.Save(MacroStore.FilePath(s(0)), (Json)a[1]);
                    break;
                case "suspend": hotkeys.Suspended = (bool)a[0]; break;
                case "hotkey":
                    Idle(s(0));
                    string hotkey = Hotkeys.Normalize(s(1));
                    hotkeys.CheckAvailable(hotkey);
                    var macro = MacroStore.Load(MacroStore.FilePath(s(0)));
                    macro["hotkey"] = hotkey;
                    MacroStore.Save(MacroStore.FilePath(s(0)), macro);
                    break;
                case "windows": return WindowTitles();
                case "create": return MacroStore.Create(s(0), s(1));
                case "createFolder": MacroStore.CreateFolder(s(0)); break;
                case "rename": Idle(s(0)); return MacroStore.Rename(s(0), s(1));
                case "move": Idle(s(0)); return MacroStore.Move(s(0), s(1));
                case "delete": Idle(s(0)); MacroStore.Delete(s(0)); break;
                case "renameFolder": IdleFolder(s(0)); MacroStore.RenameFolder(s(0), s(1)); break;
                case "deleteFolder": IdleFolder(s(0)); MacroStore.DeleteFolder(s(0)); break;
                case "enable": MacroStore.Enable(s(0), (bool)a[1]); break;
                case "enableFolder":
                    foreach (string id in MacroStore.Macros(s(0))) MacroStore.Enable(id, (bool)a[1]);
                    break;
                case "config": return Look.Config();
                case "setConfig": Look.Save((Json)a[0]); break;
                case "fontData": return Look.FontData(s(0));
                case "removeFont": Look.RemoveFont(s(0)); break;
                case "importFont": return Look.ImportFont();
                case "openData": Look.OpenData(); break;
                case "exportBackup": return Look.Export();
                case "importBackup": return Look.Import();
                case "record": Idle(s(0)); recorder.Start(MacroStore.FilePath(s(0))); break;
                case "stopRecord": recorder.Stop(null); break;
                case "run": runner.Start(MacroStore.FilePath(s(0))); break;
                case "stop": runner.Stop(MacroStore.FilePath(s(0))); break;
                default: throw new Exception("未知的功能：" + method);
            }
            return null;
        }

        static string[] WindowTitles()
        {
            var titles = new System.Collections.Generic.List<string>();
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            Native.EnumWindows((hwnd, p) =>
            {
                var text = new System.Text.StringBuilder(512);
                Native.GetWindowText(hwnd, text, text.Capacity);
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != self && Native.IsWindowVisible(hwnd) && text.Length > 0) titles.Add(text.ToString());
                return true;
            }, IntPtr.Zero);
            return titles.Distinct().OrderBy(t => t).ToArray();
        }

        Json Item(string id)
        {
            var item = new Json
            {
                { "id", id }, { "name", id.Substring(id.IndexOf('/') + 1) }, { "hotkey", "" },
                { "enabled", false }, { "running", runner.IsRunning(MacroStore.FilePath(id)) },
                { "recording", recorder.IsRecording(MacroStore.FilePath(id)) }
            };
            try
            {
                var data = MacroStore.Load(MacroStore.FilePath(id));
                item["hotkey"] = MacroStore.Text(data, "hotkey", "");
                object enabled;
                item["enabled"] = data.TryGetValue("enabled", out enabled) && enabled is bool && (bool)enabled;
            }
            catch (Exception) { item["name"] += "（檔案損壞）"; }
            return item;
        }

        void Idle(string id)
        {
            if (runner.IsRunning(MacroStore.FilePath(id))) throw new Exception("巨集執行中，請先停止");
            if (recorder.IsRecording(MacroStore.FilePath(id))) throw new Exception("巨集錄製中，請先停止錄製");
        }

        void IdleFolder(string folder)
        {
            foreach (string id in MacroStore.Macros(folder)) Idle(id);
        }
    }
}
