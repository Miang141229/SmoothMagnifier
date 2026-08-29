# Smooth Magnifier

簡單、輕量的 Windows 螢幕區域放大器，適合放大影片或網頁的指定畫面。

![使用 Smooth Magnifier 放大影片畫面](0828.png)

![放大前的來源畫面](0828origin.png)

## 下載與執行

1. 從 GitHub 的 **Releases** 下載 `SmoothMagnifier.exe`（推薦）。
2. 直接雙擊 `SmoothMagnifier.exe` 開啟。

這個發行版本已包含 .NET 執行環境，**不需要安裝 .NET、SDK 或其他套件**。

若瀏覽器不允許下載 EXE，也可下載 `SmoothMagnifier-win-x64.zip`，解壓縮後再執行其中的 `SmoothMagnifier.exe`。

若 Windows 顯示 SmartScreen 警告，請先確認檔案是從本專案的 GitHub Release 下載，再按「更多資訊」→「仍要執行」。

## 使用方式

1. 按「選擇區域」，拖曳框選要放大的螢幕區域。
2. 用倍率滑桿調整 1.0×～6.0×；視窗會隨倍率自動調整大小。
3. 按「右下對齊」可把放大鏡貼齊螢幕右下角。
4. 工具列約 2.5 秒後會自動隱藏；將滑鼠移到視窗最上方可短暫叫出。
5. 工具列出現時，可拖曳空白處移動視窗；按「關閉」可結束程式。

程式預設永遠置頂。它會優先使用 Windows 的即時視窗縮圖，因此放大鏡可覆蓋在影片上方，仍持續顯示來源內容；不支援時則會使用螢幕擷取備援。

## 從原始碼執行

需要安裝 .NET 8 SDK，然後在此資料夾執行：

```powershell
dotnet run
```

## 支援平台

- Windows 10 / Windows 11（64 位元）
