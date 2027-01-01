# 記帳儀表板（ExpenseDashboard）

把 iPhone 記帳 App **「天天記帳」**（僅 iOS）匯出的 CSV 匯入，在電腦瀏覽器上用圖表看自己的花費：每年花多少、每月花在哪裡、和去年比是多還是少。

- 📱 資料來源：[天天記帳 簡單 實用的記帳本（App Store）](https://apps.apple.com/tw/app/id954944283)
- 💻 在自己的電腦上執行，資料只存在本機（SQLite），不會上傳到任何地方
- 🌙 暗色介面、中文介面，手機瀏覽器也能看

![儀表板畫面：年度花費、每月花費長條與折線圖、每月小卡（虛構資料）](docs/images/dashboard.png)

## 功能

| 頁面 | 可以做什麼 |
|---|---|
| **儀表板** | 年度花費總額與「較去年同期」；1–12 月每月花費長條圖，可再疊加最多 5 條折線（某個類別、大類別、備註關鍵字或標籤的每月金額）；每月一張小卡，顯示總額、較上月、較去年同月、日均與大類別圓餅圖 |
| **匯出 CSV** | 在儀表板標題列下載目前年度的彙總表（每月 × 各大類別），可用 Excel 開啟；不含單筆明細 |
| **每月儀表板** | 點儀表板上的月卡片進入：該月總額與較上月／去年同月、每日花費長條與累計線（對照上個月的步調）、大類別分布（可展開看各類別）、單筆最高支出前 10 筆、全部支出（可搜尋備註、依日期與類別篩選，點圖上某一天或類別直接篩過去）；可切換上／下個月 |
| **交易明細** | 跨月份查單筆支出：依期間（某一年或自訂起訖日）、類別、帳戶篩選並搜尋備註，顯示筆數與合計 |
| **匯入 CSV** | 匯入「天天記帳」的匯出檔；重複匯入不會產生重複資料，在 App 裡修改過的紀錄會自動更新，並列出改了哪些欄位；可選擇同步刪除在 App 裡已刪掉的紀錄（會先預覽、確認後才刪） |
| **備註關鍵字** | 用備註裡的字自訂分類，例如把備註含「GPT」「CLAUDE CODE」的支出歸成「AI 服務」，再加到儀表板的折線圖 |
| **類別歸組** | 在 App 裡沒有大類別的類別，可以在這裡歸到某個大類別（既有的或新的），儀表板會一起計算；不會改到匯入的紀錄 |
| **每月預算** | 設定每個月全部支出或個別大類別的上限，月卡片與每月儀表板會顯示用了多少、是否超支 |
| **標籤彙總** | 依 App 的「標籤」欄位，列出每個標籤一年花了多少、每月多少 |

> 目前只統計**支出**；收入紀錄會被匯入，但不列入圖表。

## 支援的匯入格式

以 **「天天記帳」App 匯出的 CSV** 為準，新舊兩版格式都可以：

```
日期,類別,大類別,金額,幣別,成員,帳戶,標籤,備註,收支區分,上次更新,UUID
20250210,遊戲,,300,TWD,自己,現金,休閒,"Steam, 特價",支,2025-02-10 21:05:11,5E6F7081-...
```

- 舊版的「貨幣」欄、新版的「幣別」欄都認得；舊版沒有「標籤」欄也沒關係。
- 欄位順序不影響；格式有誤的列會略過，並告訴你是第幾行、哪裡錯。
- 其他記帳 App 的 CSV 只要欄位名稱與上面相同也能匯入，但沒有特別支援。

範例檔（虛構資料）：[`sample-export.csv`](tests/ExpenseDashboard.Tests/TestData/sample-export.csv)（舊版）、[`sample-export-v2.csv`](tests/ExpenseDashboard.Tests/TestData/sample-export-v2.csv)（新版）。

## 開始使用

需要 Windows 與 [ASP.NET Core Runtime 10（x64）](https://dotnet.microsoft.com/download/dotnet/10.0)；裝過 .NET 10 SDK 就已包含。

1. 下載 [`ExpenseDashboard.bat`](https://github.com/Blex01000001/ExpenseDashboard/releases/latest/download/ExpenseDashboard.bat)，放在桌面或任何地方。Windows 第一次執行時可能會跳出安全性警告。
2. 雙擊它。程式會自動下載、啟動，並在瀏覽器開啟 `http://localhost:5290`。
3. 第一次會問要不要沿用原本的資料：把專案資料夾或舊的 `expenses.db` 拖進視窗按 Enter（會複製一份，原檔不動；要先停止正在執行的網站），或直接按 Enter 從空白開始。
4. 在「天天記帳」App 匯出 CSV，傳到電腦後，到左上角「**匯入 CSV**」選擇檔案。
5. 回到「**儀表板**」就能看到圖表。之後每次在 App 匯出新的檔案再匯入即可，舊資料會自動合併。

使用時讓 bat 的視窗開著，關掉視窗網站就停止。

### 自動更新

每次啟動時會檢查 GitHub 上的新版，有的話先下載並備份資料庫再啟動。沒有網路就用現有版本；新版無法啟動時，會還原資料並改用上一版。

### 資料位置

都在 `%LOCALAPPDATA%\ExpenseDashboard`（貼到檔案總管的網址列即可開啟）：

| 資料夾 | 內容 |
|---|---|
| `data` | 資料庫。關閉網站後複製整個資料夾就是完整備份；刪掉它，下次啟動會重新詢問要沿用哪份資料 |
| `backup` | 每次更新前的自動備份，保留最近 5 份 |
| `app` | 程式，保留目前與上一版 |

### 從原始碼執行（開發用）

需要 .NET 10 SDK：

```bash
dotnet run --project src/ExpenseDashboard.Web
```

或用 **Visual Studio 2026** 開啟 `ExpenseDashboard.slnx`，選 `https` 啟動設定後按 F5（Visual Studio 2022 不支援 .NET 10）。這樣執行時用的是另一個資料庫：`src/ExpenseDashboard.Web/App_Data/expenses.db`，與 bat 版不互通。

## 技術

.NET 10 Blazor Web App（Interactive Server）、EF Core + SQLite、[Blazor-ApexCharts](https://github.com/apexcharts/Blazor-ApexCharts)，測試使用 xUnit 與 bUnit：

```bash
dotnet test
```

開發說明見 [CLAUDE.md](CLAUDE.md)，已知限制與待辦見 [PROGRESS.md](PROGRESS.md)。

> 本專案與「天天記帳」App 開發者無關，只是讀取它的匯出檔。
