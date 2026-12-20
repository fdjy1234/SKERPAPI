using System.Threading.Tasks;
using Microsoft.Owin;
using Serilog;
using SKERPAPI.Core.Interfaces;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// 認證期間無法讀取 RBAC 資料庫時回應 503。
    /// 置於認證中介層之前，使資料庫故障不會被當成認證失敗計數。
    /// </summary>
    public class RbacStoreUnavailableMiddleware : OwinMiddleware
    {
        public RbacStoreUnavailableMiddleware(OwinMiddleware next) : base(next) { }

        public override async Task Invoke(IOwinContext context)
        {
            try
            {
                await Next.Invoke(context);
            }
            catch (RbacStoreUnavailableException ex)
            {
                Log.Error(ex, "RBAC database is unavailable during authentication.");
                context.Response.StatusCode = 503;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(
                    "{\"success\":false,\"errorMessage\":\"Authentication service unavailable.\"}");
            }
        }
    }
}
