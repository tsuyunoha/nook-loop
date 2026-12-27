// 放進遊戲裡的小元件：nook-loop 透過共享記憶體告訴遊戲「滑鼠在哪、哪些鍵按著」。
// 只改變這個遊戲看到的內容，不影響其他程式。欄位順序要和 GameHook.cs 相同。
#include <windows.h>
#include "minhook/include/MinHook.h"

typedef struct {
    volatile LONG ready;          // 0    1 就緒，負數是錯誤代碼
    volatile LONG cursorUntil;    // 4    假游標有效到什麼時候（GetTickCount）
    volatile LONG screenX, screenY, clientX, clientY;   // 8 12 16 20
    volatile LONG cursorWindow;   // 24
    volatile LONG keyWindow;      // 28   沒有按鍵按著時是 0
    volatile BYTE keys[256];      // 32
    volatile LONG heartbeat;      // 288  nook-loop 定時更新，停止更新 3 秒就當成已關閉
} Shared;

static Shared *data;

static HWND window(LONG value) { return (HWND)(INT_PTR)value; }
static BOOL cursorOn(void) { return (LONG)((DWORD)data->cursorUntil - GetTickCount()) > 0; }
static BOOL keysOn(void) { return data->keyWindow != 0 && GetTickCount() - (DWORD)data->heartbeat < 3000; }
static BOOL keyDown(int vk) { return vk >= 0 && vk < 256 && data->keys[vk] && keysOn(); }

static HWND (WINAPI *realForeground)(void);
static HWND (WINAPI *realActive)(void);
static HWND (WINAPI *realFocus)(void);
static BOOL (WINAPI *realGetCursor)(POINT *);
static BOOL (WINAPI *realToClient)(HWND, POINT *);
static BOOL (WINAPI *realSetCursor)(int, int);
static BOOL (WINAPI *realClip)(const RECT *);
static SHORT (WINAPI *realAsyncKey)(int);
static SHORT (WINAPI *realKey)(int);
static BOOL (WINAPI *realKeyboard)(BYTE *);

static HWND fakeWindow(HWND real)
{
    if (keysOn()) return window(data->keyWindow);
    return cursorOn() ? window(data->cursorWindow) : real;
}
static HWND WINAPI myForeground(void) { return fakeWindow(realForeground()); }
static HWND WINAPI myActive(void) { return fakeWindow(realActive()); }
static HWND WINAPI myFocus(void) { return fakeWindow(realFocus()); }

static BOOL WINAPI myGetCursor(POINT *point)
{
    BOOL result = realGetCursor(point);
    if (!point || !cursorOn()) return result;
    point->x = data->screenX;
    point->y = data->screenY;
    return TRUE;
}

static BOOL WINAPI myToClient(HWND hwnd, POINT *point)
{
    BOOL result = realToClient(hwnd, point);
    if (!point || !cursorOn() || hwnd != window(data->cursorWindow)) return result;
    point->x = data->clientX;
    point->y = data->clientY;
    return TRUE;
}

// 假游標有效時，不讓遊戲移動或限制真正的滑鼠
static BOOL WINAPI mySetCursor(int x, int y) { return cursorOn() ? TRUE : realSetCursor(x, y); }
static BOOL WINAPI myClip(const RECT *rect) { return rect && cursorOn() ? TRUE : realClip(rect); }

static SHORT WINAPI myAsyncKey(int vk) { SHORT real = realAsyncKey(vk); return keyDown(vk) ? (SHORT)0x8000 : real; }
static SHORT WINAPI myKey(int vk) { SHORT real = realKey(vk); return keyDown(vk) ? (SHORT)(real | 0x8000) : real; }
static BOOL WINAPI myKeyboard(BYTE *state)
{
    BOOL result = realKeyboard(state);
    if (result && state && keysOn())
        for (int vk = 0; vk < 256; vk++) if (data->keys[vk]) state[vk] |= 0x80;
    return result;
}

// Raw Input：nook-loop 送來的 WM_INPUT 帶記號 0x4E4Cxxxx（低 8 位是按鍵，0x100 延伸鍵，0x200 放開）
static UINT (WINAPI *realRaw)(HRAWINPUT, UINT, void *, UINT *, UINT);
static HANDLE keyboardDevice;

static UINT WINAPI myRaw(HRAWINPUT handle, UINT command, void *out, UINT *size, UINT headerSize)
{
    UINT_PTR mark = (UINT_PTR)handle;
    if ((mark & ~(UINT_PTR)0xFFFF) != 0x4E4C0000 || !size) return realRaw(handle, command, out, size, headerSize);
    UINT need = command == RID_HEADER ? sizeof(RAWINPUTHEADER) : sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD);
    if (!out) { *size = need; return 0; }
    if (*size < need) { *size = need; return (UINT)-1; }

    RAWINPUT input;
    ZeroMemory(&input, sizeof(input));
    int vk = mark & 0xFF, up = (mark & 0x200) != 0, extended = (mark & 0x100) != 0;
    input.header.dwType = RIM_TYPEKEYBOARD;
    input.header.dwSize = sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD);
    input.header.hDevice = keyboardDevice;
    input.data.keyboard.MakeCode = (USHORT)MapVirtualKeyW(vk, MAPVK_VK_TO_VSC);
    input.data.keyboard.Flags = (USHORT)((up ? RI_KEY_BREAK : RI_KEY_MAKE) | (extended ? RI_KEY_E0 : 0));
    input.data.keyboard.VKey = (USHORT)vk;
    input.data.keyboard.Message = up ? WM_KEYUP : WM_KEYDOWN;
    CopyMemory(out, &input, need);
    return need;
}

// 有些遊戲只認真的鍵盤裝置，借第一個來用
static void findKeyboard(void)
{
    RAWINPUTDEVICELIST list[64];
    UINT count = 64;
    UINT found = GetRawInputDeviceList(list, &count, sizeof(list[0]));
    if (found == (UINT)-1) return;
    for (UINT i = 0; i < found; i++)
        if (list[i].dwType == RIM_TYPEKEYBOARD) { keyboardDevice = list[i].hDevice; return; }
}

static int hook(const char *name, void *mine, void *real)
{
    void *target = (void *)GetProcAddress(GetModuleHandleW(L"user32.dll"), name);
    if (!target) return 0;
    return MH_CreateHook(target, mine, (void **)real) == MH_OK;
}

static LONG install(void)
{
    if (!LoadLibraryW(L"user32.dll")) return -2;
    if (MH_Initialize() != MH_OK) return -3;
    if (!hook("GetForegroundWindow", myForeground, &realForeground)) return -10;
    if (!hook("GetActiveWindow", myActive, &realActive)) return -11;
    if (!hook("GetFocus", myFocus, &realFocus)) return -12;
    if (!hook("GetCursorPos", myGetCursor, &realGetCursor)) return -13;
    if (!hook("ScreenToClient", myToClient, &realToClient)) return -14;
    if (!hook("SetCursorPos", mySetCursor, &realSetCursor)) return -15;
    if (!hook("ClipCursor", myClip, &realClip)) return -16;
    if (!hook("GetAsyncKeyState", myAsyncKey, &realAsyncKey)) return -17;
    if (!hook("GetKeyState", myKey, &realKey)) return -18;
    if (!hook("GetKeyboardState", myKeyboard, &realKeyboard)) return -19;
    findKeyboard();
    if (!hook("GetRawInputData", myRaw, &realRaw)) return -20;
    return MH_EnableHook(MH_ALL_HOOKS) == MH_OK ? 1 : -4;
}

static DWORD WINAPI start(void *unused)
{
    WCHAR name[64];
    wsprintfW(name, L"NookLoopHook_%lu", GetCurrentProcessId());
    HANDLE file = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, name);
    if (!file) return 1;
    data = (Shared *)MapViewOfFile(file, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Shared));
    if (!data) return 1;
    data->ready = install();
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, void *reserved)
{
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(self);
        HANDLE thread = CreateThread(NULL, 0, start, NULL, 0, NULL);
        if (thread) CloseHandle(thread);
    }
    return TRUE;
}
