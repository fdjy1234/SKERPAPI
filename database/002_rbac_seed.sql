-- SKERPAPI RBAC 初始權限與角色。可重複執行；已存在的角色不會被覆寫。
-- 權限代碼需與 SKERPAPI.Core/Permissions/RbacPermissions.cs 一致。
-- 用戶端與金鑰不在此建立，請使用 scripts/new-api-key.ps1。
SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO dbo.[Permission] (PermissionCode, Description)
SELECT v.PermissionCode, v.Description
FROM (VALUES
    ('aoi:status:query',       N'查詢 AOI 系統狀態'),
    ('aoi:inspection:query',   N'查詢 AOI 檢測歷史'),
    ('aoi:inspection:execute', N'執行 AOI 檢測'),
    ('aoi:device:query',       N'查詢 AOI 設備'),
    ('aoi:*:*',                N'AOI 模組全部權限'),
    ('car:system:query',       N'查詢 CAR 系統資訊'),
    ('car:vehicle:query',      N'查詢車輛'),
    ('car:vehicle:create',     N'新增車輛'),
    ('car:maintenance:query',  N'查詢維修紀錄'),
    ('car:maintenance:create', N'新增維修紀錄'),
    ('car:*:*',                N'CAR 模組全部權限')
) AS v (PermissionCode, Description)
WHERE NOT EXISTS (SELECT 1 FROM dbo.[Permission] p WHERE p.PermissionCode = v.PermissionCode);

-- 只為本次新建的角色指派權限，避免重跑時還原已被調整的授權
DECLARE @NewRoles TABLE (RoleId VARCHAR(64) PRIMARY KEY);

INSERT INTO dbo.[Role] (RoleId, RoleName, Description)
OUTPUT inserted.RoleId INTO @NewRoles
SELECT v.RoleId, v.RoleName, v.Description
FROM (VALUES
    ('AOI_Operator', N'AOI 操作員', N'查詢與執行 AOI 檢測'),
    ('AOI_Admin',    N'AOI 管理員', N'AOI 模組全部權限'),
    ('CAR_Operator', N'CAR 操作員', N'查詢與新增車輛、維修紀錄'),
    ('CAR_Admin',    N'CAR 管理員', N'CAR 模組全部權限')
) AS v (RoleId, RoleName, Description)
WHERE NOT EXISTS (SELECT 1 FROM dbo.[Role] r WHERE r.RoleId = v.RoleId);

INSERT INTO dbo.RolePermission (RoleId, PermissionCode)
SELECT v.RoleId, v.PermissionCode
FROM (VALUES
    ('AOI_Operator', 'aoi:status:query'),
    ('AOI_Operator', 'aoi:inspection:query'),
    ('AOI_Operator', 'aoi:inspection:execute'),
    ('AOI_Operator', 'aoi:device:query'),
    ('AOI_Admin',    'aoi:*:*'),
    ('CAR_Operator', 'car:system:query'),
    ('CAR_Operator', 'car:vehicle:query'),
    ('CAR_Operator', 'car:vehicle:create'),
    ('CAR_Operator', 'car:maintenance:query'),
    ('CAR_Operator', 'car:maintenance:create'),
    ('CAR_Admin',    'car:*:*')
) AS v (RoleId, PermissionCode)
JOIN @NewRoles n ON n.RoleId = v.RoleId;

COMMIT TRANSACTION;
