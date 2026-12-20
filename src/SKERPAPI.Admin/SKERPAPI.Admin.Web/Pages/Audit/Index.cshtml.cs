using Microsoft.AspNetCore.Mvc.RazorPages;
using SKERPAPI.Admin.Core.Data;

namespace SKERPAPI.Admin.Web.Pages.Audit;

public sealed class IndexModel : AdminPageModel
{
    public IndexModel(AdminRepository repo) : base(repo) { }

    public IReadOnlyList<AuditRow> Rows { get; private set; } = Array.Empty<AuditRow>();

    public async Task OnGetAsync()
    {
        Rows = await Repo.ListAuditAsync(200);
    }
}
