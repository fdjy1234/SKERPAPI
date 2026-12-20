using System;
using System.Collections.Generic;
using System.Configuration;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using SKERPAPI.Core.Interfaces;
using Microsoft.Owin;
using Microsoft.Owin.Security;
using Microsoft.Owin.Security.OAuth;
using Owin;
using Serilog;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// OAuth2 本地 Token 發行伺服器配置。
    /// 在 SKERPAPI 內建簡易的 OAuth2 Token 端點 (/api/token)，
    /// 支援 client_credentials grant type（password grant 預設停用）。
    /// </summary>
    /// <remarks>
    /// 此為過渡階段方案。未來可切換至外部 IdP (Azure AD, Keycloak, etc.)。
    /// 切換時僅需：
    ///   1. 移除此 OAuthAuthorizationServer 配置
    ///   2. 保留 JwtBearerAuth Middleware (驗證外部 IdP 發行的 Token)
    ///   3. 更新 Web.config 的 Jwt:Issuer / Jwt:Audience
    /// </remarks>
    public static class OAuthServerConfig
    {
        /// <summary>
        /// 預設 Token 端點路徑
        /// </summary>
        public const string TokenEndpointPath = "/api/token";

        /// <summary>
        /// 配置並啟用 OAuth2 Authorization Server (自建 Token 端點)
        /// </summary>
        public static void ConfigureOAuthServer(IAppBuilder app, IApiKeyStore keyStore)
        {
            var expiryMinutesStr = ConfigurationManager.AppSettings[SecurityConstants.AppSettingsJwtExpiryMinutesKey];
            var expiryMinutes = 60; // 預設 60 分鐘
            if (!string.IsNullOrEmpty(expiryMinutesStr) && int.TryParse(expiryMinutesStr, out int parsed))
                expiryMinutes = parsed;

            var allowInsecureHttp = false;
#if DEBUG
            allowInsecureHttp = true;
#endif

            var oAuthServerOptions = new OAuthAuthorizationServerOptions
            {
                AllowInsecureHttp = allowInsecureHttp,
                TokenEndpointPath = new PathString(TokenEndpointPath),
                AccessTokenExpireTimeSpan = TimeSpan.FromMinutes(expiryMinutes),
                Provider = new SkerpApiOAuthProvider(keyStore),
                // 使用預設的 Machine Key 保護 format
                AccessTokenFormat = null
            };

            app.UseOAuthAuthorizationServer(oAuthServerOptions);

            // 同時啟用 Bearer Token 驗證 (讓此端點發行的 Token 也能被驗證)
            app.UseOAuthBearerAuthentication(new OAuthBearerAuthenticationOptions());

            Log.Information("OAuth2 Authorization Server configured. TokenEndpoint={Path}, ExpiryMinutes={Expiry}",
                TokenEndpointPath, expiryMinutes);
        }
    }

    /// <summary>
    /// OAuth2 Provider 實作。
    /// 處理 client_credentials 與 password grant type 的驗證邏輯。
    /// </summary>
    /// <remarks>
    /// 以 IApiKeyStore 中的 API 金鑰作為 client_secret 驗證來源。
    /// </remarks>
    public class SkerpApiOAuthProvider : OAuthAuthorizationServerProvider
    {
        private readonly IApiKeyStore _keyStore;

        public SkerpApiOAuthProvider(IApiKeyStore keyStore)
        {
            _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
        }

        /// <summary>
        /// 驗證 Client 身份 (client_id / client_secret)
        /// </summary>
        public override async Task ValidateClientAuthentication(OAuthValidateClientAuthenticationContext context)
        {
            string clientId = null;
            string clientSecret = null;

            // 嘗試從 Basic Auth Header 或 Form Body 提取 client credentials
            if (!context.TryGetBasicCredentials(out clientId, out clientSecret))
            {
                context.TryGetFormCredentials(out clientId, out clientSecret);
            }

            if (await IsValidClientAsync(clientId, clientSecret, context.Request.CallCancelled))
            {
                context.Validated(clientId);
                Log.Debug("OAuth: Client {ClientId} validated", clientId);
                return;
            }

            // Gap O-6：不再允許匿名（無 client_id）用戶端取得 Token
            Log.Warning("OAuth: Client validation failed for {ClientId}", clientId ?? "(anonymous)");
            context.SetError("invalid_client", "Client authentication failed.");
            context.Rejected();
        }

        /// <summary>
        /// 驗證 client_id / client_secret 是否有效且相互對應。
        /// client_secret 必須為該 client_id 登記的金鑰，
        /// 不可使用其他用戶端的金鑰冒用身分。
        /// </summary>
        internal async Task<bool> IsValidClientAsync(string clientId, string clientSecret, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
                return false;

            var ownerClientId = await _keyStore.FindClientIdAsync(clientSecret, cancellationToken);
            return string.Equals(ownerClientId, clientId, StringComparison.Ordinal);
        }

        /// <summary>
        /// 處理 client_credentials grant type
        /// </summary>
        public override Task GrantClientCredentials(OAuthGrantClientCredentialsContext context)
        {
            var identity = new ClaimsIdentity(context.Options.AuthenticationType);
            identity.AddClaim(new Claim(ClaimTypes.Name, context.ClientId ?? "system"));
            identity.AddClaim(new Claim(SecurityConstants.ClientIdClaimType, context.ClientId ?? "system"));
            identity.AddClaim(new Claim(ClaimTypes.AuthenticationMethod, "client_credentials"));

            var properties = new AuthenticationProperties(new Dictionary<string, string>
            {
                { "client_id", context.ClientId ?? "system" }
            });

            var ticket = new AuthenticationTicket(identity, properties);
            context.Validated(ticket);

            Log.Information("OAuth: Token issued via client_credentials for {ClientId}", context.ClientId);
            return Task.CompletedTask;
        }

        /// <summary>
        /// 處理 password (Resource Owner Password Credentials) grant type
        /// </summary>
        /// <remarks>
        /// Fix-3 / Gap O-1：尚未對接企業帳號系統（AD / LDAP / DB）前，預設拒絕此 grant type。
        /// 之後若實作 <see cref="ValidateUserCredentials"/> 並設定
        /// Security:OAuthPasswordGrantEnabled=true 才會啟用。
        /// </remarks>
        public override Task GrantResourceOwnerCredentials(OAuthGrantResourceOwnerCredentialsContext context)
        {
            if (!IsPasswordGrantEnabled() || !ValidateUserCredentials(context.UserName, context.Password))
            {
                Log.Warning("OAuth: Password grant rejected for user {UserName}", context.UserName);
                context.SetError("unsupported_grant_type", "Password grant is not enabled.");
                return Task.CompletedTask;
            }

            var identity = new ClaimsIdentity(context.Options.AuthenticationType);
            identity.AddClaim(new Claim(ClaimTypes.Name, context.UserName));
            identity.AddClaim(new Claim(SecurityConstants.ClientIdClaimType, context.ClientId ?? "unknown"));
            identity.AddClaim(new Claim(ClaimTypes.AuthenticationMethod, "password"));

            var ticket = new AuthenticationTicket(identity, new AuthenticationProperties());
            context.Validated(ticket);

            Log.Information("OAuth: Token issued via password grant for user {UserName}", context.UserName);
            return Task.CompletedTask;
        }

        /// <summary>
        /// 是否啟用 password grant（預設 false）
        /// </summary>
        internal static bool IsPasswordGrantEnabled()
        {
            var val = ConfigurationManager.AppSettings[SecurityConstants.AppSettingsOAuthPasswordGrantEnabledKey];
            return bool.TryParse(val, out var enabled) && enabled;
        }

        /// <summary>
        /// 使用者帳密驗證。尚未對接帳號系統，一律回傳 false（fail-closed）。
        /// </summary>
        protected virtual bool ValidateUserCredentials(string userName, string password)
        {
            return false;
        }

        /// <summary>
        /// Token 端點回應時附加額外資訊
        /// </summary>
        public override Task TokenEndpoint(OAuthTokenEndpointContext context)
        {
            foreach (var property in context.Properties.Dictionary)
            {
                context.AdditionalResponseParameters.Add(property.Key, property.Value);
            }
            return Task.CompletedTask;
        }
    }
}
