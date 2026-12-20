# RBAC 管理網頁 Implementation Plan

> **For agentic workers:** Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 提供 Windows 群組登入的內網網頁，管理 SKERPAPI 的用戶端、API 金鑰、角色、權限與對應關係，並唯讀檢視 appSettings，所有寫入留稽核紀錄。

**Architecture:** 兩個新專案。`SKERPAPI.Admin.Core`（class library，無 Web 依賴）負責金鑰產生、驗證、資料存取與稽核；`SKERPAPI.Admin.Web`（ASP.NET Core Razor Pages，net10.0）負責頁面與 Windows 驗證／AD 群組授權。與主系統程序獨立，使用獨立資料庫帳號。

**Tech Stack:** .NET 10 (net10.0), ASP.NET Core Razor Pages, Dapper, Microsoft.Data.SqlClient, MSTest 4 + Moq (沿用 tests 既有框架).

**Spec:** docs/superpowers/specs/2026-12-20-rbac-admin-ui-design.md

## Global Constraints

- 主系統（SKERPAPI.Core / Host）不做功能變更；唯一的 SQL 變更是新增 `database/003_admin_audit.sql`。
- 金鑰格式：32 bytes 隨機值 → 小寫十六進位字串（64 字元）；資料庫存 SHA-256(UTF8(key)) 的 32 bytes。與 `scripts/new-api-key.ps1` 相同。
- ClientId 規則：`^[A-Za-z0-9._-]{1,64}$`。
- 權限代碼規則：`module:resource:action`，各段為 `*` 或 `[a-z0-9_]+`，與 `CK_Permission_Format` 一致（長度 ≤ 100）。
- 角色代碼 RoleId：`^[A-Za-z0-9_]{1,64}$`。
- 所有寫入操作必須寫入 `dbo.AdminAuditLog`，`Detail` 不得含金鑰明文或雜湊。
- 預設拒絕：未在管理群組內的請求回應 403。

## Review Focus

1. 金鑰只顯示一次：重新整理或再次 GET 頁面不得再出現明文金鑰。 → Task 3, Task 5
2. 刪除被使用中的角色或權限會被拒絕並顯示原因，不得留下孤兒對應。 → Task 3
3. 寫入未帶防偽造權杖的 POST 被拒絕。 → Task 5
4. 用戶端 ID 含大小寫或尾端空白時，不會被當成既有用戶端。 → Task 2
5. 金鑰過期日為過去時間應被拒絕；0 天代表不過期。 → Task 2

---

### Task 1: 稽核表 SQL 腳本

**Files:**
- Create: `database/003_admin_audit.sql`

- [ ] **Step 1: 寫腳本**（冪等，與 001 風格相同）

```sql
IF OBJECT_ID(N'dbo.AdminAuditLog', N'U') IS NULL
CREATE TABLE dbo.AdminAuditLog
(
    AuditId    BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminAuditLog PRIMARY KEY,
    OccurredAt DATETIME2(0)   NOT NULL CONSTRAINT DF_AdminAuditLog_OccurredAt DEFAULT (SYSUTCDATETIME()),
    Actor      NVARCHAR(256)  NOT NULL,
    Action     VARCHAR(50)    NOT NULL,
    TargetType VARCHAR(50)    NOT NULL,
    TargetId   NVARCHAR(128)  NOT NULL,
    Detail     NVARCHAR(1000) NULL
);
```

- [ ] **Step 2: 驗證** — `pwsh ./scripts/init-rbac-db.ps1` 可重複執行且無錯誤。

---

### Task 2: Core — 金鑰、驗證與授權判斷（純函式）

**Files:**
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/SKERPAPI.Admin.Core.csproj`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/Security/ApiKeyGenerator.cs`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/Validation/RbacValidator.cs`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/Security/AdminGroupAuthorizer.cs`
- Test: `tests/SKERPAPI.Admin.Tests/Security/ApiKeyGeneratorTests.cs`
- Test: `tests/SKERPAPI.Admin.Tests/Validation/RbacValidatorTests.cs`

**Interfaces:**
- Produces:
  - `record GeneratedApiKey(string PlainKey, byte[] KeyHash)`
  - `static class ApiKeyGenerator { static GeneratedApiKey Generate(); static byte[] Hash(string plainKey); }`
  - `static class RbacValidator { static bool IsValidClientId(string); static bool IsValidRoleId(string); static bool IsValidPermissionCode(string); static bool IsValidExpiryDays(int); static string NormalizeClientId(string) }`（ClientId 不做大小寫轉換，僅判斷；Normalize 僅 Trim 後原樣回傳——資料庫比對以 Task 3 的 Ordinal 規則為準）
  - `static class AdminGroupAuthorizer { static bool IsInGroup(ClaimsPrincipal user, string groupSidOrName); }`

- [ ] **Step 1: 寫 ApiKeyGenerator 測試**：`Generate()` 產生的 `PlainKey` 長度 64、全為小寫十六進位；`Hash(PlainKey)` 等於 `KeyHash`；兩次產生結果不同；`Hash("abc")` 等於 SHA-256 的已知值 `ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad`。
- [ ] **Step 2: 執行測試，預期失敗**（`dotnet test tests/SKERPAPI.Admin.Tests`）。
- [ ] **Step 3: 實作 ApiKeyGenerator**：`RandomNumberGenerator.Fill` 32 bytes → `Convert.ToHexString(bytes).ToLowerInvariant()`；Hash 用 `SHA256.HashData(Encoding.UTF8.GetBytes(key))`。
- [ ] **Step 4: 寫 RbacValidator 測試**：`"client-aoi"` 有效；`"a b"`、`""`、65 字元無效；`"aoi:inspection:execute"`、`"aoi:*:*"` 有效；`"aoi:inspection"`、`"AOI:x:y"`、`"a:b:c:d"` 無效；`IsValidExpiryDays(0)` 與 `(3650)` 有效、`(-1)` 與 `(3651)` 無效。
- [ ] **Step 5: 實作 RbacValidator**（以 Regex 實作，樣式見設計 3 節）。
- [ ] **Step 6: 實作 AdminGroupAuthorizer**：`user.IsInRole(groupSidOrName)` 或 `user.Claims` 中 `ClaimTypes.GroupSid` 相符即為 true；兩者皆空字串回 false。加測試：未驗證身分回 false。
- [ ] **Step 7: 執行測試，預期通過。**

---

### Task 3: Core — 資料存取與稽核

**Files:**
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/Data/AdminRepository.cs`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Core/Data/AdminModels.cs`
- Test: `tests/SKERPAPI.Admin.Tests/Data/AdminRepositoryTests.cs`（整合測試，使用 `tests/Shared/TestRbacDatabase.cs` 的模式；若無 LocalDB 則 Assert.Inconclusive）

**Interfaces:**
- Consumes: Task 2 的 `ApiKeyGenerator`、`RbacValidator`
- Produces:
  - `AdminRepository(string connectionString)`
  - `Task<IReadOnlyList<ClientRow>> ListClientsAsync()`；`ClientRow(string ClientId, string ClientName, bool IsEnabled, IReadOnlyList<string> Roles, int ActiveKeyCount)`
  - `Task CreateClientAsync(string clientId, string name)`；重複時抛 `DuplicateKeyException`
  - `Task SetClientEnabledAsync(string clientId, bool enabled)`
  - `Task<string> IssueKeyAsync(string clientId, string keyName, int expiryDays)` 回傳明文金鑰（唯一出口）
  - `Task RevokeKeyAsync(int keyId)`；`ListKeysAsync(string clientId)` 回傳 `KeyRow(int KeyId, string KeyName, bool IsEnabled, DateTime? ExpiresAt, DateTime CreatedAt)`，不含雜湊
  - `Task AssignRoleAsync(string clientId, string roleId)` / `RemoveRoleAsync(...)`
  - `Task<IReadOnlyList<RoleRow>> ListRolesAsync()`；`RoleRow(string RoleId, string RoleName, string Description, IReadOnlyList<string> Permissions)`
  - `Task CreateRoleAsync(string roleId, string name, string description)`；`UpdateRoleAsync(roleId, name, description)`；`DeleteRoleAsync(roleId)`（有 ClientRole 時丟 `InvalidOperationException("角色仍被用戶端使用")`）
  - `Task SetRolePermissionsAsync(string roleId, IReadOnlyList<string> permissionCodes)`（交易內整批取代）
  - `Task<IReadOnlyList<PermissionRow>> ListPermissionsAsync()`；`CreatePermissionAsync(code, desc)`；`UpdatePermissionAsync(code, desc)`；`DeletePermissionAsync(code)`（被 RolePermission 使用時丟 `InvalidOperationException`）
  - `Task<IReadOnlyList<AuditRow>> ListAuditAsync(int take)`
  - `AuditWriter`：`Task WriteAsync(string actor, string action, string targetType, string targetId, string? detail)` — 寫入 AdminAuditLog。`AdminRepository` 所有寫入方法皆以 `actor` 參數呼叫 `AuditWriter` 於同一交易內。
- 所有寫入方法的第一個參數皆為 `string actor`。

- [ ] **Step 1: 寫整合測試（先失敗）**：建立測試資料庫後，`CreateClientAsync("c1","n")` 再 `CreateClientAsync("c1","n")` 應丟 `DuplicateKeyException`；`DeleteRoleAsync` 有指派時丟 `InvalidOperationException`；`IssueKeyAsync` 回傳的 64 字元金鑰，其 Hash 能在 `ApiClientKey` 查到，且 `AdminAuditLog` 的 `Detail` 不含該金鑰。
- [ ] **Step 2: 執行，預期失敗。**
- [ ] **Step 3: 實作 AdminRepository**：Dapper 參數化查詢；每個寫入方法在交易內執行並同時寫入稽核；`IssueKeyAsync` 內部呼叫 `ApiKeyGenerator.Generate()`，只寫 `KeyHash`；`expiryDays` 以 `RbacValidator.IsValidExpiryDays` 驗證。
- [ ] **Step 4: 執行，預期通過。**

---

### Task 4: Web 專案骨架與授權

**Files:**
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Web/SKERPAPI.Admin.Web.csproj`（net10.0，引用 Core，套件 Microsoft.AspNetCore.Authentication.Negotiate）
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Web/Program.cs`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Web/appsettings.json`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Web/Pages/_ViewStart.cshtml`, `Pages/_ViewImports.cshtml`, `Pages/Shared/_Layout.cshtml`
- Create: `src/SKERPAPI.Admin/SKERPAPI.Admin.Web/Filters/AdminGroupFilter.cs`（或以 Razor Pages `AddAuthorizationBuilder` 的 fallback policy 實作）

**Interfaces:**
- Consumes: Task 2 `AdminGroupAuthorizer`，Task 3 `AdminRepository`
- Produces: 設定 `Admin:ConnectionString`（ConnectionStrings:RbacAdmin）、`Admin:AdminGroup`（字串，SID 或群組名稱）；所有頁面需 `AdminGroup` 授權；`Program` 註冊 `AdminRepository` 為 singleton。

- [ ] **Step 1: 寫 Program.cs**：`AddNegotiate()`；`FallbackPolicy` 要求已驗證且 `AdminGroupAuthorizer.IsInGroup`；`UseAuthentication/UseAuthorization`；`AddAntiforgery()`；`AdminRepository` singleton；`MapRazorPages`。
- [ ] **Step 2: 寫 appsettings.json**：`ConnectionStrings:RbacAdmin` 留空（說明註解於 README）、`Admin:AdminGroup` 留空。啟動時若任一為空即拋 `InvalidOperationException`（fail-fast）。
- [ ] **Step 3: 驗證**：`dotnet build` 成功；`dotnet run` 後無群組設定時啟動應報錯並說明缺少哪個設定。

---

### Task 5: 頁面（用戶端、角色、權限、設定、稽核、儀表板）

**Files:**
- Create: `Pages/Index.cshtml(.cs)`（儀表板：用戶端數、30 天內到期金鑰、最近稽核）
- Create: `Pages/Clients/Index.cshtml(.cs)`（列表、新增、啟停、發金鑰、停用金鑰、指派／移除角色；顯示一次性明文金鑰於 TempData 或同次回應，重新整理不再顯示）
- Create: `Pages/Roles/Index.cshtml(.cs)`（列表、新增、改名、刪除、權限勾選）
- Create: `Pages/Permissions/Index.cshtml(.cs)`（依模組分組、新增、改說明、刪除）
- Create: `Pages/Settings/Index.cshtml(.cs)`（唯讀 appSettings；含 `Secret`／`Password`／`Key` 字樣的值以 `••••` 遮蔽）
- Create: `Pages/Audit/Index.cshtml(.cs)`（最近 200 筆）

**Interfaces:**
- Consumes: Task 3 全部方法；Task 4 授權
- Produces: 所有 POST handler 帶 `[ValidateAntiForgeryToken]`（Razor Pages 預設），以 `User.Identity.Name` 作為 `actor`。

- [ ] **Step 1: 實作 Clients 頁**，金鑰明文只放在 `TempData["IssuedKey"]`，且 GET 讀取一次後即移除（Peek 後不保留）。
- [ ] **Step 2: 實作 Roles、Permissions 頁**，刪除被使用時以 `TempData["Error"]` 顯示 `InvalidOperationException` 訊息。
- [ ] **Step 3: 實作 Settings、Audit、Index 頁**。
- [ ] **Step 4: 驗證**：`dotnet build` 無錯誤、無警告新增。

---

### Task 6: 測試與方案整合

**Files:**
- Create: `tests/SKERPAPI.Admin.Tests/SKERPAPI.Admin.Tests.csproj`（MSTest 4.2.1、Moq 4.20.72、引用 Core 與 Web）
- Modify: `SKERPAPI.sln`（加入兩個新專案與測試專案）

- [ ] **Step 1: `dotnet sln add`** 三個專案。
- [ ] **Step 2: 執行** `dotnet test tests/SKERPAPI.Admin.Tests`，全部通過（整合測試若無 LocalDB 則 Inconclusive，須在結果中說明）。
- [ ] **Step 3: 執行** `dotnet build SKERPAPI.sln`，確認主系統未受影響。

---

### Task 7: 部署說明

**Files:**
- Create: `src/SKERPAPI.Admin/README.md`

- [ ] **Step 1: 寫明** IIS 設定（停用匿名、啟用 Windows 驗證）、AD 群組 SID 取得方式、資料庫帳號需要的權限（六張 RBAC 表與 AdminAuditLog 的 SELECT/INSERT/UPDATE/DELETE）、設定位置、`init-rbac-db.ps1` 需執行 003 腳本。
