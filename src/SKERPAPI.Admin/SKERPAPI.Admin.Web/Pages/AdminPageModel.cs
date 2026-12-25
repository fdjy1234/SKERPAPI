using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages;

/// <summary>所有管理頁共用：操作者取得與錯誤轉成訊息。</summary>
public abstract class AdminPageModel : PageModel
{
    protected AdminPageModel(AdminRepository repo) => Repo = repo;

    protected AdminRepository Repo { get; }

    /// <summary>操作者的 Windows 帳號，寫入稽核紀錄。</summary>
    protected string Actor => User.Identity?.Name
        ?? throw new InvalidOperationException("無法取得目前的操作者帳號。");

    /// <summary>執行寫入；業務錯誤以訊息呈現，不讓例外變成 500。</summary>
    protected async Task<bool> TryWriteAsync(Func<Task> action, string successMessage)
    {
        try
        {
            await action();
            TempData["Message"] = successMessage;
            return true;
        }
        catch (Exception ex) when (ex is DuplicateKeyException or ArgumentException
                                       or InvalidOperationException or KeyNotFoundException)
        {
            TempData["Error"] = ex.Message;
            return false;
        }
    }
}
