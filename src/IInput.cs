namespace NookLoop
{
    interface IInput
    {
        void Check();               // 目標不存在時丟出錯誤
        void KeyDown(int vk);
        void KeyUp(int vk);
        void MouseDown(int x, int y);
        void MouseUp(int x, int y);
        void MouseMove(int x, int y);
        void RightDown(int x, int y);
        void RightUp(int x, int y);
        void ClickCurrent();
        void ReleaseAll();          // 放開所有還按著的按鍵和滑鼠
    }
}
