-- SKERPAPI RBAC 管理網頁的稽核紀錄。可重複執行；已存在的資料表不會變動。
-- 寫入者為管理網頁（src/SKERPAPI.Admin），Detail 不得含金鑰明文或雜湊。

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
