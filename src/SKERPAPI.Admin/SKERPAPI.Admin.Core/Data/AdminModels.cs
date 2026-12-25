namespace SKERPAPI.Admin.Core.Data;

public sealed record ClientRow(
    string ClientId,
    string ClientName,
    bool IsEnabled,
    IReadOnlyList<string> Roles,
    int ActiveKeyCount);

/// <summary>金鑰列；不含雜湊與明文。</summary>
public sealed record KeyRow(
    int KeyId,
    string KeyName,
    bool IsEnabled,
    DateTime? ExpiresAt,
    DateTime CreatedAt);

public sealed record RoleRow(
    string RoleId,
    string RoleName,
    string? Description,
    IReadOnlyList<string> Permissions);

public sealed record PermissionRow(string PermissionCode, string? Description);

public sealed record AuditRow(
    long AuditId,
    DateTime OccurredAt,
    string Actor,
    string Action,
    string TargetType,
    string TargetId,
    string? Detail);

/// <summary>同名 ID 或代碼已存在。</summary>
public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string message) : base(message) { }
}
