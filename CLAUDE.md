# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 專案概要

poe2pricer-tw 是 [saxe78/poe2pricer](https://github.com/saxe78/poe2pricer) 的正體中文 fork：Path of Exile 2 的查價覆蓋程式（C#、.NET 10、WPF，僅 Windows）。它只讀取遊戲視窗的畫面，辨識物品後把 poe.ninja 與交易網站的價格畫在旁邊。

**不可違反的產品界線**：不對遊戲送出任何按鍵或點擊、不讀寫遊戲程式、不連線遊戲伺服器。對外連線的對象與內容都寫在 README 的「Trust」一節，新增連線時要一併更新。

## 常用指令

```powershell
dotnet build src/Poe2Pricer.App -c Release                      # 編譯
dotnet run --project tests/RitualReroll -c Release              # 祭祀視窗測試（要在 repo 根目錄執行，會讀 data/）
dotnet run --project tests/TradeLimits -c Release               # 交易網站限流測試（不會連網）
dotnet publish src/Poe2Pricer.App -c Release -r win-x64 --self-contained true -o <資料夾>
```

- 輸出在 `src/Poe2Pricer.App/bin/Release/net10.0-windows10.0.22621.0/`（README 寫的 19041 是舊的）。
- 測試專案是主控台程式，不是 xUnit，沒有篩選單一測試的參數，以專案為單位執行；每項印出 `PASS`／`FAIL`，結束碼是失敗數。它們不在 `Poe2Pricer.sln` 內，CI 也不會跑。
- 沒有另外設定 lint。
- 套件版本由 `packages.lock.json` 鎖定，發布流程以 locked mode 還原；更動套件時要一起提交 lock 檔。
- 註解提到的 `Poe2Pricer.Cli golden check`、`testdata/`、`docs/clean-room`、`tools/fenster_vergleich.py` 屬於原作者的私人環境，這個 repo 沒有。

### 用快照離線驗證

辨識相關的修改主要靠這個方法。遊戲中按 Ctrl+Alt+F 會在 `%LOCALAPPDATA%\poe2pricer\diagnostics` 存下 `.png` 與 `.json`（含當時設定、滑鼠位置、辨識結果與候選分數）。

```powershell
$env:POE2PRICER_GAME_LANGUAGE='zh-TW'; $env:POE2PRICER_GAME_POPUP='0.82'; $env:POE2PRICER_GAME_TEXTSIZE='extra_large'
poe2pricer.exe --render in.png out.png [之前的畫面.png ...]
poe2pricer.exe --render-settings out.png                        # 設定視窗；POE2PRICER_TAB、POE2PRICER_LANGUAGE 可選分頁與語言
```

- 三個環境變數要與快照 `.json` 的 `gameLanguage`、`popup`、`textSize` 一致，否則找不到說明框。
- 後面附加的圖是「之前的畫面」，會依序經過 Glance／Follow，用來重現重骰、捲動等連續狀態。
- `--render` 會連 poe.ninja 抓價格，但預設不查交易網站：換界石、碑牌、殘骸寶石不會有價格。比對新舊版本時設 `POE2PRICER_TRADE=fixed`（固定價格，並印出查詢內容）；只有確認真實價格時才設 `=1`，而且一次一張。交易網站依 IP 限流，查太多會連使用者正在執行的程式一起被擋。
- `--render` 不帶滑鼠位置。需要滑鼠、連續畫面或固定價格時，寫一支引用 Core 專案的小程式，以 `GameCapture.Stored(圖, 滑鼠位置, ...)` 搭配 `LookAsync`／`FollowAsync`／`LabelAsync`（寫法參考 `tests/RitualReroll/RerollTests.cs`）。
- 快照是使用者的遊戲畫面，不要提交進 repo。

## 架構

三個專案：`Core`（擷取、辨識、查價、控制流程）、`Ui`（設定視窗的 View 與 ViewModel）、`App`（進入點、覆蓋層繪製、鍵盤 hook、系統匣、Velopack 更新）。

一次標價的流程：

1. `GameCapture`／`WindowCapture` 取得畫面，`GameView` 一律換算成高 1440 的參考畫面。Core 內的座標與 `Tuning` 的像素值都以此為準，不是螢幕像素。
2. `OverlayEngine` 是總控：熱鍵、自動掃描、Glance（預設 50 ms，只看視窗還在不在、有沒有變動）、Follow（每秒，重讀變動的部分）。輸入在它自己的執行緒依序處理，影像工作在 thread pool；隱藏或切頁前的舊結果以 `generation` 丟棄。
3. `GameWindows.Standard` 決定各種視窗的嘗試順序：祭祀、倉庫、殘骸、傳言、說明框。每種視窗實作 `IGameWindow`（找出並讀取）與不可變的 `IOpenWindow`（Glance → Follow → Label），檔案在 `Core/Windows/`。新增視窗從這裡著手。
4. `Pipeline` 持有所有辨識元件，由各視窗共用。
5. `Market/`：`NinjaClient` → `PriceBook`（poe.ninja 價格，以**英文名稱**為鍵），`TradeClient`（換界石、碑牌、寶石的交易網站即時價；`TradeLimit` 控制查詢次數，紀錄存檔並由多個程式共用），`IconStore`（物品圖示，有網域與檔案格式白名單）。
6. 結果是 `Scene`，由 App 的 `LabelLayer` 畫到覆蓋層。

各視窗的辨識方式不同：視窗本身以 `data/ui` 的遊戲圖案當錨點；祭祀物品比對 `data/catalog` 圖片；倉庫格比對 poe.ninja 圖示；殘骸、說明框用 Windows OCR；英文與德文傳言以手寫字型畫出後比對圖形，中文傳言則用 OCR。

祭祀視窗（`FavoursGameWindow`）的重點：

- 讀過的結果會保留，之後只比較每格與當初畫面的差異（`CellMemory`），不是每次重新辨識。
- 同圖異色的兆（`OmenGroups`）有顏色時以色相區分；變灰後無法從圖片分辨，顯示「!」，直到滑鼠或搖桿游標指著它、由說明框標題得知名稱（`TooltipResolver`）。

所有門檻集中在 `Core/Tuning.cs`，每個值都附量測依據。修改時要更新依據，並以快照驗證。

## 語言

- **介面語言**（`Texts`，`Core/Languages/Strings*.resx`）與**遊戲客戶端語言**（`GameLanguage`，讀自遊戲設定檔）是兩回事，不可混用。
- 新增介面文字要同時處理 en、de、ru、zh-TW 四個 resx；缺少的語言會退回英文。`{0:N0}` 等佔位符保持不變。俄文複數用 `_one`／`_few`／`_other`，其他語言用 `_one`／`_other`。
- 設定檔、查價與交易網站查詢一律用英文名稱，中文只用於顯示與比對畫面。
- Windows 中文 OCR 會在字之間插入空格，比對前要去除。按住 Alt 時，中文客戶端的說明框標題會變成英文，兩種都要能處理。
- 同一條詞綴常有多種中文寫法，全部保留在 `variants`（`data/names/zh-TW-ui.json`），辨識與搜尋文字都要涵蓋。
- 說明頁 `data/guide/README.html` 每段依語言並列，中文以 `tools/guide_zh.py` 抽出與併回。
- 記錄檔與診斷內容維持英文；程式碼註解沿用英文，並寫明原因與量測日期。

## 資料檔

`data/` 大多由 `tools/*.py` 產生，來源與用法寫在各腳本開頭；優先改腳本重新產生，不要手改輸出。遊戲改版後，倉庫頁若整頁不標價，通常是背景範本失效：在 `data/ui` 新增一張範本，並在 `stash-tabs.json` 以相同 `kind` 另加一筆，舊範本保留。

`Waystones/SearchRegex.cs` 有 clean-room 限制：只能依遊戲行為的描述與測試修改，不得參考或抄用其他搜尋文字工具的程式碼。

`data/names/zh-TW-expedition.json` 採 CC BY-NC-SA 3.0，不屬於 MIT；新增外部資料時要更新 `THIRD_PARTY_NOTICES.md`。

## 分支與發布

- 開發分支是 `tw`，追蹤 `origin/main`；`upstream` 是原作者的 repo。本機的 `main` 是舊備份，不可推送。
- 併入原作者更新用 `git merge upstream/main`；不要在 GitHub 按 Sync fork 的「Discard commits」，會丟掉所有中文修改。
- 版號只能是純數字三段：原作者版號加上自己的序號（根據 1.6.1 的第 1 版是 `1.6.101`）。帶 `-` 的後綴會變成測試版，安裝版收不到更新。
- 發布前同步修改 `Directory.Build.props`、`CHANGELOG.md`、`data/guide/README.html` 的版號。推送標籤 `v<版號>` 後，`release.yml` 會產生**草稿**發布，標籤與 props 版號不符時會失敗。
- 套件名稱（packId）是 `poe2pricer-tw`，更新來源指向本 fork；設定資料夾仍是 `%LOCALAPPDATA%\poe2pricer`，與原版共用。
