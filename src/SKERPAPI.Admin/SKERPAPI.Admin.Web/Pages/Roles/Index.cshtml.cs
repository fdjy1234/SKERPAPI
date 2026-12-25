using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages.Roles;

public sealed class IndexModel : AdminPageModel
{
    public IndexModel(AdminRepository repo) : base(repo) { }

    public IReadOnlyList<RoleRow> Roles { get; private set; } = Array.Empty<RoleRow>();
    public IReadOnlyList<PermissionRow> Permissions { get; private set; } = Array.Empty<PermissionRow>();

    public async Task OnGetAsync()
    {
        Roles = await Repo.ListRolesAsync();
        Permissions = await Repo.ListPermissionsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync(string newRoleId, string newRoleName, string? newRoleDescription)
    {
        await TryWriteAsync(() => Repo.CreateRoleAsync(Actor, newRoleId, newRoleName, newRoleDescription), "已新增角色");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(string roleId, string roleName, string? description)
    {
        await TryWriteAsync(() => Repo.UpdateRoleAsync(Actor, roleId, roleName, description), "已更新角色");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string roleId)
    {
        await TryWriteAsync(() => Repo.DeleteRoleAsync(Actor, roleId), "已刪除角色");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSavePermissionsAsync(string roleId, string[]? permissionCodes)
    {
        await TryWriteAsync(() => Repo.SetRolePermissionsAsync(Actor, roleId, permissionCodes ?? Array.Empty<string>()),
            "已更新角色權限（約 60 秒後對所有請求生效）");
        return RedirectToPage();
    }
}
