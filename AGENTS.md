# SchemaExporter 專案規範

本檔記錄在本專案工作的 Agent 須遵守的規則。

## 發佈前檢查

推送版本標籤會直接觸發 `.github/workflows/release.yml`，該流程只在標籤推送時執行。打標籤前在本機完成下列檢查，全部通過才推送。

1. 以 `Release` 組態執行 `release.yml` 的 Restore、Build 與 Test。
2. 執行「英文環境檢查」。
3. 改到相依套件、專案檔、隨附檔案或 `release.yml` 時，依 `release.yml` 的參數執行 Publish，並確認 Stage package 列出的必要檔案都存在。

推送標籤後等待流程結束，確認發佈頁已有安裝檔與 CLI 壓縮檔，才回報發佈完成。

### 英文環境檢查

GitHub 的執行環境使用英文語系，開發機通常是繁體中文。DesktopKit 元件的文字與部分格式依語系改變，只在開發機執行測試無法發現語系造成的失敗。

1. 在 `tests/` 下的每個測試專案暫時加入一個檔案，內容為 `[assembly: SetCulture("en-US")]` 與 `[assembly: SetUICulture("en-US")]`。專案已用 `SetUICulture` 固定介面語系時，只加入 `SetCulture`。
2. 執行 `dotnet test .\SchemaExporter.slnx -c Release`，確認沒有失敗。
3. 刪除暫時加入的檔案。

## 測試的語系

- 測試會比對 DesktopKit 元件的介面文字時，該測試專案以 `[assembly: SetUICulture("zh-Hant")]` 固定語系，與 `DesktopAppOptionsFactory` 的 `UICulture` 一致。寫法見 `tests/SchemaExporter.Desktop.Tests/TestCulture.cs`。
- 測試比對日期或數字的格式化結果時，明確指定文化，結果不依賴執行機器的設定。
