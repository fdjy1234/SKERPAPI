using System;
using System.Configuration;
using Microsoft.Owin;
using Owin;
using System.Web.Http;
using Serilog;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Security;
using SKERPAPI.Core.Security.Authentication;
using SKERPAPI.Core.Security.Cors;
using SKERPAPI.Core.Services;

[assembly: OwinStartup(typeof(SKERPAPI.Host.Startup))]

namespace SKERPAPI.Host
{
    /// <summary>
    /// OWIN 啟動配置。
    /// 定義完整的中介層管線：CORS → mTLS → OAuth → API Key → Auth Required → Web API。
    /// </summary>
    /// <remarks>
    /// 管線執行順序（由外到內）：
    ///   1. CORS Middleware (處理 preflight OPTIONS)
    ///   2. ClientCertificate Middleware (mTLS，被動式)
    ///   3. OAuth2 Authorization Server (自建 Token 端點 /api/token，前置失敗次數限制)
    ///   4. OAuth Bearer Token Validation (驗證 Bearer Token)
    ///   5. API Key Middleware (被動式)
    ///   6. Authentication Required Middleware (閘門：至少一種認證必須通過)
    ///   7. Web API Pipeline (Routing, Filters, Controllers)
    /// </remarks>
    public class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            // 0. 配置 Serilog（必須最先）
            SerilogConfig.Configure();

            Log.Information("SKERPAPI OWIN Startup initializing...");

            // 1-5. CORS 與認證管線
            var rbacStore = CreateRbacStore();
            ConfigureAuth(app, rbacStore);

            // 6. Web API Pipeline
            var config = new HttpConfiguration();
            WebApiConfig.Register(config, new CachingRbacService(rbacStore, GetRbacCacheTtl()));
            app.UseWebApi(config);

            Log.Information("SKERPAPI OWIN Startup completed. Pipeline: CORS → mTLS → OAuth → ApiKey → AuthRequired → WebAPI");
        }

        /// <summary>
        /// 註冊 CORS 與所有認證中介層（Web API 之前的管線）。
        /// </summary>
        public static void ConfigureAuth(IAppBuilder app, IApiKeyStore keyStore)
        {
            // 1. CORS Middleware (Layer 1 - OWIN 全域 preflight)
            CorsConfig.ConfigureOwinCors(app);

            // 認證期間資料庫無法使用時回應 503
            app.Use<RbacStoreUnavailableMiddleware>();

            // 2. mTLS Client Certificate Authentication (被動式)
            app.Use<ClientCertificateAuthMiddleware>();

            // 3. OAuth2 Authorization Server (自建 Token 端點)
            //    失敗次數限制必須在 OAuth Server 之前，並與認證閘門共用計數
            var rateLimiter = AuthFailureRateLimiter.FromAppSettings();
            app.Use<TokenEndpointRateLimitMiddleware>(rateLimiter);
            OAuthServerConfig.ConfigureOAuthServer(app, keyStore);

            // 4. API Key Authentication (被動式)
            app.Use<ApiKeyAuthMiddleware>(keyStore);

            // 5. Authentication Required (閘門)
            app.Use<AuthenticationRequiredMiddleware>(rateLimiter);
        }

        private static SqlRbacStore CreateRbacStore()
        {
            var connectionString = ConfigurationManager
                .ConnectionStrings[SecurityConstants.RbacConnectionStringName]?.ConnectionString;
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ConfigurationErrorsException(
                    $"Connection string '{SecurityConstants.RbacConnectionStringName}' is required.");
            }
            return new SqlRbacStore(connectionString);
        }

        private static TimeSpan GetRbacCacheTtl()
        {
            var value = ConfigurationManager.AppSettings[SecurityConstants.AppSettingsRbacCacheTtlSecondsKey];
            return TimeSpan.FromSeconds(int.TryParse(value, out var seconds) && seconds >= 0 ? seconds : 60);
        }
    }
}
