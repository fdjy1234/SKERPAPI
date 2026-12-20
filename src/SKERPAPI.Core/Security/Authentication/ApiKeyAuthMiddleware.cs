using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Owin;
using Serilog;
using SKERPAPI.Core.Interfaces;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// API Key 認證 OWIN 中介層。
    /// 從 HTTP Header "X-Api-Key" 讀取金鑰，向 IApiKeyStore 查詢所屬用戶端，
    /// 認證成功後設定 ClaimsPrincipal。
    /// </summary>
    public class ApiKeyAuthMiddleware : OwinMiddleware
    {
        private readonly IApiKeyStore _keyStore;

        public ApiKeyAuthMiddleware(OwinMiddleware next, IApiKeyStore keyStore) : base(next)
        {
            _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
        }

        public override async Task Invoke(IOwinContext context)
        {
            // 如果已經有認證身份（例如 Bearer Token 已通過），直接 pass
            if (context.Authentication?.User?.Identity?.IsAuthenticated == true)
            {
                await Next.Invoke(context);
                return;
            }

            var apiKey = context.Request.Headers.Get(SecurityConstants.ApiKeyHeaderName);

            if (!string.IsNullOrEmpty(apiKey))
            {
                var clientId = await _keyStore.FindClientIdAsync(apiKey, context.Request.CallCancelled);

                if (clientId != null)
                {
                    var claims = new List<Claim>
                    {
                        new Claim(ClaimTypes.Name, clientId),
                        new Claim(SecurityConstants.ClientIdClaimType, clientId),
                        new Claim(ClaimTypes.AuthenticationMethod, SecurityConstants.ApiKeyScheme)
                    };

                    var identity = new ClaimsIdentity(claims, SecurityConstants.ApiKeyAuthenticationType);
                    context.Authentication.User = new ClaimsPrincipal(identity);

                    Log.Debug("ApiKeyAuth: Client {ClientId} authenticated via API Key", clientId);
                }
            }

            // Passive mode：未攜帶或驗證失敗不立即拒絕，交給後續認證閘門決定
            await Next.Invoke(context);
        }
    }
}
