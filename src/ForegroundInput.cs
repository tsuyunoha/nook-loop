using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace NookLoop
{
    class ForegroundInput : IInput
    {
        readonly List<int> held = new List<int>();
        bool mouseHeld, rightHeld;

        public void Check() { }

        public void KeyDown(int vk) { held.Add(vk); SendKey(vk, false); }

        public void KeyUp(int vk) { SendKey(vk, true); held.Remove(vk); }

        public void MouseMove(int x, int y)
        {
            if (!Native.SetCursorPos(x, y)) throw new Exception("無法移動滑鼠（遊戲可能需要系統管理員身分）");
        }

        public void MouseDown(int x, int y) { MouseMove(x, y); mouseHeld = true; SendMouse(0x0002); }

        public void MouseUp(int x, int y) { MouseMove(x, y); SendMouse(0x0004); mouseHeld = false; }

        public void RightDown(int x, int y) { MouseMove(x, y); rightHeld = true; SendMouse(0x0008); }

        public void RightUp(int x, int y) { MouseMove(x, y); SendMouse(0x0010); rightHeld = false; }

        public void ClickCurrent()
        {
            mouseHeld = true;
            SendMouse(0x0002);
            Thread.Sleep(30);       // 很短的固定按住時間
            SendMouse(0x0004);
            mouseHeld = false;
        }

        public void ReleaseAll()
        {
            foreach (int vk in held.AsEnumerable().Reverse().ToArray()) KeyUp(vk);
            if (mouseHeld) { SendMouse(0x0004); mouseHeld = false; }
            if (rightHeld) { SendMouse(0x0010); rightHeld = false; }
        }

        void SendKey(int vk, bool up)
        {
            uint flags = 0x0008;                        // SCANCODE
            if (Keys.IsExtended(vk)) flags |= 0x0001;   // EXTENDEDKEY
            if (up) flags |= 0x0002;                    // KEYUP
            var input = new Native.INPUT { type = 1 };
            input.key = new Native.KEYBDINPUT { scan = (ushort)Native.MapVirtualKey((uint)vk, 0), flags = flags };
            Send(input);
        }

        void SendMouse(uint flags)
        {
            var input = new Native.INPUT { type = 0 };
            input.mouse = new Native.MOUSEINPUT { flags = flags };
            Send(input);
        }

        static void Send(Native.INPUT input)
        {
            if (Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.INPUT))) != 1)
                throw new Exception("無法送出輸入（遊戲可能需要系統管理員身分）");
        }
    }
}
