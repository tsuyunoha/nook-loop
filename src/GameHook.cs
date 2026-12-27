using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Threading;

namespace NookLoop
{
    // 用共享記憶體告訴遊戲裡的元件「滑鼠在哪、哪些鍵按著」。欄位位置要和 hook/hook.c 相同
    class GameHook
    {
        static readonly Dictionary<uint, GameHook> hooks = new Dictionary<uint, GameHook>();
        readonly MemoryMappedViewAccessor view;
        readonly MemoryMappedFile file;
        readonly Timer heartbeat;
        readonly HashSet<int> pressed = new HashSet<int>();

        GameHook(uint pid)
        {
            file = MemoryMappedFile.CreateOrOpen("NookLoopHook_" + pid, 4096);
            view = file.CreateViewAccessor();
            // 清掉上次不正常關閉時留下的按鍵
            view.Write(28, 0);
            for (int vk = 0; vk < 256; vk++) view.Write(32 + vk, (byte)0);
            Beat();
            // 本程式意外關閉時，遊戲會在 3 秒後自動放開按鍵
            heartbeat = new Timer(_ => Beat(), null, 500, 500);
        }

        void Beat() { view.Write(288, Environment.TickCount); }

        public static GameHook Attach(uint pid)
        {
            lock (hooks)
            {
                GameHook hook;
                if (!hooks.TryGetValue(pid, out hook)) hooks[pid] = hook = new GameHook(pid);
                Injector.Load(pid);
                for (int i = 0; i < 100 && hook.view.ReadInt32(0) == 0; i++) Thread.Sleep(50);
                int ready = hook.view.ReadInt32(0);
                if (ready != 1) throw new Exception("遊戲元件無法啟動（代碼 " + ready + "），請重新開啟遊戲再試");
                return hook;
            }
        }

        public void SetCursor(IntPtr window, int screenX, int screenY, int x, int y, int milliseconds)
        {
            lock (pressed)
            {
                view.Write(8, screenX); view.Write(12, screenY);
                view.Write(16, x); view.Write(20, y);
                view.Write(24, (int)window.ToInt64());
                view.Write(4, unchecked(Environment.TickCount + milliseconds));
            }
        }

        public void SetKey(IntPtr window, int vk, bool down)
        {
            lock (pressed)      // 可能有好幾個巨集同時操作同一個遊戲
            {
                if (down) pressed.Add(vk); else pressed.Remove(vk);
                view.Write(32 + vk, (byte)(down ? 1 : 0));
                view.Write(28, pressed.Count > 0 ? (int)window.ToInt64() : 0);
            }
        }
    }
}
