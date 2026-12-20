using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages.Permissions;

public sealed class IndexModel : AdminPageModel
{
    public IndexModel(AdminRepository repo) : base(repo) { }

    public IReadOnlyList<PermissionRow> Permissions { get; private set; } = Array.Empty<PermissionRow>();

    public async Task OnGetAsync()
    {
        Permissions = await Repo.ListPermissionsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync(string newPermissionCode, string? newDescription)
    {
        await TryWriteAsync(() => Repo.CreatePermissionAsync(Actor, newPermissionCode, newDescription), "已新增權限");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(string permissionCode, string? description)
    {
        await TryWriteAsync(() => Repo.UpdatePermissionAsync(Actor, permissionCode, description), "已更新權限說明");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string permissionCode)
    {
        await TryWriteAsync(() => Repo.DeletePermissionAsync(Actor, permissionCode), "已刪除權限");
        return RedirectToPage();
    }
}
