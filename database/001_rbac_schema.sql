-- SKERPAPI RBAC 資料表（SQL Server）。可重複執行；已存在的資料表不會變動。

IF OBJECT_ID(N'dbo.ApiClient', N'U') IS NULL
CREATE TABLE dbo.ApiClient
(
    ClientId   VARCHAR(64)   NOT NULL CONSTRAINT PK_ApiClient PRIMARY KEY,
    ClientName NVARCHAR(100) NOT NULL,
    IsEnabled  BIT           NOT NULL CONSTRAINT DF_ApiClient_IsEnabled DEFAULT (1),
    CreatedAt  DATETIME2(0)  NOT NULL CONSTRAINT DF_ApiClient_CreatedAt DEFAULT (SYSUTCDATETIME()),
    UpdatedAt  DATETIME2(0)  NOT NULL CONSTRAINT DF_ApiClient_UpdatedAt DEFAULT (SYSUTCDATETIME())
);

-- 只存金鑰的 SHA-256 雜湊。一個用戶端可有多把金鑰，以便輪替。
IF OBJECT_ID(N'dbo.ApiClientKey', N'U') IS NULL
CREATE TABLE dbo.ApiClientKey
(
    KeyId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApiClientKey PRIMARY KEY,
    ClientId  VARCHAR(64)   NOT NULL CONSTRAINT FK_ApiClientKey_ApiClient REFERENCES dbo.ApiClient (ClientId),
    KeyHash   BINARY(32)    NOT NULL CONSTRAINT UQ_ApiClientKey_KeyHash UNIQUE,
    KeyName   NVARCHAR(100) NOT NULL,
    IsEnabled BIT           NOT NULL CONSTRAINT DF_ApiClientKey_IsEnabled DEFAULT (1),
    ExpiresAt DATETIME2(0)  NULL,     -- UTC；NULL 表示不過期
    CreatedAt DATETIME2(0)  NOT NULL CONSTRAINT DF_ApiClientKey_CreatedAt DEFAULT (SYSUTCDATETIME())
);

IF OBJECT_ID(N'dbo.Role', N'U') IS NULL
CREATE TABLE dbo.[Role]
(
    RoleId      VARCHAR(64)   NOT NULL CONSTRAINT PK_Role PRIMARY KEY,
    RoleName    NVARCHAR(100) NOT NULL,
    Description NVARCHAR(200) NULL
);

-- 格式 module:resource:action，任一段可為萬用字元 *
IF OBJECT_ID(N'dbo.Permission', N'U') IS NULL
CREATE TABLE dbo.[Permission]
(
    PermissionCode VARCHAR(100)  NOT NULL CONSTRAINT PK_Permission PRIMARY KEY
        CONSTRAINT CK_Permission_Format CHECK (PermissionCode LIKE '%_:%_:%_' AND PermissionCode NOT LIKE '%:%:%:%'),
    Description    NVARCHAR(200) NULL
);

IF OBJECT_ID(N'dbo.ClientRole', N'U') IS NULL
CREATE TABLE dbo.ClientRole
(
    ClientId VARCHAR(64) NOT NULL CONSTRAINT FK_ClientRole_ApiClient REFERENCES dbo.ApiClient (ClientId),
    RoleId   VARCHAR(64) NOT NULL CONSTRAINT FK_ClientRole_Role REFERENCES dbo.[Role] (RoleId),
    CONSTRAINT PK_ClientRole PRIMARY KEY (ClientId, RoleId)
);

IF OBJECT_ID(N'dbo.RolePermission', N'U') IS NULL
CREATE TABLE dbo.RolePermission
(
    RoleId         VARCHAR(64)  NOT NULL CONSTRAINT FK_RolePermission_Role REFERENCES dbo.[Role] (RoleId),
    PermissionCode VARCHAR(100) NOT NULL CONSTRAINT FK_RolePermission_Permission REFERENCES dbo.[Permission] (PermissionCode),
    CONSTRAINT PK_RolePermission PRIMARY KEY (RoleId, PermissionCode)
);
