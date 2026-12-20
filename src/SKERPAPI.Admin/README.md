# SKERPAPI RBAC 管理網頁

以 Windows 群組登入，管理 SKERPAPI 的用戶端、API 金鑰、角色、權限與對應關係；唯讀檢視主系統的 appSettings；所有寫入記錄到 `dbo.AdminAuditLog`。

設計文件：[docs/superpowers/specs/2026-12-20-rbac-admin-ui-design.md](../../docs/superpowers/specs/2026-12-20-rbac-admin-ui-design.md)

## 專案

| 專案 | 說明 |
|---|---|
| `SKERPAPI.Admin.Core` | 金鑰產生、輸入驗證、授權判斷、資料存取與稽核（不依賴 Web） |
| `SKERPAPI.Admin.Web` | ASP.NET Core Razor Pages 網站（net10.0） |
| `tests/SKERPAPI.Admin.Tests` | MSTest 單元與整合測試 |

解決方案：`src/SKERPAPI.Admin/SKERPAPI.Admin.slnx`（與主系統的 `SKERPAPI.sln` 分開）。

## 執行前準備

1. **建立資料庫**：執行 `scripts/init-rbac-db.ps1`（會套用 `database/001`、`002`、`003`）。
2. **建立專用的資料庫帳號**（與主 API 的唯讀帳號分開）。授權以下資料表：
   - `dbo.ApiClient`、`dbo.ApiClientKey`、`dbo.Role`、`dbo.Permission`、`dbo.ClientRole`、`dbo.RolePermission`：`SELECT`、`INSERT`、`UPDATE`、`DELETE`
   - `dbo.AdminAuditLog`：`SELECT`、`INSERT`
   - 不要授予資料庫擁有者權限，也不要授予 `ALTER` 或 `CREATE` 權限。
3. **取得管理員群組的 SID**（建議使用 SID，比群組名稱穩定）：
   ```powershell
   (New-Object System.Security.Principal.NTAccount 'DOMAIN\SKERPAPI-RBAC-Admins').Translate([System.Security.Principal.SecurityIdentifier]).Value
   ```

## 設定

設定可用環境變數（`ConnectionStrings__RbacAdmin`、`Admin__AdminGroup`）或受保護的 `appsettings.Production.json` 注入。**不要把真實連線字串或密碼寫進版本控制。**

| 設定 | 說明 |
|---|---|
| `ConnectionStrings:RbacAdmin` | 管理網頁專用的資料庫連線字串（需寫入權限） |
| `Admin:AdminGroup` | 管理員 AD 群組的 SID（或群組名稱）。未設定時應用程式啟動失敗 |
| `Admin:MainWebConfigPath` | 主系統 `Web.config` 的路徑，供「系統設定」唯讀頁面使用 |

## IIS 部署

1. 建立站台或應用程式集區（.NET CLR 版本選「無受控代碼」，並使用 ASP.NET Core Hosting Bundle）。
2. 發佈：`dotnet publish src/SKERPAPI.Admin/SKERPAPI.Admin.Web -c Release`。
3. 在站台的「驗證」中：
   - **停用**「匿名驗證」
   - **啟用**「Windows 驗證」
4. 以 HTTPS 提供服務；網頁不保存密碼，但管理員身分會以 Windows 驗證結果為準。
5. 應用程式集區身分需能讀取資料庫（建議使用專用的 AD 服務帳號，並以 Integrated Security 連線）。

## 行為說明

- 非管理群組成員會得到 **403**；未登入會得到 **401**（觸發 Windows 驗證）。
- 所有寫入表單都有防偽造權杖（Anti-forgery）。
- 發出的金鑰**只顯示一次**：重新整理或再次開啟頁面後看不到明文，資料庫也只存 SHA-256 雜湊。
- 角色與權限的變更最多約 60 秒後生效（`RbacCacheTtlSeconds`）；金鑰停用後立即生效。
- 刪除仍被使用的角色或權限會被拒絕，並顯示原因。

## 驗證結果（開發機）

- `dotnet test tests/SKERPAPI.Admin.Tests`：34 項通過（整合測試使用 LocalDB 的臨時資料庫）。
- 以 Windows 驗證在本機實際執行：未登入 401、群組成員 200、非群組成員 403、防偽造權杖缺失 400、發金鑰與角色指派流程正常。

## 尚未處理（第二階段）

- 修改 `Web.config` 的設定（需要重啟應用程式）。
- 金鑰使用量統計。
- 稽核紀錄的保留與清除政策。
