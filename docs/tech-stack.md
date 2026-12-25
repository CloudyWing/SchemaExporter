# 技術棧說明

本文件說明 SchemaExporter 所使用的特殊技術，包含各技術的概念介紹、在本專案中的用法，以及需要特別注意的細節。

---

## 目錄

- [專案組成](#專案組成)
- [Velopack — 自動更新框架](#velopack)
- [Blazor Hybrid — Desktop 介面](#blazor-hybrid)
- [CloudyWing.SpreadsheetExporter — Excel 匯出](#cloudywingspreadsheetexporter)
- [MinVer — 語意版號控制](#minver)
- [LoggerMessage — 高效能日誌](#loggermessage)
- [Dapper — 輕量 ORM](#dapper)
- [Testcontainers — 整合測試容器](#testcontainers)
- [CLI Console 主程式](#cli-console-主程式)

---

## 專案組成

- `src\SchemaExporter.Core`：核心函式庫，包含 provider、匯出流程、snapshot / diff、comment SQL、redaction 與診斷邏輯
- `src\SchemaExporter.Infrastructure`：Desktop 與 CLI 共用的使用者設定存取、舊版資料轉換、出廠設定範本與開啟資料夾服務
- `src\SchemaExporter.Desktop`：桌面程式 `CloudyWing.SchemaExporter.exe`，WPF Host 加 BlazorWebView（WebView2）與 Razor Components
- `src\SchemaExporter.Cli`：命令列程式 `CloudyWing.SchemaExporter.Cli.exe`，不依賴 WPF 與 WebView2
- `tests\SchemaExporter.Core.Tests`：Core 的 NUnit 測試
- `tests\SchemaExporter.Core.IntegrationTests`：Provider integration tests，透過 Testcontainers 啟動資料庫 fixture
- `tests\SchemaExporter.Infrastructure.Tests`：設定讀寫與相容性測試
- `tests\SchemaExporter.Cli.Tests`：CLI 參數、命令與子處理程序層級的 EXE 測試
- `tests\SchemaExporter.Desktop.Tests`：Desktop 狀態類別的測試，以及以 bUnit 驗證 Razor 元件繪製與互動的測試
- `tests\SchemaExporter.Desktop.UITests`：以 FlaUI 操作實際 Desktop 視窗的冒煙測試，以及啟動前的資料隔離檢查
- `tests\SchemaExporter.ProviderFixtures`：Provider integration tests 使用的 schema fixture scripts

### Desktop UI 冒煙測試

測試只啟動本機建置的 `CloudyWing.SchemaExporter.exe`，並使用暫存的資料目錄，不影響使用者設定；失敗時記錄受測視窗的內容與記錄檔。執行指令見 [README 的「建置與測試」](../README.md#建置與測試)，資料目錄的切換方式見 [WPF 主視窗承載 BlazorWebView](#wpf-主視窗承載-blazorwebview)。

---

## Velopack

### 概念

Velopack 是一個 Windows 應用程式打包與自動更新框架，用來取代 Squirrel.Windows。它負責建立安裝檔、檢查與下載新版本，以及套用更新後重新啟動。

### 本專案的接法

Desktop 透過 `CloudyWing.DesktopKit.Updates` 使用 Velopack，不直接參照 Velopack 套件。CLI 主程式不參照 Velopack。

| 項目 | 作法 |
| --- | --- |
| 安裝與解除安裝掛鉤 | `App` 建構式呼叫 `DesktopApp.Attach`，掛鉤在任何 UI 初始化之前執行。 |
| 更新來源 | `Hosting/DesktopServiceCollectionExtensions.cs` 以 `AddDesktopKitUpdates` 指定本專案的 GitHub Release，不含預發布版。 |
| 啟動時檢查 | `StartUpdateServiceOnStartup = true`，在背景檢查並下載。 |
| 套用時機 | 只在使用者按下「套用並重新啟動」時套用，`ApplyUpdateOnExit = false`。 |
| 匯出中不可套用 | `AddDesktopKitBusyUpdateApplyGate` 依忙碌協調器判定。 |
| 偏好 | 自動檢查與下載模式由 `FileUpdatePreferenceStore` 寫入 `updates.json`。 |
| 畫面 | 標題列的 `UpdateReadyIndicator` 與設定頁的 `UpdateSettingsPanel`。 |

套件行為的細節見 [DesktopKit 的軟體更新說明](https://github.com/CloudyWing/DesktopKit/blob/v0.3.0/docs/articles/updates.md)。

### 打包與發布

Velopack 套件同時包含 Desktop 與 CLI。Desktop 與 CLI 先分別 Publish 到不同資料夾，避免相依檔與 `appsettings.json` 互相覆寫，再組成以下 staging 目錄：

```text
artifacts/stage/
├── CloudyWing.SchemaExporter.exe      # Desktop（Velopack main exe）
├── appsettings.json
├── THIRD-PARTY-NOTICES.md
├── ...
└── tools/
    ├── CloudyWing.SchemaExporter.Cli.exe
    ├── appsettings.json
    └── THIRD-PARTY-NOTICES.md
```

`--packDir` 指向這個 staging 目錄，安裝後 CLI 位於安裝目錄的 `tools\` 子目錄。使用 Velopack CLI 打包：

```bash
# 安裝 Velopack CLI
dotnet tool install -g vpk

# 打包（從 staging 目錄建立安裝檔，tools/ 內的 CLI 一併打包）
vpk pack \
  --packId CloudyWing.SchemaExporter \
  --packVersion 1.0.0 \
  --packDir artifacts/stage/ \
  --mainExe CloudyWing.SchemaExporter.exe \
  --runtime win-x64 \
  --skipVeloAppCheck

# 上傳至 GitHub Releases（搭配 MinVer 版號）
vpk upload github \
  --repoUrl https://github.com/Owner/SchemaExporter \
  --token $GITHUB_TOKEN
```

`VelopackApp.Run()` 位於 DesktopKit 的組件內，`vpk pack` 對主程式入口組件的靜態檢查找不到它，因此需要 `--skipVeloAppCheck`。

實際的 Release workflow（`.github/workflows/release.yml`）以 `velopack-pack` action 完成相同步驟，另外將 CLI 發布結果壓縮為 `CloudyWing.SchemaExporter.Cli-<tag>-win-x64.zip` 一併上傳至 GitHub Release。

---

## Blazor Hybrid

### 概念

Blazor Hybrid 讓 Razor Component 在原生桌面應用程式內執行，畫面由內嵌的 WebView 呈現。元件直接在 .NET 處理序中執行，不經過 WebAssembly，也不需要本機 HTTP 伺服器，元件可以直接注入並呼叫一般的 .NET 服務。

本專案的 Desktop 主程式（`src/SchemaExporter.Desktop/`）以 WPF 視窗承載 `BlazorWebView`，由 `CloudyWing.DesktopKit.Hosting` 組裝啟動流程，底層使用 WebView2 呈現畫面。

### 專案設定

Desktop 專案使用 `Microsoft.NET.Sdk.Razor` SDK，並同時啟用 WPF：

```xml
<!-- SchemaExporter.Desktop.csproj -->
<Project Sdk="Microsoft.NET.Sdk.Razor">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows10.0.17763.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <!-- 沿用舊版主程式名稱，維持 Velopack 的 main-exe 與既有安裝的升級路徑。 -->
    <AssemblyName>CloudyWing.SchemaExporter</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="CloudyWing.DesktopKit.Hosting" Version="0.3.0" />
    <PackageReference Include="CloudyWing.DesktopKit.Updates.MudBlazor" Version="0.3.0" />
    <PackageReference Include="MudBlazor" Version="9.16.0" />
  </ItemGroup>
</Project>
```

`AssemblyName` 維持 `CloudyWing.SchemaExporter`，Velopack 的 main exe 與 PackId 都不變，既有安裝可以直接升級。

`TargetFramework` 指定 Windows SDK 版本 `10.0.17763.0`。`Microsoft.Web.WebView2.Wpf` 的 `WebView2CompositionControl` 參考 Windows SDK 投影組件 `Microsoft.Windows.SDK.NET` 與 `WinRT.Runtime`，TFM 只寫 `net10.0-windows` 時建置輸出不含這兩個組件，程式建立主視窗時會因找不到組件而結束。Desktop 的測試專案參考 Desktop 專案，TFM 使用相同的 Windows SDK 版本。

### WPF 主視窗承載 BlazorWebView

`App` 建構式呼叫 `DesktopApp.Attach`，傳入 `Hosting/DesktopAppOptionsFactory.cs` 建立的 `DesktopAppOptions`，主視窗、`BlazorWebView`、單一執行個體、視窗位置與 Generic Host 由 DesktopKit 建立。服務註冊集中在 `Hosting/DesktopServiceCollectionExtensions.cs`。開發人員工具只在 DEBUG 組態啟用。

使用者資料目錄指向 `%LocalAppData%\SchemaExporter`，與 CLI 讀取的設定檔相同，WebView2 使用者資料夾為其下的 `webview2`。環境變數 `DESKTOPKIT_USER_DATA_DIRECTORY` 為完整路徑時改用該目錄，供 UI 測試使用；此時單一執行個體名稱與正式安裝分開，不執行安裝掛鉤，更新引擎不連網。

### 白屏防護

WebView2 在工作階段解鎖、睡眠喚醒、顯示設定變更或處理序失敗後畫面可能變成空白。重建 WebView、還原路由與處理已知的圖形例外由 DesktopKit 的 `BlazorWebViewHost` 負責，重建無效時由 `DesktopApp` 重新啟動程式。觸發來源與行為見 [DesktopKit 的 WPF 宿主說明](https://github.com/CloudyWing/DesktopKit/blob/v0.3.0/docs/articles/wpf-host.md)。

### Razor Component 結構

| 檔案 | 說明 |
| --- | --- |
| `Components/App.razor` | 根元件：以 DesktopKit 的 `DesktopKitThemeProvider` 套用主題、`AppShell` 提供提示，以及 Router（預設版面為 `MainLayout`）。 |
| `Components/ExcelColorField.razor` | 設定頁的色碼欄位，文字輸入搭配瀏覽器原生選色器。 |
| `Components/Layout/MainLayout.razor` | 以 DesktopKit 的 `AppLayout` 呈現標題列（含主題選單與忙碌指示）、導覽與版本連結；匯出期間停用設定頁並隱藏更新提示。 |
| `Components/Pages/Export.razor` | 匯出頁（`/`），包含連線、匯出設定檔、進階選項與診斷資訊。 |
| `Components/Pages/Settings.razor` | 設定頁，上方分為「連線」「匯出設定檔」「敏感資料遮罩」「Excel 樣式」四個分頁，下方為即時套用的「外觀」與更新區塊，底部固定「儲存」「取消」；有未儲存修改時離開頁面會先確認。 |
| `Components/Pages/About.razor` | 關於頁（`/about`），以 DesktopKit 的 `AboutSection` 呈現版本、診斷資訊與第三方授權清單。 |

### UI 元件庫與主題

介面使用 MudBlazor 元件（`MudSelect`、`MudTextField`、`MudExpansionPanel`、`MudTabs`、`MudTable` 等），與 CloudyWing 的另一個桌面工具 AiAccountManager 採用相同的套件與配色，讓同系列工具外觀一致：

- 色盤與正體中文字型堆疊由 `Components/App.razor` 的 `DesktopKitThemeProvider` 套用。主色沿用 DesktopKit 預設（淺色紅色、深色橘色），`App.razor` 只指定次要色。
- 主題模式（跟隨系統、淺色、深色）由 DesktopKit 的 `ThemeService` 管理，`FileThemePreferenceStore` 保存在 `%LocalAppData%\SchemaExporter\theme.json`。主題只影響 Desktop，因此不放進與 CLI 共用的 `appsettings.json`。
- `wwwroot/index.html` 依序載入 `MudBlazor.min.css`、DesktopKit 的 `desktopkit.css` 與 `css/app.css`，都是隨套件打包的本機資源，不連外部 CDN。
- `wwwroot/css/app.css` 只放本專案頁面的樣式（`field-with-actions`、`option-grid`、固定在底部的 `settings-actions`、色塊 `color-swatch` 等），`content-card` 與 `page-stack` 等共用樣式由 `desktopkit.css` 提供。

### State 類別與 Changed 事件

畫面狀態與流程協調放在 `State/` 下的 `ExportWorkspace` 與 `SettingsWorkspace`。這些類別不依賴 WPF 型別，也不依賴 Razor，以 Singleton 註冊，可以直接在 `SchemaExporter.Desktop.Tests` 中測試。

State 類別的公開方法由 Razor 事件在 Renderer 執行緒呼叫，內部 `await` 不加 `ConfigureAwait(false)`，讓後續的狀態變更都回到 Renderer 執行緒，避免繪製途中讀到另一個執行緒寫到一半的狀態。這與 Core、Infrastructure 等 Library 層一律加 `ConfigureAwait(false)` 的規則不同。

匯出進度使用 `Progress<T>`，回報會投遞回 Renderer 執行緒。投遞可能晚於匯出完成才執行，因此 `ExportWorkspace` 在匯出結束後忽略遲到的進度，避免蓋掉完成或取消訊息。

狀態變更時，State 類別觸發 `Changed` 事件；元件訂閱事件後以 `InvokeAsync(StateHasChanged)` 重新繪製。`InvokeAsync` 確保繪製在元件的同步內容執行：

```razor
@implements IDisposable
@inject ExportWorkspace Workspace

@code {
    protected override async Task OnInitializedAsync() {
        Workspace.Changed += HandleChanged;
        await Workspace.InitializeAsync();
    }

    public void Dispose() {
        Workspace.Changed -= HandleChanged;
    }

    private void HandleChanged() {
        _ = InvokeAsync(StateHasChanged);
    }
}
```

元件在 `Dispose` 時務必取消訂閱，否則 Singleton 的 State 類別會一直持有已卸載的元件。

### 畫面內提示與檔案選擇對話框

WebView 內的頁面不直接呼叫 WPF API。Snackbar 與確認、訊息對話框使用 DesktopKit 的提示服務，選擇資料夾與檔案使用 DesktopKit 的檔案選擇服務。WebView 重建時，等待中的對話框隨之消失。

匯出錯誤的對話框在匯出結束後才發出且不等待關閉。連線與輸出錯誤的完整訊息仍保留在匯出頁的狀態區；未預期錯誤在狀態區只顯示概括訊息，例外內容顯示在對話框中。

應用程式啟動失敗時沒有 Blazor 畫面可用，由 DesktopKit 以原生訊息方塊提示。設定檔無法建立或讀取時訊息包含原因，其他失敗只顯示概括訊息，例外內容寫入記錄檔。

### 外部網址封鎖

介面只顯示本機打包的資源。`DesktopAppOptionsFactory` 將 `ExternalLinks` 設為 `ExternalLinkMode.Cancel`，外部網址不在 WebView 內開啟，也不交給瀏覽器。

### 為何不使用本機 Web 伺服器

Blazor Server 或 ASP.NET Core 自架的方式需要在本機開啟 HTTP 連接埠，會帶來連接埠衝突、防火牆提示，以及同機其他處理序可以連入的風險。Blazor Hybrid 的元件與 .NET 服務在同一個處理序執行，WebView2 只負責呈現，不需要監聽任何連接埠，也能直接使用 WPF 的檔案選擇對話框與 Velopack 更新流程。

### 啟動引數

Desktop EXE 只提供 GUI。`Hosting/StartupArguments.cs` 只放行 `--start-minimized` 與 DesktopKit 重新啟動時傳遞的 `--desktopkit-restart-after=`、`--desktopkit-restart-trigger=`。帶其他引數啟動時，`App.OnStartup` 直接以結束代碼 `1` 結束，不開啟視窗，避免舊版以 Desktop EXE 執行 CLI 的排程或 Agent Skill 開出無人操作的視窗。CLI 請改用 `tools\CloudyWing.SchemaExporter.Cli.exe`，詳見 [CLI Console 主程式](#cli-console-主程式)。

---

## CloudyWing.SpreadsheetExporter

### 概念

CloudyWing.SpreadsheetExporter 是一個建構式 Excel 匯出函式庫，以宣告式 API 定義工作表結構，透過 Renderer（本專案使用 ClosedXML）輸出實際 Excel 檔案。

核心概念：

- **SpreadsheetManager**：全域設定中心（Renderer、預設樣式）。
- **SheetDefinition**：代表一個工作表，可附加多個 Template。
- **GridTemplate**：自由格式方格，逐列逐儲存格定義。
- **RecordSetTemplate**：資料列表，自動根據集合渲染多列。

### 初始化（SpreadsheetExporterBootstrapper）

`SpreadsheetExporterBootstrapper.Configure()` 在 Desktop 的啟動流程（`DesktopAppOptionsFactory` 的 `OnBeforeServices`）與 CLI 的 `Program.cs` 各呼叫一次，只設定 renderer 與函式庫的全域預設樣式。全域預設樣式採用 `ExcelStyleOptions` 的預設值（「紅橘」樣式），作為儲存格未明確指定樣式時的後援：

```csharp
SpreadsheetManager.SetRenderer(static () => new ExcelRenderer());
SpreadsheetManager.DefaultCellStyles = ExcelStyleSet.Create(new ExcelStyleOptions()).ToDefaultCellStyles();
```

每次匯出時，`SchemaExportOrchestrator` 依 `SchemaExportRequest.ExcelStyle`（來自設定檔的 `Schema.ExcelStyle`）建立一個 `ExcelStyleSet`，再把樣式明確傳給每張工作表的標題列、欄位與頂端資訊格，匯出流程不讀寫全域預設樣式。因此儲存設定後不需要重開程式，下一次匯出即套用新樣式，同一程序中同時進行的兩次匯出也各自使用自己的樣式。決策背景見 [ADR-0001](adr/0001-excel-style-per-export.md)。

連結儲存格的樣式由 `ExcelStyleSet.Hyperlink` 從當次匯出的樣式派生，只覆寫字色（固定為 `#0563C1`）並加上底線，其餘沿用連結所在列或區域的樣式，不讀取全域預設樣式。

`CellStyle` 是 `record struct`，使用 `with` 語法派生新樣式，不修改原始值。

### 建立工作表與設定欄寬

```csharp
SheetDefinition sheet = document.CreateSheet("資料表清單");

sheet.SetColumnWidth(0, 14D)  // Schema
     .SetColumnWidth(1, 40D)  // 名稱
     .SetColumnWidth(2, 15D)  // 類型
     .SetColumnWidth(3, 50D); // 描述
```

`SetColumnWidth` 回傳 `this`，支援鏈式串接。每張工作表另由 `ExcelStyleSet` 設定 A4 橫向、寬度一頁的列印版面。

### GridTemplate — 自由格式標頭

```csharp
GridTemplate headerTemplate = new();

headerTemplate
    .CreateRow(CalculateInfoRowHeight(styles, firstRowCells))
        .CreateCell("Schema：",             cellStyle: styles.InfoLabel)
        .CreateCell(databaseObject.SchemaName, columnSpan: 2, cellStyle: styles.InfoValue)
        .CreateCell("物件名稱：",           cellStyle: styles.InfoLabel)
        .CreateCell(databaseObject.ObjectName, columnSpan: 2, cellStyle: styles.InfoValue)
        .CreateCell(cell => {
            cell.ValueGenerator = static (_, _) => "回到資料表清單";
            cell.HyperlinkGenerator = static (_, _) => new WorkbookHyperlink("資料表清單", "A1");
        }, cellStyle: styles.InfoLink)
    .CreateRow(CalculateInfoRowHeight(styles, secondRowCells))
        .CreateCell("類型：",               cellStyle: styles.InfoLabel)
        .CreateCell(databaseObject.ObjectType, columnSpan: 2, cellStyle: styles.InfoValue)
        .CreateCell("資料表描述：",         cellStyle: styles.InfoLabel)
        .CreateCell(databaseObject.ObjectDescription ?? "", columnSpan: 3, cellStyle: styles.InfoValue);

sheet.AddTemplate(headerTemplate);
```

只有這兩列含合併儲存格，Excel 不會自動調整其列高，因此由 `ExcelRowHeightCalculator` 依字元類別估算。其他列不寫列高，由 Excel 開啟檔案時依字型、欄寬與自動換行決定；也不呼叫 `SetDefaultRowHeight`，否則 Excel 會停止自動調整。

`CreateRow()` 與 `CreateCell()` 均回傳同一個 `GridTemplate`，可連續串接。`columnSpan` 表示合併儲存格數量。範例中的 `styles` 是 `ExcelStyleSet`，標籤格使用 `styles.InfoLabel`，值格使用 `styles.InfoValue`，連結格使用 `styles.InfoLink`。

`CreateCell(Action<Cell>, ...)` 多載讓呼叫端逐一設定儲存格的屬性。範例的連結格以 `HyperlinkGenerator` 回傳 `WorkbookHyperlink`，指向同一活頁簿中「資料表清單」工作表的 A1，函式庫會為工作表名稱加上引號。連結格不指定 `columnSpan`，不合併儲存格。

### RecordSetTemplate — 資料列表

```csharp
ExcelRowStyles<DatabaseColumnSchema> rows = new(styles, columns, IsPrimaryKeyColumn);

RecordSetTemplate<DatabaseColumnSchema> columnsTemplate = new(columns);
columnsTemplate.Columns
    .Add("欄位名稱",         x => x.ColumnName,    headerStyle: styles.Header, fieldStyleGenerator: x => rows.Left(x.Record))
    .Add("欄位型別",         x => x.ColumnType,    headerStyle: styles.Header, fieldStyleGenerator: x => rows.Left(x.Record))
    .Add("預設值",           x => x.ColumnDefault, headerStyle: styles.Header, fieldStyleGenerator: x => rows.Left(x.Record))
    .Add("是否允許 Null",    x => x.IsNullable,    headerStyle: styles.Header, fieldStyleGenerator: x => rows.Center(x.Record))
    .Add("是否為 PK",        x => x.IsPrimaryKey,  headerStyle: styles.Header, fieldStyleGenerator: x => rows.Center(x.Record))
    .Add("是否為 Identity",  x => x.IsIdentity,    headerStyle: styles.Header, fieldStyleGenerator: x => rows.Center(x.Record))
    .Add("描述",             x => x.ColumnDescription, headerStyle: styles.Header, fieldStyleGenerator: x => rows.Left(x.Record));

sheet.AddTemplate(columnsTemplate);
```

`fieldStyleGenerator` 接受 `Func<FieldContext<TRecord, TField>, CellStyle>`，可依資料列動態決定儲存格樣式。`FieldContext` 提供 `Record`（目前的資料列）與 `Value`（欄位值）。範例中的 `styles` 與前一節相同，`rows` 是 `ExcelRowStyles<T>`，後者以 `Record` 判定該列是一般列、隔行或主鍵列，回傳對應的 `CellStyle`；`IsPrimaryKeyColumn` 是判斷欄位是否為主鍵的方法，主鍵旗標由各資料庫提供者以字串提供，`YES`、`TRUE` 或 `1`（不分大小寫）視為主鍵。

### 輸出 Excel 檔案

```csharp
SpreadsheetDocument document = SpreadsheetManager.CreateDocument();
document.SetDefaultFont(styles.BaseFont);
// ... 加入工作表與 Template ...
byte[] content = document.Export();
// 寫入同資料夾的暫存檔後取代目標檔。
AtomicFileWriter.Write(filePath, x => File.WriteAllBytes(x, content), cancellationToken);
```

`SetDefaultFont` 只作用於該份文件，使 `styles.xml` 的預設字型等於使用者設定。

---

## MinVer

### 概念

MinVer 是透過 MSBuild 運作的版本控制套件，從 Git 標籤自動推算組件版號，不需要手動維護版本號碼。每次建置時讀取最近的 Git 標籤並填入 `AssemblyVersion`、`AssemblyFileVersion`、`AssemblyInformationalVersion`。

### 設定

本專案的 `TagPrefix` 設定為 `v`，表示 MinVer 辨識 `v1.2.3` 格式的標籤：

```xml
<!-- SchemaExporter.Core / Infrastructure / Cli / Desktop 各 csproj -->
<PropertyGroup>
  <MinVerTagPrefix>v</MinVerTagPrefix>
</PropertyGroup>
```

### 版號推算規則

| Git 狀態 | 產生的版號 |
| --- | --- |
| 目前 commit 上有 `v1.2.3` 標籤 | `1.2.3` |
| 最近標籤 `v1.2.3`，往後 5 個 commit | `1.2.4-alpha.0.5` |
| 完全沒有標籤 | `0.0.0-alpha.0.N` |

預發布版號尾碼 `alpha.0.N` 中的 `N` 是距離最近標籤的 commit 數量。

### 發布流程

```bash
# 打上語意版號標籤並推送
git tag v1.0.0
git push origin v1.0.0

# 下次建置即自動使用 1.0.0 作為版號
dotnet build
```

### 取得目前版號

```csharp
string version = typeof(App).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
    ?.InformationalVersion ?? "unknown";
```

---

## LoggerMessage

### 概念

`[LoggerMessage]` 是 .NET 6 引入的 Source Generator，在編譯期產生高效能的日誌方法，避免執行期字串格式化、裝箱（boxing）和不必要的記憶體配置。

### 與傳統日誌的差異

```csharp
// ❌ 傳統寫法：每次都格式化字串，即使 Information 等級被過濾掉
logger.LogInformation("Export completed for {connectionName} in {elapsedMs} ms.", name, ms);

// ✅ [LoggerMessage]：等級不滿足時直接跳過，無字串格式化開銷
[LoggerMessage(EventId = 2001, Level = LogLevel.Information,
    Message = "Export completed for {connectionName} in {elapsedMs} ms.")]
private static partial void LogExportCompleted(ILogger logger, string connectionName, double elapsedMs);
```

### 本專案用法

`SchemaExportOrchestrator` 定義的日誌方法涵蓋整個匯出生命週期。以下範例以 `...` 省略部分訊息欄位與參數：

```csharp
// 匯出開始
[LoggerMessage(EventId = 2000, Level = LogLevel.Information,
    Message = "Starting schema export for connection {connectionName} ({databaseType}) using profile {profileName}.")]
private static partial void LogExportStarted(
    ILogger logger, string connectionName, DatabaseType databaseType, string profileName);

// 匯出完成（含各階段耗時）
[LoggerMessage(EventId = 2001, Level = LogLevel.Information,
    Message = "Schema export completed for {connectionName} in {elapsedMilliseconds} ms. Objects={objectCount}, ...")]
private static partial void LogExportCompleted(
    ILogger logger, string connectionName, double elapsedMilliseconds,
    int objectCount, /* ... */ string outputFilePath);

// 匯出被取消
[LoggerMessage(EventId = 2002, Level = LogLevel.Warning,
    Message = "Schema export for {connectionName} was cancelled during {stage} after {elapsedMilliseconds} ms.")]
private static partial void LogExportCancelled(
    ILogger logger, string connectionName, ExportStage stage, double elapsedMilliseconds);

// 匯出失敗
[LoggerMessage(EventId = 2003, Level = LogLevel.Error,
    Message = "Schema export failed for {connectionName} during {stage} after {elapsedMilliseconds} ms. Profile={profileName}, ...")]
private static partial void LogExportFailed(
    ILogger logger, Exception exception, string connectionName,
    ExportStage stage, double elapsedMilliseconds, /* ... */);
```

Desktop 的 `LegacyDataMigrationService` 以 EventId 4000 至 4001 記錄舊版資料轉換的提醒。DesktopKit 的檔案記錄器把記錄寫入 `%LocalAppData%\SchemaExporter\logs\schema-exporter.log`。

### 使用規則

- 方法必須是 `partial` 且回傳 `void`，本專案使用 `static partial void`。
- 類別必須是 `partial class`。
- `Exception` 參數（若有）依本專案慣例放在 `ILogger` 之後。
- `EventId` 建議按模組分段管理（本專案：2000-2999 為匯出流程，4000-4999 為 Desktop）。

---

## Dapper

### 概念

Dapper 是一個輕量級 Micro-ORM，直接在 `IDbConnection` 上提供擴充方法，讓 SQL 查詢結果自動對應至 C# 物件，不需要撰寫手動的 `DataReader` 迭代程式碼。

### 本專案用法

`OracleDatabaseSchemaProvider` 與 `SqlServerDatabaseSchemaProvider` 使用 Dapper 讀取資料庫 Schema：

```csharp
// 開啟連線並查詢
using IDbConnection connection = new SqlConnection(connectionString);

IReadOnlyList<DatabaseColumnSchema> columns = (await connection.QueryAsync<DatabaseColumnSchema>(
    ColumnQuery,
    new { SchemaName = schemaName, ObjectNames = objectNames }
).ConfigureAwait(false)).ToList().AsReadOnly();
```

- `QueryAsync<T>`：非同步查詢，結果直接對應至 `DatabaseColumnSchema` 屬性。
- 匿名物件作為參數（防 SQL Injection）。
- `ConfigureAwait(false)`：Library 層必須加，避免死結。

### Schema 對應規則

Dapper 預設以**大小寫不敏感的名稱**對應欄位與屬性，例如 Oracle 回傳的 `SCHEMANAME` 可對應至 C# 的 `SchemaName` 屬性。底線不會自動忽略，因此 SQL 以 `AS SchemaName` 這類別名指定欄位名稱。

---

## Testcontainers

### 概念

Testcontainers 是一個整合測試函式庫，在測試執行期間以程式碼啟動 Docker container，提供拋棄式的相依服務（如資料庫），測試結束後自動清理。相較於手動維護的共用測試資料庫，每次測試都從乾淨的 container 開始，不會殘留前次測試的狀態。

本專案在 `SchemaExporter.Core.IntegrationTests` 測試專案使用 `Testcontainers.MsSql` 與 `Testcontainers.Oracle` 兩個 provider 套件，分別驗證 SQL Server 與 Oracle provider 對實體資料庫的查詢行為。

### 本專案用法（SqlServerTestDatabase.cs）

每個 provider 的測試資料庫封裝為一個 `IAsyncDisposable` 類別，建立時啟動 container、套用 fixture schema，釋放時移除 container：

```csharp
internal sealed class SqlServerTestDatabase : IAsyncDisposable {
    private const string ImageName = "mcr.microsoft.com/mssql/server:2025-CU4-GDR1-ubuntu-24.04";
    private readonly MsSqlContainer container;

    public static async Task<SqlServerTestDatabase> CreateAsync() {
        MsSqlContainer container = new MsSqlBuilder(ImageName).Build();
        try {
            await container.StartAsync();
            // 建立 fixture 資料庫並套用 ProviderFixtures/sqlserver/schema.sql
            return new SqlServerTestDatabase(container, connectionString);
        } catch {
            await container.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync() {
        await container.DisposeAsync();
    }
}
```

測試以 `await using` 取得資料庫，連線字串由 container 隨機分配的 host port 組成，避免與本機既有資料庫衝突：

```csharp
await using SqlServerTestDatabase database = await SqlServerTestDatabase.CreateAsync();
SqlServerDatabaseSchemaProvider sut = new();
IReadOnlyList<DatabaseObjectSchema> objects = await sut.LoadObjectsAsync(database.ConnectionString);
```

### Fixture schema 來源

Fixture schema scripts 位於 `tests/SchemaExporter.ProviderFixtures`，由測試專案以連結內容（linked content）複製到輸出目錄的 `ProviderFixtures` 子目錄：

```xml
<!-- SchemaExporter.Core.IntegrationTests.csproj -->
<Content Include="..\SchemaExporter.ProviderFixtures\sqlserver\schema.sql">
  <Link>ProviderFixtures\sqlserver\schema.sql</Link>
  <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
</Content>
```

container 啟動後讀取此 script 並套用，建立可重現的測試物件。

### 與 Explicit 標記搭配

`ProviderIntegrationTests` 標記 `[Explicit]`，執行整個方案的一般測試時不會被觸發，必須以 `--filter` 明確選取：

```csharp
[TestFixture]
[Category(IntegrationTestCategories.Integration)]
[Explicit("Requires Docker to start provider fixture containers.")]
[NonParallelizable]
public sealed class ProviderIntegrationTests {
    // ...
}
```

這個設計讓沒有 Docker 環境（例如一般 CI 的單元測試階段）也能執行 `dotnet test`，integration tests 自動略過。執行方式詳見 [provider-fixtures.md](provider-fixtures.md)。

`[NonParallelizable]` 確保 SQL Server 與 Oracle 的 container 不會同時啟動，降低本機資源壓力。

---

## CLI Console 主程式

### 架構設計

CLI 與 Desktop 是**兩個獨立可執行檔**：

| 專案 | 輸出 | 說明 |
| --- | --- | --- |
| `src/SchemaExporter.Desktop/` | `CloudyWing.SchemaExporter.exe` | Blazor Hybrid GUI，帶不支援的引數啟動時直接以代碼 `1` 結束。 |
| `src/SchemaExporter.Cli/` | `CloudyWing.SchemaExporter.Cli.exe` | net10.0 Console 應用程式，不參照 WPF、WebView2 與 Velopack。 |

兩者共用 `SchemaExporter.Core`（匯出引擎）與 `SchemaExporter.Infrastructure`（設定檔路徑、`ISettingsService`、`SchemaExporterConfiguration` 與 `ShellOutputFolderLauncher`）。出廠設定範本 `appsettings.json` 放在 Infrastructure 專案，建置時會複製到 Desktop 與 CLI 各自的輸出目錄。

CLI 是一般 Console 應用程式，主控台由作業系統直接配置，不需要舊版 WPF 單一 EXE 的 `AttachConsole` / `AllocConsole` P/Invoke。

### 進入點（Program.cs）

`Program.cs` 使用 top-level statements，依序設定 UTF-8 輸出、註冊 Ctrl+C 處理、建立 DI 容器，再交給 `CliRunner`：

```csharp
Console.OutputEncoding = new UTF8Encoding(false);

using CancellationTokenSource cancellation = new();
Console.CancelKeyPress += (_, eventArgs) => { /* 見下方 */ };

ServiceProvider serviceProvider;
try {
    SpreadsheetExporterBootstrapper.Configure();
    IConfiguration configuration = SchemaExporterConfiguration.Build(CliArguments.RequiresUserConfig(args));

    ServiceCollection services = new();
    // ... AddLogging（SimpleConsole）...
    services.AddSchemaExporterCore(configuration);
    services.AddSchemaExporterInfrastructure();
    services.AddSingleton<CliRunner>();
    serviceProvider = services.BuildServiceProvider();
} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or JsonException) {
    // 沿用舊版單一 EXE 的啟動失敗代碼 1，避免既有 Agent Skill 與排程的判斷失準。
    Console.Error.WriteLine($"Startup failed: {ex.Message}");
    return 1;
}

await using (serviceProvider) {
    return await serviceProvider.GetRequiredService<CliRunner>().RunAsync(args, cancellation.Token);
}
```

`CliArguments.RequiresUserConfig(args)` 只有在引數解析成功且命令為 `export` 時回傳 `true`。`diff`、`comment-sql`、`--help` 與引數錯誤都不會讀取或建立使用者設定檔，設定檔缺漏或損毀時仍可執行。

### Ctrl+C 處理

第一次按 Ctrl+C 時，處理常式設定 `eventArgs.Cancel = true` 阻止系統直接終止，並取消 `CancellationTokenSource`，讓命令自行收尾。再按一次才交給系統直接終止：

```csharp
Console.CancelKeyPress += (_, eventArgs) => {
    if (cancellation.IsCancellationRequested) {
        return;
    }

    eventArgs.Cancel = true;
    cancellation.Cancel();
};
```

`CliRunner.RunAsync` 只在 `cancellationToken.IsCancellationRequested` 為 `true` 時把 `OperationCanceledException` 轉為結束代碼 `4`（`Canceled`）；內部逾時造成的取消仍視為未預期錯誤。

### CLI 命令

| 命令 | 說明 |
| --- | --- |
| `export` | 連接資料庫並匯出 Schema 至 Excel 與附加產物 |
| `diff` | 比較兩個 Snapshot JSON，輸出差異報告 |
| `comment-sql` | 依 snapshot 與註解 JSON 離線產生 comment SQL，不連線資料庫 |

常用範例：

```powershell
# 匯出（使用 appsettings.json 中名為 "MyDb" 的連線）
CloudyWing.SchemaExporter.Cli export --connection MyDb

# 匯出並指定輸出目錄
CloudyWing.SchemaExporter.Cli export --connection MyDb --output C:\Output

# 匯出並同時產生 Snapshot、JSON sidecar 與 Schema Summary
CloudyWing.SchemaExporter.Cli export --connection MyDb --snapshot --json-sidecar --schema-summary

# 比較兩個 Snapshot
CloudyWing.SchemaExporter.Cli diff `
  --left C:\Snapshots\2024-01.json `
  --right C:\Snapshots\2024-02.json

# 輸出 diff 至 Markdown 檔案
CloudyWing.SchemaExporter.Cli diff `
  --left C:\Snapshots\2024-01.json `
  --right C:\Snapshots\2024-02.json `
  --output C:\Reports\diff.md --format markdown
```

CLI 只有在明確指定 `--open-output-folder` 時才開啟輸出資料夾，不沿用設定檔的 `OpenOutputFolder`，避免無人值守的排程跳出檔案總管視窗。

### 開啟輸出資料夾

`SchemaExportOrchestrator` 只決定匯出完成後是否開啟資料夾，實際的 Shell 呼叫由 Host 注入的 `IOutputFolderLauncher` 負責。`AddSchemaExporterInfrastructure()` 註冊 `ShellOutputFolderLauncher`，以 `Process.Start`（`UseShellExecute = true`）開啟資料夾。若 Host 沒有提供 launcher，Orchestrator 只加入一筆 Warning 診斷「匯出完成，但目前執行環境未提供開啟資料夾功能。」，不中斷匯出。

### 結束代碼

| 結束代碼 | 意義 |
| --- | --- |
| `0` | 成功，或已顯示使用說明 |
| `1` | 引數解析失敗（已印出使用說明）；啟動失敗（例如設定檔損毀）也沿用此代碼 |
| `2` | 匯出或 diff 流程錯誤（`ExportWorkflowException`） |
| `3` | 未預期例外 |
| `4` | 使用者以 Ctrl+C 取消；本次輸出可能只完成一部分 |
| `5` | `diff --fail-on-changes` 偵測到 schema 差異；差異報告仍會輸出 |

### 單一檔案發布

Release workflow 將 CLI 發布為 win-x64 self-contained single-file：

```powershell
dotnet publish .\src\SchemaExporter.Cli\SchemaExporter.Cli.csproj `
  -c Release --self-contained -r win-x64 `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\artifacts\publish\cli
```

輸出目錄包含 `CloudyWing.SchemaExporter.Cli.exe`、出廠範本 `appsettings.json` 與 `THIRD-PARTY-NOTICES.md`。發布結果有兩種取得方式：

- 安裝版的 `tools\` 子目錄，例如 `%LocalAppData%\CloudyWing.SchemaExporter\current\tools\CloudyWing.SchemaExporter.Cli.exe`。
- GitHub Release 的 `CloudyWing.SchemaExporter.Cli-<tag>-win-x64.zip`，解壓縮即可執行，不需要安裝 Desktop。

### 測試

`tests/SchemaExporter.Cli.Tests` 涵蓋 `CliArguments` 與 `CliRunner`。`CliProcessTests` 會以子處理序啟動實際的 CLI 組件，驗證結束代碼與主控台輸出。
