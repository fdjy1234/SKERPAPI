# SKERPAPI 工作報告 — Phase 2：安全架構強化

> **日期**: 2026-12-13 | **版本**: v2.4.0 | **基準 Commit**: `27175b0`

---

## 1. 任務摘要

| # | 項目 | 對應 Gap / Fix | 狀態 |
|---|---|---|---|
| 1 | Phase 1 commit rebase `origin/master` 並推送 GitHub | — | ✅ `27175b0` |
| 2 | mTLS 憑證 Subject DN 提取 CN 作為標準化 `client_id` | M-5 / Fix-5 🟠 | ✅ |
| 3 | mTLS 憑證撤銷檢查模式可設定（`Online` / `Offline` / `NoCheck`） | M-4 / Fix-8 🟠 | ✅ |
| 4 | OWIN 認證閘門整合滑動視窗失敗速率限制（429 + `Retry-After`） | A-4 / Fix-6 🟠 | ✅ |
| 5 | 新增單元測試（CN 解析、撤銷模式解析、速率限制器） | — | ✅ 141/141 通過（0 警告） |
| 6 | 更新架構文件、開發手冊（v2.4.0）與本工作報告 | — | ✅ |

---

## 2. 技術說明

### 2.1 mTLS Subject DN → CN 正規化（Fix-5 / M-5）

修改 `src/SKERPAPI.Core/Security/Authentication/ClientCertificateAuthMiddleware.cs`：

- 新增 `ExtractCommonName(string subjectDn)` 解析 X.500 DN，支援：
  - `CN` 位於任意位置（如 `O=Corp, CN=Robot02, C=TW`）
  - 大小寫不敏感（`cn=robot-03`）
  - 雙引號內含逗號（`CN="Robot, 04", O=Corp` → `Robot, 04`）
  - 無 `CN` 時回退完整 `SubjectName`
- 設定 Claims：
  - `ClaimTypes.Name` 與 `client_id` 設為標準化後的 `clientId`
  - 新增 `SecurityConstants.CertificateSubjectClaimType` (`cert_subject`) 保留完整 Subject DN 供稽核追蹤

### 2.2 mTLS 撤銷檢查模式可設定（Fix-8 / M-4）

- 新增設定鍵 `Security:MtlsRevocationMode`（預設 `Online`），支援 `Online`、`Offline`、`NoCheck`（不分大小寫）。
- 工廠無外網或隔離網段可切換為 `Offline`，避免 `X509RevocationMode.Online` 連線失敗造成認證中斷。
- 新增 `ValidateCertificate(certificate, revocationMode, trustedIssuers)` 純函式多載，方便隔離測試。

### 2.3 OWIN 認證失敗速率限制（Fix-6 / A-4）

- 新增 `src/SKERPAPI.Core/Security/Authentication/AuthFailureRateLimiter.cs`：
  - 以來源 IP 為鍵的執行緒安全滑動視窗失敗追蹤器（`ConcurrentDictionary` + per-key `lock`）。
  - 支援注入虛擬時鐘 `Func<DateTimeOffset>` 進行精確單元測試。
- 整合至 `src/SKERPAPI.Core/Security/Authentication/AuthenticationRequiredMiddleware.cs`：
  - 在 `OPTIONS` 與公開白名單路徑檢查之後判斷是否超過失敗門檻（預設 60 秒內 20 次）。
  - 超過門檻立即回傳 HTTP `429 Too Many Requests` 並附加 `Retry-After` Header。
  - 認證失敗（401）時呼叫 `RecordFailure(clientIp)`；認證成功時呼叫 `Reset(clientIp)`。
  - 透過 `Security:AuthRateLimitMaxFailures=0` 可關閉。

---

## 3. 測試結果

```text
pwsh ./scripts/test.ps1 -NoRestore
建置: 0 錯誤 / 0 警告
SKERPAPI.AOI.Tests   14/14
SKERPAPI.CAR.Tests    9/9
SKERPAPI.Core.Tests  97/97   (Phase 1: 75 → Phase 2: 97，+22)
SKERPAPI.E2E.Tests   21/21
合計                141/141
```

### 新增測試項目

| 檔案 | 新增測試內容 |
|---|---|
| `ClientCertificateAuthMiddlewareTests.cs` | `ExtractCommonName`（8 組 DataRow：標準 DN、CN 非首位、小寫、引號逗號、無 CN、null/空值/空白）；`ParseRevocationMode`（8 組 DataRow：Online/Offline/NoCheck 大小寫與空白、null/空值/無效值回退） |
| `AuthFailureRateLimiterTests.cs`（新增） | 6 個測試：未達門檻不封鎖、達門檻封鎖與計算 `Retry-After`、視窗過期自動解鎖、`Reset` 立即解鎖、`MaxFailures=0` 停用、不同 IP 彼此隔離 |

---

## 4. 修改檔案清單

| 檔案 | 變更說明 |
|---|---|
| `src/SKERPAPI.Core/Security/SecurityConstants.cs` | 新增 `CertificateSubjectClaimType`、`AppSettingsMtlsRevocationModeKey`、`AppSettingsAuthRateLimitMaxFailuresKey`、`AppSettingsAuthRateLimitWindowSecondsKey` |
| `src/SKERPAPI.Core/Security/Authentication/ClientCertificateAuthMiddleware.cs` | CN 提取、可設定撤銷模式、純函式 `ValidateCertificate` 多載、`cert_subject` Claim |
| `src/SKERPAPI.Core/Security/Authentication/AuthFailureRateLimiter.cs` | 新增滑動視窗認證失敗速率限制器 |
| `src/SKERPAPI.Core/Security/Authentication/AuthenticationRequiredMiddleware.cs` | 整合 `AuthFailureRateLimiter`（429 + `Retry-After`） |
| `src/SKERPAPI.Host/Web.config` | 新增 `Security:MtlsRevocationMode`、`Security:AuthRateLimitMaxFailures`、`Security:AuthRateLimitWindowSeconds` |
| `tests/SKERPAPI.Core.Tests/Security/ClientCertificateAuthMiddlewareTests.cs` | 新增 16 組資料驅動測試案例 |
| `tests/SKERPAPI.Core.Tests/Security/AuthFailureRateLimiterTests.cs` | 新增 6 個單元測試 |
| `docs/SKERPAPI-Architecture-Document.md` | 更新至 v2.4.0、新增 ADR-014、更新架構圖與測試統計 |
| `docs/SKERPAPI-Developer-Handbook.md` | 更新至 v2.4.0、更新設定範例與安全機制彙整 |

---

## 5. 後續建議階段（Phase 3 & Phase 4）

| 階段 | 建議工作項目 |
|---|---|
| **Phase 3：授權收斂與資料層導入** | 1. 決定統一使用 `RbacAuthorizeAttribute`（外部 RBAC API）或 `PermissionAuthorizeAttribute`（本地 DB），避免雙軌混用<br>2. 導入 Dapper 或 EF6 取代 `AOIService` / `CARService` / `DbRbacAuthProvider` 記憶體假資料<br>3. 確認 `Models/dataset/` 舊版 DataSet 去留並完成外部 RBAC API 實測聯調 |
| **Phase 4：生產部署與維運就緒** | 1. 建立 `Web.Release.config` Transform（關閉 `debug="true"`、加密機敏設定、切換 `JwtFormat` 與環境白名單）<br>2. 實作 `/api/health` 健康檢查端點（白名單已預留）<br>3. 建置 CI/CD 管線執行 `scripts/test.ps1` 並規劃長期遷移至外部 IdP / .NET 8+ |
