using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SKERPAPI.Admin.Core.Security;
using SKERPAPI.Admin.Core.Validation;

namespace SKERPAPI.Admin.Core.Data;

/// <summary>
/// RBAC 資料存取與稽核。所有寫入皆在同一交易內完成，並寫入 dbo.AdminAuditLog。
/// 第一個參數 actor 為操作者的 Windows 帳號（DOMAIN\user）。
/// </summary>
public sealed class AdminRepository
{
    private const int SqlErrorDuplicateKey = 2627;
    private const int SqlErrorUniqueIndex = 2601;
    private const int SqlErrorForeignKey = 547;

    private readonly string _connectionString;

    public AdminRepository(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    // ───── Clients ─────

    public async Task<IReadOnlyList<ClientRow>> ListClientsAsync()
    {
        const string sql = @"
SELECT c.ClientId, c.ClientName, c.IsEnabled,
       (SELECT COUNT(*) FROM dbo.ApiClientKey k
         WHERE k.ClientId = c.ClientId AND k.IsEnabled = 1
           AND (k.ExpiresAt IS NULL OR k.ExpiresAt > SYSUTCDATETIME())) AS ActiveKeyCount
FROM dbo.ApiClient c
ORDER BY c.ClientId;

SELECT cr.ClientId, cr.RoleId FROM dbo.ClientRole cr ORDER BY cr.ClientId, cr.RoleId;";

        await using var connection = await OpenAsync();
        using var results = await connection.QueryMultipleAsync(sql);
        var clients = (await results.ReadAsync<(string ClientId, string ClientName, bool IsEnabled, int ActiveKeyCount)>()).ToList();
        var roles = (await results.ReadAsync<(string ClientId, string RoleId)>()).ToLookup(r => r.ClientId, r => r.RoleId);

        return clients.Select(c => new ClientRow(
            c.ClientId, c.ClientName, c.IsEnabled,
            roles[c.ClientId].ToList(), c.ActiveKeyCount)).ToList();
    }

    public Task CreateClientAsync(string actor, string clientId, string clientName) =>
        WriteAsync(actor, "CreateClient", "Client", clientId, $"名稱：{clientName}", async (connection, tx) =>
        {
            RequireValidClientId(clientId);
            RequireName(clientName, nameof(clientName));
            await MapDuplicateAsync(() => connection.ExecuteAsync(
                "INSERT INTO dbo.ApiClient (ClientId, ClientName) VALUES (@clientId, @clientName);",
                new { clientId, clientName }, tx), $"用戶端 '{clientId}' 已存在");
        });

    public Task SetClientEnabledAsync(string actor, string clientId, bool enabled) =>
        WriteAsync(actor, enabled ? "EnableClient" : "DisableClient", "Client", clientId, null, async (connection, tx) =>
        {
            var rows = await connection.ExecuteAsync(
                "UPDATE dbo.ApiClient SET IsEnabled = @enabled, UpdatedAt = SYSUTCDATETIME() WHERE ClientId = @clientId;",
                new { clientId, enabled }, tx);
            RequireFound(rows, $"用戶端 '{clientId}' 不存在");
        });

    public Task AssignRoleAsync(string actor, string clientId, string roleId) =>
        WriteAsync(actor, "AssignRole", "Client", clientId, $"角色：{roleId}", async (connection, tx) =>
        {
            var clientExists = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.ApiClient WHERE ClientId = @clientId;", new { clientId }, tx);
            RequireFound(clientExists, $"用戶端 '{clientId}' 不存在");

            var roleExists = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.[Role] WHERE RoleId = @roleId;", new { roleId }, tx);
            RequireFound(roleExists, $"角色 '{roleId}' 不存在");

            await connection.ExecuteAsync(@"
IF NOT EXISTS (SELECT 1 FROM dbo.ClientRole WHERE ClientId = @clientId AND RoleId = @roleId)
    INSERT INTO dbo.ClientRole (ClientId, RoleId) VALUES (@clientId, @roleId);",
                new { clientId, roleId }, tx);
        });

    public Task RemoveRoleAsync(string actor, string clientId, string roleId) =>
        WriteAsync(actor, "RemoveRole", "Client", clientId, $"角色：{roleId}", async (connection, tx) =>
        {
            await connection.ExecuteAsync(
                "DELETE FROM dbo.ClientRole WHERE ClientId = @clientId AND RoleId = @roleId;",
                new { clientId, roleId }, tx);
        });

    // ───── Keys ─────

    /// <summary>發出新金鑰。唯一回傳明文金鑰的方法；呼叫端須只顯示一次。</summary>
    public async Task<string> IssueKeyAsync(string actor, string clientId, string keyName, int? expiryDays)
    {
        RequireName(keyName, nameof(keyName));
        // 留空或非數字不可視為 0，否則會發出永不過期的金鑰
        if (expiryDays is not { } days)
            throw new ArgumentException("請填寫到期天數（0 = 不過期）");
        if (!RbacValidator.IsValidExpiryDays(days))
            throw new ArgumentOutOfRangeException(nameof(expiryDays), "到期天數須介於 0 與 3650 之間");

        var generated = ApiKeyGenerator.Generate();
        await WriteAsync(actor, "IssueKey", "ApiKey", clientId, $"名稱：{keyName}；到期天數：{(days == 0 ? "不過期" : days.ToString())}", async (connection, tx) =>
        {
            var rows = await connection.ExecuteAsync(@"
INSERT INTO dbo.ApiClientKey (ClientId, KeyHash, KeyName, ExpiresAt)
SELECT c.ClientId, @hash, @keyName,
       CASE WHEN @days = 0 THEN NULL ELSE DATEADD(DAY, @days, SYSUTCDATETIME()) END
FROM dbo.ApiClient c WHERE c.ClientId = @clientId;",
                new { clientId, hash = generated.KeyHash, keyName, days }, tx);
            RequireFound(rows, $"用戶端 '{clientId}' 不存在");
        });
        return generated.PlainKey;
    }

    public async Task<IReadOnlyList<KeyRow>> ListKeysAsync(string clientId)
    {
        await using var connection = await OpenAsync();
        var rows = await connection.QueryAsync<KeyRow>(@"
SELECT KeyId, KeyName, IsEnabled, ExpiresAt, CreatedAt
FROM dbo.ApiClientKey WHERE ClientId = @clientId ORDER BY CreatedAt DESC, KeyId DESC;",
            new { clientId });
        return rows.ToList();
    }

    public Task RevokeKeyAsync(string actor, int keyId) =>
        WriteAsync(actor, "RevokeKey", "ApiKey", keyId.ToString(), null, async (connection, tx) =>
        {
            var rows = await connection.ExecuteAsync(
                "UPDATE dbo.ApiClientKey SET IsEnabled = 0 WHERE KeyId = @keyId;",
                new { keyId }, tx);
            RequireFound(rows, $"金鑰 {keyId} 不存在");
        });

    // ───── Roles ─────

    public async Task<IReadOnlyList<RoleRow>> ListRolesAsync()
    {
        const string sql = @"
SELECT RoleId, RoleName, Description FROM dbo.[Role] ORDER BY RoleId;
SELECT RoleId, PermissionCode FROM dbo.RolePermission ORDER BY RoleId, PermissionCode;";

        await using var connection = await OpenAsync();
        using var results = await connection.QueryMultipleAsync(sql);
        var roles = (await results.ReadAsync<(string RoleId, string RoleName, string? Description)>()).ToList();
        var perms = (await results.ReadAsync<(string RoleId, string PermissionCode)>()).ToLookup(p => p.RoleId, p => p.PermissionCode);

        return roles.Select(r => new RoleRow(r.RoleId, r.RoleName, r.Description, perms[r.RoleId].ToList())).ToList();
    }

    public Task CreateRoleAsync(string actor, string roleId, string roleName, string? description) =>
        WriteAsync(actor, "CreateRole", "Role", roleId, $"名稱：{roleName}", async (connection, tx) =>
        {
            if (!RbacValidator.IsValidRoleId(roleId))
                throw new ArgumentException("角色代碼只能包含英數字與底線，且不得超過 64 字元", nameof(roleId));
            RequireName(roleName, nameof(roleName));
            await MapDuplicateAsync(() => connection.ExecuteAsync(
                "INSERT INTO dbo.[Role] (RoleId, RoleName, Description) VALUES (@roleId, @roleName, @description);",
                new { roleId, roleName, description }, tx), $"角色 '{roleId}' 已存在");
        });

    public Task UpdateRoleAsync(string actor, string roleId, string roleName, string? description) =>
        WriteAsync(actor, "UpdateRole", "Role", roleId, $"名稱：{roleName}", async (connection, tx) =>
        {
            RequireName(roleName, nameof(roleName));
            var rows = await connection.ExecuteAsync(
                "UPDATE dbo.[Role] SET RoleName = @roleName, Description = @description WHERE RoleId = @roleId;",
                new { roleId, roleName, description }, tx);
            RequireFound(rows, $"角色 '{roleId}' 不存在");
        });

    public Task DeleteRoleAsync(string actor, string roleId) =>
        WriteAsync(actor, "DeleteRole", "Role", roleId, null, async (connection, tx) =>
        {
            var inUse = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.ClientRole WHERE RoleId = @roleId;", new { roleId }, tx);
            if (inUse > 0)
                throw new InvalidOperationException($"角色 '{roleId}' 仍被 {inUse} 個用戶端使用，請先移除指派");

            await connection.ExecuteAsync("DELETE FROM dbo.RolePermission WHERE RoleId = @roleId;", new { roleId }, tx);
            var rows = await connection.ExecuteAsync("DELETE FROM dbo.[Role] WHERE RoleId = @roleId;", new { roleId }, tx);
            RequireFound(rows, $"角色 '{roleId}' 不存在");
        });

    /// <summary>整批取代角色的權限清單。</summary>
    public Task SetRolePermissionsAsync(string actor, string roleId, IReadOnlyList<string> permissionCodes) =>
        WriteAsync(actor, "SetRolePermissions", "Role", roleId, $"權限：{string.Join(", ", permissionCodes)}", async (connection, tx) =>
        {
            var exists = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.[Role] WHERE RoleId = @roleId;", new { roleId }, tx);
            if (exists == 0)
                throw new InvalidOperationException($"角色 '{roleId}' 不存在");

            var distinct = permissionCodes.Distinct(StringComparer.Ordinal).ToList();
            foreach (var code in distinct)
            {
                if (!RbacValidator.IsValidPermissionCode(code))
                    throw new ArgumentException($"權限代碼格式錯誤：{code}", nameof(permissionCodes));
            }

            await connection.ExecuteAsync("DELETE FROM dbo.RolePermission WHERE RoleId = @roleId;", new { roleId }, tx);
            foreach (var code in distinct)
            {
                try
                {
                    await connection.ExecuteAsync(
                        "INSERT INTO dbo.RolePermission (RoleId, PermissionCode) VALUES (@roleId, @code);",
                        new { roleId, code }, tx);
                }
                catch (SqlException ex) when (ex.Number == SqlErrorForeignKey)
                {
                    throw new KeyNotFoundException($"權限 '{code}' 不存在，可能已被刪除。角色權限未變更，請重新勾選後再儲存");
                }
            }
        });

    // ───── Permissions ─────

    public async Task<IReadOnlyList<PermissionRow>> ListPermissionsAsync()
    {
        await using var connection = await OpenAsync();
        var rows = await connection.QueryAsync<PermissionRow>(
            "SELECT PermissionCode, Description FROM dbo.[Permission] ORDER BY PermissionCode;");
        return rows.ToList();
    }

    public Task CreatePermissionAsync(string actor, string permissionCode, string? description) =>
        WriteAsync(actor, "CreatePermission", "Permission", permissionCode, $"說明：{description}", async (connection, tx) =>
        {
            if (!RbacValidator.IsValidPermissionCode(permissionCode))
                throw new ArgumentException("權限代碼格式須為 module:resource:action（各段可用 *）", nameof(permissionCode));
            await MapDuplicateAsync(() => connection.ExecuteAsync(
                "INSERT INTO dbo.[Permission] (PermissionCode, Description) VALUES (@permissionCode, @description);",
                new { permissionCode, description }, tx), $"權限 '{permissionCode}' 已存在");
        });

    public Task UpdatePermissionAsync(string actor, string permissionCode, string? description) =>
        WriteAsync(actor, "UpdatePermission", "Permission", permissionCode, $"說明：{description}", async (connection, tx) =>
        {
            var rows = await connection.ExecuteAsync(
                "UPDATE dbo.[Permission] SET Description = @description WHERE PermissionCode = @permissionCode;",
                new { permissionCode, description }, tx);
            RequireFound(rows, $"權限 '{permissionCode}' 不存在");
        });

    public Task DeletePermissionAsync(string actor, string permissionCode) =>
        WriteAsync(actor, "DeletePermission", "Permission", permissionCode, null, async (connection, tx) =>
        {
            var inUse = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.RolePermission WHERE PermissionCode = @permissionCode;",
                new { permissionCode }, tx);
            if (inUse > 0)
                throw new InvalidOperationException($"權限 '{permissionCode}' 仍被 {inUse} 個角色使用，請先從角色移除");

            var rows = await connection.ExecuteAsync(
                "DELETE FROM dbo.[Permission] WHERE PermissionCode = @permissionCode;",
                new { permissionCode }, tx);
            RequireFound(rows, $"權限 '{permissionCode}' 不存在");
        });

    // ───── Audit ─────

    public async Task<IReadOnlyList<AuditRow>> ListAuditAsync(int take)
    {
        await using var connection = await OpenAsync();
        var rows = await connection.QueryAsync<AuditRow>(@"
SELECT TOP (@take) AuditId, OccurredAt, Actor, Action, TargetType, TargetId, Detail
FROM dbo.AdminAuditLog ORDER BY AuditId DESC;",
            new { take });
        return rows.ToList();
    }

    // ───── Helpers ─────

    private async Task WriteAsync(
        string actor,
        string action,
        string targetType,
        string targetId,
        string? detail,
        Func<SqlConnection, SqlTransaction, Task> mutation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        await using var connection = await OpenAsync();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await mutation(connection, tx);
            await connection.ExecuteAsync(@"
INSERT INTO dbo.AdminAuditLog (Actor, Action, TargetType, TargetId, Detail)
VALUES (@actor, @action, @targetType, @targetId, @detail);",
                new { actor, action, targetType, targetId, detail = Truncate(detail, 1000) }, tx);
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task MapDuplicateAsync(Func<Task<int>> action, string message)
    {
        try
        {
            await action();
        }
        catch (SqlException ex) when (ex.Number is SqlErrorDuplicateKey or SqlErrorUniqueIndex)
        {
            throw new DuplicateKeyException(message);
        }
    }

    private static void RequireValidClientId(string clientId)
    {
        if (!RbacValidator.IsValidClientId(clientId))
            throw new ArgumentException("用戶端 ID 只能包含英數字、點、底線與連字號，且不得超過 64 字元", nameof(clientId));
    }

    private static void RequireName(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 100)
            throw new ArgumentException("名稱不可為空，且不得超過 100 字元", paramName);
    }

    private static void RequireFound(int rows, string message)
    {
        if (rows == 0)
            throw new KeyNotFoundException(message);
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
