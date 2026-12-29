using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 把錄到的事件轉成指令
    static class RecordBuilder
    {
        const double Long = 0.3, Drag = 0.05, Step = 0.05;
        const int Jitter = 3;      // 移動在這個像素以內視為沒動（手抖）

        class Press { public int From, To; public bool Released; }
        class Item { public double Time, Length; public Json Command; }

        public static Json[] Build(List<RecordEvent> events, double end)
        {
            var presses = new List<Press>();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (!e.Down) continue;
                int up = events.FindIndex(i + 1, x => x.Kind == e.Kind && x.Code == e.Code && !x.Down);
                presses.Add(new Press { From = i, To = up < 0 ? events.Count : up, Released = up >= 0 });
            }

            var items = new List<Item>();
            foreach (var press in presses)
            {
                var down = events[press.From];
                double upTime = press.Released ? events[press.To].Time : end;   // 停止時還按著就補放開
                double held = upTime - down.Time;
                // 滑鼠按超過 0.05 秒而且有移動，就記錄路徑
                bool drag = down.Kind == RecordKind.Mouse && held > Drag && Moved(events, press);
                // 不到 0.3 秒，不是拖曳，也沒有和別的按鍵同時按著，才記成按下彈起
                bool tap = press.Released && held < Long && !drag
                    && !presses.Any(o => o != press && o.From < press.To && press.From < o.To);
                double length = tap ? Math.Max(0.03, held) : 0;
                double duration = tap ? Math.Round(held, 4) : 0;

                if (down.Kind == RecordKind.Key)
                {
                    string name = Keys.Name(down.Code);
                    Put(items, down.Time, length, Key(name, tap ? "tap" : "down", duration));
                    if (!tap) Put(items, upTime, 0, Key(name, "up", 0));
                    continue;
                }

                // 右鍵的操作名稱前面加 right_
                string side = down.Code == 1 ? "right_" : "";
                Put(items, down.Time, length, Mouse(side + (tap ? "tap" : "down"), down.At, duration));
                if (tap) continue;
                Point last = down.At, current = down.At;
                int next = press.From + 1;
                for (int n = 1; down.Time + n * Step < upTime; n++)
                {
                    double time = down.Time + n * Step;
                    for (; next < press.To && events[next].Time <= time; next++)
                        if (events[next].Kind == RecordKind.Move) current = events[next].At;
                    if (current == last) continue;
                    Put(items, time, 0, Mouse("move", current, 0));
                    last = current;
                }
                for (; next < press.To; next++)
                    if (events[next].Kind == RecordKind.Move) current = events[next].At;
                Point final = press.Released ? events[press.To].At : current;
                if (final != last) Put(items, upTime, 0, Mouse("move", final, 0));
                Put(items, upTime, 0, new Json { { "type", "mouse" }, { "action", side + "up" }, { "note", "" } });
            }

            var result = new List<Json>();
            double at = items.Count > 0 ? items.Min(i => i.Time) : 0;
            foreach (var item in items.OrderBy(i => i.Time))
            {
                double gap = Math.Round(item.Time - at, 4);
                if (gap > 0) result.Add(new Json { { "type", "wait" }, { "seconds", gap }, { "note", "" } });
                result.Add(item.Command);
                at = item.Time + item.Length;
            }
            return result.ToArray();
        }

        static bool Moved(List<RecordEvent> events, Press press)
        {
            Point start = events[press.From].At;
            for (int i = press.From + 1; i <= press.To && i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind != RecordKind.Key
                    && (Math.Abs(e.At.X - start.X) > Jitter || Math.Abs(e.At.Y - start.Y) > Jitter)) return true;
            }
            return false;
        }

        static void Put(List<Item> items, double time, double length, Json command)
        {
            items.Add(new Item { Time = time, Length = length, Command = command });
        }

        static Json Key(string key, string action, double duration)
        {
            return new Json { { "type", "key" }, { "key", key }, { "action", action }, { "duration", duration }, { "note", "" } };
        }

        static Json Mouse(string action, Point at, double duration)
        {
            return new Json { { "type", "mouse" }, { "x", at.X }, { "y", at.Y }, { "action", action },
                { "duration", duration }, { "note", "" } };
        }
    }
}
