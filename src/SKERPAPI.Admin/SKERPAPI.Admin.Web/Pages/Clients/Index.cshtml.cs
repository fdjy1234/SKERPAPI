using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages.Clients;

public sealed class IndexModel : AdminPageModel
{
    public IndexModel(AdminRepository repo) : base(repo) { }

    [BindProperty(SupportsGet = true)]
    public string? ClientId { get; set; }

    public IReadOnlyList<ClientRow> Clients { get; private set; } = Array.Empty<ClientRow>();
    public IReadOnlyList<KeyRow> Keys { get; private set; } = Array.Empty<KeyRow>();
    public IReadOnlyList<RoleRow> AllRoles { get; private set; } = Array.Empty<RoleRow>();

    /// <summary>金鑰明文只在發金鑰後的一次 GET 顯示；讀取後即從 TempData 移除。</summary>
    public string? IssuedKey { get; private set; }

    public async Task OnGetAsync()
    {
        IssuedKey = TempData["IssuedKey"] as string;
        Clients = await Repo.ListClientsAsync();
        AllRoles = await Repo.ListRolesAsync();
        if (!string.IsNullOrEmpty(ClientId))
            Keys = await Repo.ListKeysAsync(ClientId);
    }

    public async Task<IActionResult> OnPostCreateAsync(string newClientId, string newClientName)
    {
        await TryWriteAsync(() => Repo.CreateClientAsync(Actor, newClientId, newClientName), "已新增用戶端");
        return RedirectToPage(new { clientId = newClientId });
    }

    public async Task<IActionResult> OnPostSetEnabledAsync(string clientId, bool enabled)
    {
        await TryWriteAsync(() => Repo.SetClientEnabledAsync(Actor, clientId, enabled),
            enabled ? "已啟用用戶端" : "已停用用戶端");
        return RedirectToPage(new { clientId });
    }

    public async Task<IActionResult> OnPostIssueKeyAsync(string clientId, string keyName, int? expiryDays)
    {
        try
        {
            var plainKey = await Repo.IssueKeyAsync(Actor, clientId, keyName, expiryDays);
            TempData["IssuedKey"] = plainKey;
            TempData["Message"] = "已發出金鑰。請立即複製，離開此頁後將無法再次看到。";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToPage(new { clientId });
    }

    public async Task<IActionResult> OnPostRevokeKeyAsync(string clientId, int keyId)
    {
        await TryWriteAsync(() => Repo.RevokeKeyAsync(Actor, keyId), "已停用金鑰");
        return RedirectToPage(new { clientId });
    }

    public async Task<IActionResult> OnPostAssignRoleAsync(string clientId, string roleId)
    {
        await TryWriteAsync(() => Repo.AssignRoleAsync(Actor, clientId, roleId), "已指派角色");
        return RedirectToPage(new { clientId });
    }

    public async Task<IActionResult> OnPostRemoveRoleAsync(string clientId, string roleId)
    {
        await TryWriteAsync(() => Repo.RemoveRoleAsync(Actor, clientId, roleId), "已移除角色");
        return RedirectToPage(new { clientId });
    }
}
