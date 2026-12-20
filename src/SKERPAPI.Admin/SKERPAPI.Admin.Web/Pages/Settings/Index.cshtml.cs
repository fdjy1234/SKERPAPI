using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Security;

namespace SKERPAPI.Admin.Web.Pages.Settings;

/// <summary>唯讀檢視主系統 Web.config 的 appSettings；敏感值遮蔽。不提供寫入。</summary>
public sealed class IndexModel : PageModel
{
    private readonly AdminOptions _options;

    public IndexModel(AdminOptions options) => _options = options;

    public IReadOnlyList<(string Key, string Value)> Entries { get; private set; } = Array.Empty<(string, string)>();
    public string? ErrorMessage { get; private set; }
    public string? SourcePath => _options.MainWebConfigPath;

    public void OnGet()
    {
        if (string.IsNullOrWhiteSpace(_options.MainWebConfigPath))
        {
            ErrorMessage = "尚未設定 Admin:MainWebConfigPath，無法讀取主系統設定。";
            return;
        }
        if (!System.IO.File.Exists(_options.MainWebConfigPath))
        {
            ErrorMessage = "找不到主系統的 Web.config，請確認 Admin:MainWebConfigPath。";
            return;
        }

        var doc = XDocument.Load(_options.MainWebConfigPath);
        Entries = (doc.Root?.Element("appSettings")?.Elements("add") ?? Enumerable.Empty<XElement>())
            .Select(e => (
                Key: e.Attribute("key")?.Value ?? string.Empty,
                Value: SettingsMasker.Mask(e.Attribute("key")?.Value ?? string.Empty, e.Attribute("value")?.Value ?? string.Empty)))
            .Where(e => e.Key.Length > 0)
            .ToList();
    }
}
