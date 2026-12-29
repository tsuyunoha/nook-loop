# NookLoop 巨集循環

[繁體中文](README.md) | [English](README.en.md)

Windows 10/11 的鍵盤滑鼠錄製與重播工具。編輯或錄製一串操作，在前景或背景重複執行。

> **使用前請先確認遊戲或軟體的規定。** 部分遊戲禁止使用巨集，違反可能被停權，風險由使用者自行承擔。

## 功能展示

![NookLoop](docs/demo.png)

## 下載

[下載 NookLoop](https://github.com/tsuyunoha/nook-loop/releases/download/v2.1.0/NookLoop-windows-x64.zip)

## 安裝

1. 下載並解壓縮 ZIP 檔案。
2. 開啟 `NookLoop` 資料夾。
3. 執行 `NookLoop.exe`。

需要 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime（多數電腦已內建）。程式會要求系統管理員身分，才能把輸入送到以系統管理員執行的遊戲。

## 使用

1. 按「＋ 巨集」新增，選擇執行模式：
   - **前景執行**：操作目前的視窗，會佔用鍵盤滑鼠。
   - **背景執行**：選目標視窗，視窗被蓋住時也能操作。不是每個程式都支援。
2. 按「＋ 新增指令」手動編輯，或按「錄製」。
3. 選擇執行方式（單次、間隔重複、無限循環、限時），按「執行」。
4. 設定快捷鍵並勾選「啟用」後，可用快捷鍵啟動和停止。

指令類型：鍵盤、滑鼠左鍵、等待、範圍重複（把下面幾列重複數次）、判定執行（畫面上判定到文字、顏色或圖片，才執行下面幾列）。

判定執行需要 Windows 10/11。文字判定使用 Windows 內建的文字辨識。背景模式下目標視窗不能最小化。

錄製時可按右上角「停止錄製」或該巨集的快捷鍵停止。每次錄下來的指令會框在一起，可按「刪除這段錄製」整段移除。

左上方的齒輪是設定：四種主題、字體大小、字型（可匯入自己的）、執行日誌、備份匯出和匯入。顏色也可以直接改 `web/style.css` 最上面。

## 自己編譯

安裝 [.NET SDK](https://dotnet.microsoft.com/download)，雙擊 `build.bat`。成功後會自動開啟 `NookLoop.exe`。

## 舊版

用 Python 寫的舊版在 [nook-loop-old](https://github.com/tsuyunoha/nook-loop-old)。舊版的巨集檔可以直接放進 `Data/macros` 使用。

## 限制

- 滑鼠支援左鍵和右鍵。
- 按鍵支援 A–Z、0–9、F1–F12、方向鍵、SHIFT、CTRL、ALT、ENTER、SPACE、TAB、ESC、BACKSPACE、DELETE。
- 背景執行時，目標視窗標題要完全相符，而且只能有一個。
- 背景執行會把 `lib` 裡的元件放進目標程式，防毒軟體或遊戲防作弊可能攔截。

## 資料夾

| 位置 | 內容 |
|---|---|
| `Data` | 你的巨集和設定，更新時請保留 |
| `web` | 畫面外觀 |
| `lib` | 元件 |
| `src` | 原始碼 |

背景輸入元件使用 [MinHook](src/hook/minhook/LICENSE.txt)。

附帶字型採用 SIL Open Font License 1.1，見 [OFL.txt](web/fonts/OFL.txt)。
