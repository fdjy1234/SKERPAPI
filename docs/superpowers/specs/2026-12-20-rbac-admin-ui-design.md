# SKERPAPI RBAC 管理網頁 — 設計文件

> **狀態**：待確認（尚未核准，未開始實作）
> **日期**：2026-12-20
> **範圍**：新增一個獨立專案（Web UI），用來管理 SKERPAPI 的 RBAC 資料與部分設定。

---

## 1. 意圖與原因

目前 RBAC 的管理靠 SQL 腳本與 PowerShell（例如 `scripts/new-api-key.ps1`），只有會用命令列的人能改。
希望提供一個內網網頁，讓授權的管理員可以直接在瀏覽器中管理用戶端、API 金鑰、角色與權限，
並且以 Windows 帳號與 AD 群組控制誰能進入。

**成功的樣子**：管理員能不開命令列完成新增用戶端、發金鑰、輪替金鑰、停用金鑰、調整角色權限；
每一次變更都留下可追查的紀錄。

## 2. 目標 / 非目標 / 反目標

**目標（第一階段）**
- 管理 `ApiClient`：新增、停用／啟用、改名。
- 管理 `ApiClientKey`：為用戶端產生金鑰（只顯示一次）、停用、設定到期日；支援輪替（同一用戶端多把金鑰）。
- 管理 `Role`：新增、修改名稱與說明、刪除（無人使用時）。
- 管理 `Permission`：新增、修改說明、刪除（無人使用時）。權限代碼格式需符合 `module:resource:action`，含 `*` 萬用字元的規則與資料庫 `CK_Permission_Format` 一致。
- 管理對應關係：用戶端 ↔ 角色（`ClientRole`）、角色 ↔ 權限（`RolePermission`）。
- 系統設定**唯讀**檢視：列出 Web.config `appSettings` 中的設定值（敏感值如 `Jwt:Secret` 遮蔽）。
- 所有寫入操作記錄到稽核紀錄（誰、何時、做了什麼、對象）。

**非目標（第一階段不做）**
- 不修改 Web.config（需要重啟應用程式，留待第二階段再決定）。
- 不管理人員帳號或密碼（系統目前未對接帳號系統，OAuth password grant 預設停用）。
- 不建立或修改 SKERPAPI 主 API 的程式碼與權限常數（`RbacPermissions.cs` 維持不變）。
- 不做金鑰使用量統計或儀表板。

**反目標（若發生即視為失敗）**
- 管理網頁的權限被繞過，讓未授權的人能改 RBAC。
- 明文金鑰或金鑰雜湊出現在紀錄檔、頁面或 API 回應中，除了「建立當下顯示一次」的明文金鑰。
- 管理網頁使用主 API 的唯讀資料庫帳號，或為了寫入而放寬主 API 的權限。
- 管理網頁的故障導致主 API 無法驗證（兩者應可獨立部署）。

## 3. 限制（來自現有系統）

- **資料庫權限**：`Web.config` 註解明定主 API 的執行帳號只需要 SELECT。管理網頁必須使用另一組帳號，且只授權這六張表（`ApiClient`、`ApiClientKey`、`Role`、`Permission`、`ClientRole`、`RolePermission`）的 SELECT、INSERT、UPDATE、DELETE。
- **快取延遲**：`RbacCacheTtlSeconds`（預設 60 秒）。角色與權限的異動最多 60 秒後生效；金鑰查詢（`FindClientIdAsync`）未快取，所以金鑰停用或到期後立即生效。網頁需在變更後顯示此提示。
- **金鑰格式**：沿用 `new-api-key.ps1` 的做法：32 bytes 隨機值，十六進位小寫字串，資料庫只存 SHA-256 雜湊。兩者產生的金鑰必須能互相驗證（同一套演算法）。
- **既有執行環境**：主系統為 .NET Framework 4.8（IIS + OWIN）。管理網頁是獨立程序，不必與主系統同一框架。
- **既有測試框架**：MSTest 4.2.1 + Moq（見 `tests/SKERPAPI.Core.Tests`）。

## 4. 登入與授權模型（已確認：Windows 群組登入）

1. 網頁部署在 IIS，只啟用 **Windows 驗證（Negotiate / Kerberos）**，匿名存取關閉。
2. 設定檔中指定 **管理員 AD 群組**（例如 `SKERPAPI-RBAC-Admins`，以 SID 或群組名稱設定）。
3. 每個請求在伺服器端檢查使用者是否屬於該群組；不屬於者回應 403。預設拒絕。
4. 唯讀檢視的群組（若需要）與寫入群組分開設定；第一階段只設一個群組，兩者都可進入寫入功能（我的決定，可再討論）。
5. 所有 POST／PUT／DELETE 需要防偽造請求（Anti-forgery token）。
6. 網頁不保存任何密碼；管理員身分來源只有 Windows 驗證結果。

## 5. 資料庫存取

- 管理網頁使用 **獨立的 SQL 帳號或 AD 服務帳號**，連線字串放在管理網頁的設定檔（不進版本控制，部署時由環境變數或受保護的設定注入）。
- 只授權上述六張表與一張稽核表的必要權限。
- 所有寫入以交易（transaction）包住；唯一鍵衝突與外鍵錯誤回傳可理解的訊息。

**新增稽核表（需要新的 SQL 腳本 `database/003_admin_audit.sql`）**

```
dbo.AdminAuditLog (
  AuditId     BIGINT IDENTITY PRIMARY KEY,
  OccurredAt  DATETIME2(0)  NOT NULL DEFAULT SYSUTCDATETIME(),
  Actor       NVARCHAR(256) NOT NULL,   -- Windows 帳號 (DOMAIN\user)
  Action      VARCHAR(50)   NOT NULL,   -- 例：CreateClient、IssueKey、RevokeKey、AssignRole
  TargetType  VARCHAR(50)   NOT NULL,
  TargetId    NVARCHAR(128) NOT NULL,
  Detail      NVARCHAR(1000) NULL       -- 變更前後摘要，絕不含金鑰本身或雜湊
)
```

## 6. 功能頁面（大綱）

- **儀表板**：用戶端數、金鑰即將到期（30 天內）清單、最近的稽核紀錄。
- **用戶端**：列表、搜尋、新增、停用／啟用、管理金鑰（發新金鑰、停用金鑰、顯示到期日）、指派角色。
- **角色**：列表、新增、編輯、刪除（有指派時拒絕刪除並說明原因）、管理權限勾選。
- **權限**：列表（依模組分組）、新增、編輯說明、刪除（被角色使用時拒絕）。
- **系統設定（唯讀）**：列出 appSettings，敏感值遮蔽。
- **稽核紀錄**：可依時間、操作者、動作篩選。

**發金鑰流程**：選擇用戶端與名稱、到期天數 → 伺服器產生金鑰並寫入雜湊 → 頁面顯示明文金鑰一次，並提示「關閉後無法再看到」→ 離開頁面後不再顯示。

## 7. 方案比較（Approaches）

| 方案 | 做法 | 優點 | 缺點 |
|---|---|---|---|
| **A. ASP.NET Core Razor Pages（建議）** | 新專案 net10.0，伺服器端渲染，Dapper 存取資料庫，IIS 上用 Windows 驗證 | 內建 Windows 驗證與防偽造支援；程式少；與主系統隔離 | 與主系統技術不同，團隊要懂兩種框架 |
| B. ASP.NET MVC 5 on .NET Framework 4.8 | 與主系統同框架 | 與主系統技術一致 | 舊框架，之後維護成本高 |
| C. 前後端分離（SPA + Web API） | 前端 React 或 Vue，後端獨立 API | 介面彈性高 | 工作量明顯增加，要額外處理 API 驗證；對第一階段過度設計 |

**選擇**：A（已由你的登入方式選擇間接確認方向；框架選擇由我決定，若要 B 請告知）。

## 8. 專案結構（建議）

```
src/SKERPAPI.Admin/
  SKERPAPI.Admin.Web/          新增的 Razor Pages 網站
  SKERPAPI.Admin.Core/         資料存取與業務規則（不依賴 Web 框架，方便測試）
tests/SKERPAPI.Admin.Tests/    MSTest 單元測試
database/003_admin_audit.sql   稽核表
```

加入 `SKERPAPI.sln`。主系統程式碼不做功能變更。

## 9. 測試策略

- 單元測試：權限代碼格式驗證、金鑰產生與雜湊（與 PowerShell 腳本結果對照）、群組授權判斷、稽核寫入。
- 整合測試：以 `tests/Shared/TestRbacDatabase.cs` 的模式建立測試資料庫，驗證增刪改與外鍵錯誤。
- 端到端：發一把金鑰，用它呼叫主 API 的一個端點，確認權限生效；停用後確認立即失效；調整角色後在 60 秒內生效。
- 安全測試：非群組成員存取回應 403；未帶防偽造權杖的 POST 被拒絕；金鑰不出現在紀錄檔。

## 10. 交付定義（Done）

- 上述第一階段功能全部可用，並有測試通過的紀錄。
- 部署說明文件（IIS 設定、Windows 驗證、資料庫帳號、設定檔位置）。
- 稽核表已建立，且每一種寫入操作都有紀錄。

## 11. 留給實作者的決定（我的預設，可改）

- 第一階段不做多語系，介面以繁體中文為主，與既有文件一致。
- 刪除採「被使用時拒絕」，不做連帶刪除。
- 稽核紀錄保留期限不自動清除。
- 管理網頁預設 Port 或 IIS 站台名稱，部署時再定。
- 主 API 不需要知道管理網頁存在。

## 12. 需要你確認的事項

1. 框架採方案 A（ASP.NET Core Razor Pages），還是改用方案 B？
2. 管理群組與唯讀群組是否要分開？（目前預設只用一個群組）
3. 是否同意新增 `AdminAuditLog` 稽核表（`database/003_admin_audit.sql`）？
