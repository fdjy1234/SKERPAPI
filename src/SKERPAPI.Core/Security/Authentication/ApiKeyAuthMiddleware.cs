using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Owin;
using Serilog;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// API Key 認證 OWIN 中介層。
    /// 從 HTTP Header "X-Api-Key" 讀取金鑰，對比 Web.config 中的金鑰清單進行認證。
    /// 認證成功後設定 ClaimsPrincipal。
    /// </summary>
    /// <remarks>
    /// Web.config 設定範例（多金鑰以逗號分隔，格式 clientId:key）：
    ///   &lt;add key="Security:ApiKeys" value="client-aoi:key123,client-car:key456" /&gt;
    ///
    /// 相容舊 AppSettings：
    ///   &lt;add key="ApiKey" value="single-key" /&gt;  ← 向後相容
    ///
    /// 開發模式（預設關閉，正式環境禁止開啟）：
    ///   &lt;add key="Security:AllowDevApiKey" value="true" /&gt;
    ///
    /// 此中介層取代舊有的 ApiKeyAttribute (ActionFilter)，
    /// 在 OWIN Pipeline 更早期完成認證。
    /// </remarks>
    public class ApiKeyAuthMiddleware : OwinMiddleware
    {
        public ApiKeyAuthMiddleware(OwinMiddleware next) : base(next) { }

        public override async Task Invoke(IOwinContext context)
        {
            // 如果已經有認證身份（例如 JWT 已通過），直接 pass
            if (context.Authentication?.User?.Identity?.IsAuthenticated == true)
            {
                await Next.Invoke(context);
                return;
            }

            var apiKey = context.Request.Headers.Get(SecurityConstants.ApiKeyHeaderName);

            if (!string.IsNullOrEmpty(apiKey))
            {
                var validationResult = ValidateApiKey(apiKey);
                if (validationResult.IsValid)
                {
                    var claims = new List<Claim>
                    {
                        new Claim(ClaimTypes.Name, validationResult.ClientId),
                        new Claim(SecurityConstants.ClientIdClaimType, validationResult.ClientId),
                        new Claim(ClaimTypes.AuthenticationMethod, SecurityConstants.ApiKeyScheme)
                    };

                    var identity = new ClaimsIdentity(claims, SecurityConstants.ApiKeyAuthenticationType);
                    context.Authentication.User = new ClaimsPrincipal(identity);

                    Log.Debug("ApiKeyAuth: Client {ClientId} authenticated via API Key", validationResult.ClientId);
                }
            }

            // Passive mode：未攜帶或驗證失敗不立即拒絕，交給後續 Authorization 決定
            await Next.Invoke(context);
        }

        /// <summary>
        /// 開發模式用戶端識別碼（僅在 Security:AllowDevApiKey=true 且未設定任何金鑰時使用）
        /// </summary>
        public const string DevClientId = "dev-client";

        /// <summary>
        /// 單一金鑰模式用戶端識別碼
        /// </summary>
        public const string DefaultClientId = "default-client";

        /// <summary>
        /// 驗證 API Key（從 Web.config 讀取設定）。支援多金鑰模式與向後相容單一金鑰模式。
        /// </summary>
        internal static ApiKeyValidationResult ValidateApiKey(string apiKey)
        {
            var settings = ConfigurationManager.AppSettings;
            return ValidateApiKey(
                apiKey,
                settings[SecurityConstants.AppSettingsApiKeysKey],
                settings[SecurityConstants.AppSettingsLegacyApiKeyKey],
                IsTrue(settings[SecurityConstants.AppSettingsAllowDevApiKeyKey]));
        }

        /// <summary>
        /// 驗證 API Key（純函式，便於單元測試）。
        /// </summary>
        /// <param name="apiKey">用戶端提供的金鑰</param>
        /// <param name="multiKeys">多金鑰設定，格式 "clientId:key,clientId:key"</param>
        /// <param name="singleKey">舊版單一金鑰設定</param>
        /// <param name="allowDevMode">
        /// 是否允許開發模式。僅在「未設定任何金鑰」且此值為 true 時，
        /// 才會將任意非空金鑰視為 dev-client。預設 false（Fix-1 / Gap A-1）。
        /// </param>
        internal static ApiKeyValidationResult ValidateApiKey(string apiKey, string multiKeys, string singleKey, bool allowDevMode)
        {
            if (string.IsNullOrEmpty(apiKey))
                return ApiKeyValidationResult.Invalid;

            // 模式 1：多金鑰 (格式 "clientId:key,clientId:key")
            if (!string.IsNullOrWhiteSpace(multiKeys))
            {
                var pairs = multiKeys.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var pair in pairs)
                {
                    var parts = pair.Split(new[] { ':' }, 2);
                    if (parts.Length == 2 && FixedTimeEquals(parts[1].Trim(), apiKey))
                    {
                        return new ApiKeyValidationResult { IsValid = true, ClientId = parts[0].Trim() };
                    }
                }
                return ApiKeyValidationResult.Invalid;
            }

            // 模式 2：向後相容單一金鑰
            if (!string.IsNullOrWhiteSpace(singleKey))
            {
                return FixedTimeEquals(singleKey.Trim(), apiKey)
                    ? new ApiKeyValidationResult { IsValid = true, ClientId = DefaultClientId }
                    : ApiKeyValidationResult.Invalid;
            }

            // 模式 3：未設定任何金鑰 — 預設拒絕；僅在明確啟用開發模式時放行
            if (allowDevMode)
            {
                Log.Warning("ApiKeyAuth: Dev mode is enabled (Security:AllowDevApiKey=true). " +
                            "Any API key is accepted as '{ClientId}'. NEVER enable this in production.", DevClientId);
                return new ApiKeyValidationResult { IsValid = true, ClientId = DevClientId };
            }

            return ApiKeyValidationResult.Invalid;
        }

        /// <summary>
        /// 常數時間字串比較，避免 Timing Attack（Gap A-5）。
        /// </summary>
        internal static bool FixedTimeEquals(string expected, string actual)
        {
            if (expected == null || actual == null)
                return false;

            var a = Encoding.UTF8.GetBytes(expected);
            var b = Encoding.UTF8.GetBytes(actual);

            var diff = a.Length ^ b.Length;
            var length = Math.Max(a.Length, b.Length);
            for (int i = 0; i < length; i++)
            {
                var x = i < a.Length ? a[i] : (byte)0;
                var y = i < b.Length ? b[i] : (byte)0;
                diff |= x ^ y;
            }
            return diff == 0;
        }

        private static bool IsTrue(string value)
        {
            return bool.TryParse(value, out var result) && result;
        }
    }

    /// <summary>
    /// API Key 驗證結果
    /// </summary>
    public class ApiKeyValidationResult
    {
        internal static ApiKeyValidationResult Invalid => new ApiKeyValidationResult { IsValid = false };

        public bool IsValid { get; set; }
        public string ClientId { get; set; }
    }
}
