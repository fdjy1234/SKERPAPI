using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages;

public sealed class IndexModel : AdminPageModel
{
    public IndexModel(AdminRepository repo) : base(repo) { }

    public int ClientCount { get; private set; }
    public int EnabledClientCount { get; private set; }
    public IReadOnlyList<ExpiringKey> ExpiringKeys { get; private set; } = Array.Empty<ExpiringKey>();
    public IReadOnlyList<AuditRow> RecentAudit { get; private set; } = Array.Empty<AuditRow>();

    public sealed record ExpiringKey(string ClientId, string KeyName, DateTime ExpiresAt);

    public async Task OnGetAsync()
    {
        var clients = await Repo.ListClientsAsync();
        ClientCount = clients.Count;
        EnabledClientCount = clients.Count(c => c.IsEnabled);

        var threshold = DateTime.UtcNow.AddDays(30);
        var expiring = new List<ExpiringKey>();
        foreach (var client in clients)
        {
            var keys = await Repo.ListKeysAsync(client.ClientId);
            expiring.AddRange(keys
                .Where(k => k.IsEnabled && k.ExpiresAt is { } exp && exp <= threshold)
                .Select(k => new ExpiringKey(client.ClientId, k.KeyName, k.ExpiresAt!.Value)));
        }
        ExpiringKeys = expiring.OrderBy(k => k.ExpiresAt).ToList();
        RecentAudit = await Repo.ListAuditAsync(10);
    }
}
