using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    class Runner
    {
        class Task { public Thread Thread; public ManualResetEvent Stop = new ManualResetEvent(false); }
        class Context
        {
            public IInput Input; public ManualResetEvent Stop; public int? X, Y;
            public bool Background; public string Title; public Action<string> Log;
            public double Speed = 1;   // 執行速度，只影響指令的等待和按住時間
            public readonly Dictionary<int, bool> Matched = new Dictionary<int, bool>();   // 判定結果有變才寫日誌
        }

        readonly Dictionary<string, Task> tasks = new Dictionary<string, Task>(StringComparer.OrdinalIgnoreCase);
        readonly Action<string> log;

        public Runner(Action<string> log) { this.log = log; }

        public Func<string, bool> Blocked;   // 正在錄製的巨集不可執行

        public void Start(string path)
        {
            if (Blocked != null && Blocked(path)) { log("這個巨集正在錄製中"); return; }
            lock (tasks)
            {
                if (tasks.ContainsKey(path)) { log("這個巨集已在執行中"); return; }
                var task = new Task();
                task.Thread = new Thread(() => Run(path, task.Stop)) { IsBackground = true };
                tasks[path] = task;
                task.Thread.Start();
            }
            if (Changed != null) Changed();
        }

        public Action Changed;   // 有巨集開始或結束時通知畫面

        public bool IsRunning(string path) { lock (tasks) return tasks.ContainsKey(path); }

        public void Stop(string path)
        {
            Task task;
            lock (tasks) if (tasks.TryGetValue(path, out task)) task.Stop.Set();
        }

        public void StopAll()
        {
            lock (tasks) foreach (var task in tasks.Values) task.Stop.Set();
        }

        // 關閉程式時用：等每個巨集放開按鍵
        public void Shutdown()
        {
            Thread[] threads;
            lock (tasks) threads = tasks.Values.Select(t => t.Thread).ToArray();
            StopAll();
            foreach (var thread in threads) thread.Join(2000);
        }

        void Run(string path, ManualResetEvent stop)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            var context = new Context { Stop = stop };
            Timer timer = null;
            Native.timeBeginPeriod(1);
            try
            {
                var macro = MacroStore.Load(path);
                name = MacroStore.Text(macro, "name", name);
                var commands = MacroStore.Commands(macro);
                if (commands.Length == 0) { log(name + "：沒有指令，已跳過"); return; }

                var repeat = MacroStore.Child(macro, "repeat");
                string mode = MacroStore.Text(repeat, "mode", "once");
                if (mode != "once" && mode != "interval" && mode != "loop" && mode != "timed")
                    throw new Exception("無效的重複方式：" + mode);
                double interval = MacroStore.Number(repeat, "interval", 30);

                string execution = MacroStore.Text(macro, "execution_mode", "background");
                context.Background = execution == "background";
                context.Title = MacroStore.Text(macro, "window_title", "");
                context.Speed = Math.Max(0.1, Math.Min(100, MacroStore.Number(macro, "speed", 1)));
                context.Log = message => log(name + "：" + message);
                if (execution == "foreground") context.Input = new ForegroundInput();
                else if (execution == "background") context.Input = new BackgroundInput(MacroStore.Text(macro, "window_title", ""));
                else throw new Exception("無效的執行模式：" + execution);

                log(name + "：開始");
                if (mode == "timed") timer = new Timer(_ => stop.Set(), null, Milliseconds(interval), Timeout.Infinite);

                while (!stop.WaitOne(0))
                {
                    RunOnce(context, commands);
                    if (mode == "once") break;
                    stop.WaitOne(mode == "interval" ? Milliseconds(interval) : 10);
                }
                log(name + (stop.WaitOne(0) ? "：已停止" : "：完成"));
            }
            catch (Exception error) { log(name + "：失敗 - " + error.Message); }
            finally
            {
                if (timer != null) timer.Dispose();
                try { if (context.Input != null) context.Input.ReleaseAll(); }
                catch (Exception error) { log(name + "：放開按鍵失敗 - " + error.Message); }
                Native.timeEndPeriod(1);
                lock (tasks) tasks.Remove(path);
                if (Changed != null) Changed();
            }
        }

        static void RunOnce(Context context, Json[] commands)
        {
            for (int i = 0; i < commands.Length && !context.Stop.WaitOne(0); i++)
            {
                if (MacroStore.Text(commands[i], "type", "") == "check")
                {
                    int rows = Math.Max(0, (int)MacroStore.Number(commands[i], "range_count", 0));
                    var inside = commands.Skip(i + 1).Take(rows).ToArray();
                    if (inside.Any(IsRange))
                        throw new Exception("判定執行裡面不能再放判定執行或範圍重複（第 " + (i + 1) + " 列）");
                    double score = Vision.Score(commands[i], context.Background, context.Title);
                    bool matched = score >= Vision.Threshold(commands[i]), last;
                    if (!context.Matched.TryGetValue(i, out last) || last != matched)
                        context.Log("第 " + (i + 1) + " 列判定" + (matched ? "符合" : "不符合") + "（相似度 " + Math.Floor(score) + "%）");
                    context.Matched[i] = matched;
                    if (matched)
                        foreach (var command in inside)
                        {
                            if (context.Stop.WaitOne(0)) break;
                            Execute(context, command);
                        }
                    else context.Stop.WaitOne(100);     // 無限循環時不要一直截圖
                    i += inside.Length;
                    continue;
                }
                if (MacroStore.Text(commands[i], "type", "") != "repeat_range") { Execute(context, commands[i]); continue; }

                int count = (int)MacroStore.Number(commands[i], "count", 1);
                int length = Math.Max(0, (int)MacroStore.Number(commands[i], "range_count", 0));
                var range = commands.Skip(i + 1).Take(length).ToArray();
                if (range.Any(IsRange))
                    throw new Exception("範圍重複裡面不能再放範圍重複或判定執行（第 " + (i + 1) + " 列）");

                for (int n = 0; n < count && range.Length > 0 && !context.Stop.WaitOne(0); n++)
                    foreach (var command in range)
                    {
                        if (context.Stop.WaitOne(0)) break;
                        Execute(context, command);
                    }
                i += range.Length;      // 跳過範圍，不再執行一次
            }
        }

        static bool IsRange(Json command)
        {
            string type = MacroStore.Text(command, "type", "");
            return type == "repeat_range" || type == "check";
        }

        static int Milliseconds(double seconds)
        {
            if (seconds < 0 || seconds > 2000000) throw new Exception("時間超出範圍：" + seconds);
            return (int)Math.Round(seconds * 1000);
        }

        static void Execute(Context context, Json command)
        {
            context.Input.Check();
            string type = MacroStore.Text(command, "type", "");
            string action = MacroStore.Text(command, "action", null);
            int duration = Milliseconds(MacroStore.Number(command, "duration", 0) / context.Speed);

            if (type == "wait") context.Stop.WaitOne(Milliseconds(MacroStore.Required(command, "seconds") / context.Speed));
            else if (type == "key")
            {
                if (action == null) { action = "tap"; duration = Milliseconds(MacroStore.Number(command, "hold_ms", 120) / 1000 / context.Speed); }
                var keys = Keys.Parse(MacroStore.Text(command, "key", ""));
                if (action != "tap" && action != "down" && action != "up") throw new Exception("未知的鍵盤操作：" + action);
                if (action != "up") foreach (int vk in keys) context.Input.KeyDown(vk);
                if (action != "up") context.Stop.WaitOne(action == "tap" ? Math.Max(30, duration) : duration);
                if (action != "down") foreach (int vk in keys.Reverse()) context.Input.KeyUp(vk);
            }
            else if (type == "mouse" || type == "click" || type == "move")
            {
                if (type == "move") action = "move";
                else if (action == null) { action = "tap"; if (type == "click") duration = Milliseconds(0.05 / context.Speed); }

                if (action == "current_click") { context.Input.ClickCurrent(); return; }
                if (action != "tap" && action != "down" && action != "up" && action != "move"
                    && action != "right_tap" && action != "right_down" && action != "right_up")
                    throw new Exception("未知的滑鼠操作：" + action);

                if (action == "up" || action == "right_up")
                {
                    if (context.X == null) throw new Exception("滑鼠放開前沒有可用的座標");
                }
                else
                {
                    context.X = (int)MacroStore.Required(command, "x");
                    context.Y = (int)MacroStore.Required(command, "y");
                }
                int x = context.X.Value, y = context.Y.Value;

                if (action == "move") context.Input.MouseMove(x, y);
                else if (action == "down") context.Input.MouseDown(x, y);
                else if (action == "up") { context.Stop.WaitOne(10); context.Input.MouseUp(x, y); }
                else if (action == "right_down") context.Input.RightDown(x, y);
                else if (action == "right_up") { context.Stop.WaitOne(10); context.Input.RightUp(x, y); }
                else if (action == "right_tap")
                {
                    context.Input.RightDown(x, y);
                    context.Stop.WaitOne(Math.Max(30, duration));
                    context.Input.RightUp(x, y);
                }
                else
                {
                    context.Input.MouseDown(x, y);
                    context.Stop.WaitOne(Math.Max(30, duration));
                    context.Input.MouseUp(x, y);
                }
            }
            else throw new Exception("未知的指令類型：" + type);
        }
    }
}
