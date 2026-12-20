using System;
using System.Threading.Tasks;
using Microsoft.Owin;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// OAuth Token 端點的失敗次數限制。
    /// Token 請求由 OAuth Server 直接回應，不會到達 AuthenticationRequiredMiddleware，
    /// 因此必須置於 OAuth Server 之前。
    /// </summary>
    /// <remarks>
    /// 取得 Token 成功不會清除失敗計數，避免持有一組有效憑證者藉此無限次猜測其他憑證。
    /// </remarks>
    public class TokenEndpointRateLimitMiddleware : OwinMiddleware
    {
        private static readonly PathString _tokenPath = new PathString(OAuthServerConfig.TokenEndpointPath);

        private readonly AuthFailureRateLimiter _rateLimiter;

        public TokenEndpointRateLimitMiddleware(OwinMiddleware next, AuthFailureRateLimiter rateLimiter)
            : base(next)
        {
            _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
        }

        public override async Task Invoke(IOwinContext context)
        {
            if (context.Request.Path != _tokenPath)
            {
                await Next.Invoke(context);
                return;
            }

            var clientIp = AuthRateLimitHelper.GetClientIp(context);
            if (await AuthRateLimitHelper.TryRejectAsync(context, _rateLimiter, clientIp))
                return;

            await Next.Invoke(context);

            // OAuth Server 對憑證錯誤回傳 400 (invalid_client / invalid_grant)
            if (context.Response.StatusCode == 400 || context.Response.StatusCode == 401)
            {
                _rateLimiter.RecordFailure(clientIp);
            }
        }
    }
}
