using System.Text.RegularExpressions;

namespace SKERPAPI.Admin.Core.Validation;

/// <summary>RBAC 輸入驗證。規則與資料庫約束及 scripts/new-api-key.ps1 一致。</summary>
public static partial class RbacValidator
{
    public const int MaxExpiryDays = 3650;

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ClientIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex RoleIdPattern();

    // module:resource:action，各段為 * 或小寫英數底線；總長 ≤ 100
    [GeneratedRegex(@"^(\*|[a-z0-9_]+):(\*|[a-z0-9_]+):(\*|[a-z0-9_]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex PermissionPattern();

    public static bool IsValidClientId(string? value) =>
        value is not null && ClientIdPattern().IsMatch(value);

    public static bool IsValidRoleId(string? value) =>
        value is not null && RoleIdPattern().IsMatch(value);

    public static bool IsValidPermissionCode(string? value) =>
        value is not null && value.Length <= 100 && PermissionPattern().IsMatch(value);

    /// <summary>0 = 不過期；1 到 3650 天之間有效。</summary>
    public static bool IsValidExpiryDays(int days) => days >= 0 && days <= MaxExpiryDays;
}
