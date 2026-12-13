# SKERPAPI 工作報告 — Phase 1：高風險安全修補與整理

> **日期**: 2026-12-13 | **版本**: v2.3.0 | **基準 Commit**: `c4fc8d9`

---

## 1. 任務摘要

| # | 項目 | 對應 Gap | 狀態 |
|---|---|---|---|
| 1 | 驗證 Fix-2 測試基線（SAC 已關閉） | — | ✅ 100/100 通過 |
| 2 | Fix-1：關閉未設定金鑰時的開發模式全放行 | A-1 🔴 | ✅ |
| 3 | API Key 常數時間比對 | A-5 🟡 | ✅ |
| 4 | Fix-3：OAuth password grant 預設停用 | O-1 🔴 | ✅ |
| 5 | OAuth 拒絕匿名 client | O-6 🟡 | ✅ |
| 6 | **新發現**：client_credentials 未綁定 client_id 與 secret | 新增 🔴 | ✅ |
| 7 | 清除 MSTEST0032 警告、改用 MSTest 4 `[TestMethod]` + `[DataRow]` | — | ✅ 0 警告 |
| 8 | 清除 Web.config 重複 bindingRedirect | — | ✅ |
| 9 | 清除架構文件重複段落（1.2、ADR-003、ADR-011） | — | ✅ |
| 10 | 新增 `scripts/test.ps1` 測試腳本 | — | ✅ |

---

## 2. 技術說明

### 2.1 Fix-1：API Key Fail-Closed（A-1）

`ApiKeyAuthMiddleware.ValidateApiKey` 新增純函式多載：

```csharp
internal static ApiKeyValidationResult ValidateApiKey(
    string apiKey, string multiKeys, string singleKey, bool allowDevMode)
```

| 設定狀態 | 舊行為 | 新行為 |
|---|---|---|
| `Security:ApiKeys` 有值 | 比對多金鑰 | 同左（改常數時間比對） |
| 僅 `ApiKey` 有值 | 比對單一金鑰 | 同左（改常數時間比對） |
| 兩者皆空 | ⚠️ 任意金鑰 → `dev-client` | **拒絕**；僅 `Security:AllowDevApiKey=true` 時放行 |
| 空 / null 金鑰 | 開發模式下放行 | 一律拒絕 |

### 2.2 OAuth 修補（O-1、O-6、client 綁定）

- **client 綁定**：原程式以 `ValidateApiKey(clientSecret).IsValid` 判斷，未檢查解析出的 clientId 是否等於請求的 `client_id`，可用 `client-car` 的金鑰取得 `client-aoi` 身分 Token。新增 `IsValidClient(clientId, secret, validator)` 強制比對。
- **匿名 client**：不再 `context.Validated()` 無 client_id 的請求，改回傳 `invalid_client`。
- **password grant**：預設 `unsupported_grant_type`；需覆寫 `ValidateUserCredentials`（預設 fail-closed 回傳 false）並設定 `Security:OAuthPasswordGrantEnabled=true`。

### 2.3 新增設定值（Web.config）

| Key | 預設 | 說明 |
|---|---|---|
| `Security:AllowDevApiKey` | `false` | 未設定金鑰時是否接受任意 Key 為 dev-client，正式環境禁止 true |
| `Security:OAuthPasswordGrantEnabled` | `false` | 是否啟用 password grant |

---

## 3. 測試結果

```text
pwsh ./scripts/test.ps1 -NoRestore
建置: 0 錯誤 / 0 警告
SKERPAPI.AOI.Tests   14/14
SKERPAPI.CAR.Tests    9/9
SKERPAPI.Core.Tests  75/75   (基線 56 → 75)
SKERPAPI.E2E.Tests   21/21
合計                119/119
```

### 新增 / 改寫測試

| 檔案 | 測試 |
|---|---|
| `ApiKeyAuthMiddlewareTests.cs`（改寫） | 開發模式預設拒絕、明確啟用才放行、已設金鑰時開發模式不得繞過、空金鑰拒絕、多金鑰/單一金鑰比對、多金鑰優先、`FixedTimeEquals` 7 組資料 |
| `OAuthServerConfigTests.cs`（新增） | id/secret 相符通過、借用他人 secret 失敗、錯誤 secret 失敗、缺 id 或 secret 失敗（4 組）、password grant 預設停用 |
| `CorsConfigTests.cs` | 移除 3 個斷言常數的無效測試（MSTEST0032） |

### 測試執行注意事項

- SAC 關閉後 CLI 測試可正常執行。
- `dotnet test SKERPAPI.sln` 在方案層級平行執行多個 net48 testhost 時會卡住；改用 `scripts/test.ps1` 逐專案執行並加 `--blame-hang-timeout`。

---

## 4. 修改檔案

| 檔案 | 變更 |
|---|---|
| `src/SKERPAPI.Core/Security/Authentication/ApiKeyAuthMiddleware.cs` | Fail-Closed、純函式多載、`FixedTimeEquals` |
| `src/SKERPAPI.Core/Security/Authentication/OAuthServerConfig.cs` | `IsValidClient`、拒絕匿名、password grant 停用 |
| `src/SKERPAPI.Core/Security/SecurityConstants.cs` | 新增 3 個設定 Key 常數 |
| `src/SKERPAPI.Host/Web.config` | 新增 2 個設定、移除 4 組重複 bindingRedirect |
| `tests/SKERPAPI.Core.Tests/Security/*` | 見第 3 節 |
| `scripts/test.ps1` | 新增 |
| `docs/SKERPAPI-Architecture-Document.md` | v2.3.0、ADR-013、去重、Roadmap |
| `docs/SKERPAPI-Developer-Handbook.md` | v2.3.0、設定說明、OAuth 範例、章節編號修正、測試執行方式 |

---

## 5. 遺留事項（Phase 2 處理）

| 項目 | 優先級 | 說明 |
|---|---|---|
| M-5 mTLS Subject DN → CN 正規化 | 中 | `client_id` 目前為完整 DN，與 RBAC clientId 格式不一致 |
| M-4 / Fix-8 撤銷模式可設定 | 中 | `X509RevocationMode.Online` 在無外網工廠環境會失敗 |
| A-4 / Fix-6 認證失敗速率限制 | 中 | API Key 暴力破解無防護 |
| `Models/dataset/*` 舊版 DataSet 檔 | 低 | `beUserPermission.Designer.cs` 有編譯但無程式引用；`.vb` 檔未編譯。待確認用途後再決定移除 |
| A-3 / Fix-4 金鑰加密儲存、Fix-7 JWT | 低 | 需部署環境決策 |
