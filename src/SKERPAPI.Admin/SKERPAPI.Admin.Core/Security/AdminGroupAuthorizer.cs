using System.Security.Claims;

namespace SKERPAPI.Admin.Core.Security;

/// <summary>判斷已驗證的 Windows 使用者是否屬於管理群組（以 SID 或群組名稱比對）。</summary>
public static class AdminGroupAuthorizer
{
    public static bool IsInGroup(ClaimsPrincipal? user, string? groupSidOrName)
    {
        if (user?.Identity is null || !user.Identity.IsAuthenticated)
            return false;
        if (string.IsNullOrWhiteSpace(groupSidOrName))
            return false;

        if (user.Claims.Any(c => c.Type == ClaimTypes.GroupSid &&
                                 string.Equals(c.Value, groupSidOrName, StringComparison.OrdinalIgnoreCase)))
            return true;

        return user.IsInRole(groupSidOrName);
    }
}
