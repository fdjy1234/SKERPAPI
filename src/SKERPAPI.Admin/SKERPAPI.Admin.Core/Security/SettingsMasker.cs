namespace SKERPAPI.Admin.Core.Security;

/// <summary>唯讀設定頁用：遮蔽含敏感字樣的設定值。</summary>
public static class SettingsMasker
{
    private static readonly string[] SensitiveMarkers =
    {
        "Secret", "Password", "PrivateKey", "ConnectionString"
    };

    public static string Mask(string key, string value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        return SensitiveMarkers.Any(m => key.Contains(m, StringComparison.OrdinalIgnoreCase))
            ? "••••（已遮蔽）"
            : value;
    }
}
