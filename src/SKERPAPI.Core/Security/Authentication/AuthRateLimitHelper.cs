using System.Threading.Tasks;
using Microsoft.Owin;
using Serilog;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// 認證失敗速率限制的共用邏輯（來源 IP 解析與 429 回應）。
    /// </summary>
    internal static class AuthRateLimitHelper
    {
        public static string GetClientIp(IOwinContext context)
        {
            return string.IsNullOrWhiteSpace(context.Request.RemoteIpAddress)
                ? "unknown"
                : context.Request.RemoteIpAddress;
        }

        /// <summary>
        /// 來源 IP 已達失敗上限時寫入 429 回應並回傳 true。
        /// </summary>
        public static async Task<bool> TryRejectAsync(IOwinContext context, AuthFailureRateLimiter rateLimiter, string clientIp)
        {
            if (!rateLimiter.IsBlocked(clientIp, out var retryAfter))
                return false;

            Log.Warning("AuthRateLimit: Rate limit exceeded for {Path} from {IP}. RetryAfter={RetryAfter}s",
                context.Request.Path.Value, clientIp, retryAfter);

            context.Response.StatusCode = 429;
            context.Response.ContentType = "application/json";
            context.Response.Headers.Set("Retry-After", retryAfter.ToString());
            await context.Response.WriteAsync(
                "{\"success\":false,\"errorMessage\":\"Too many failed authentication attempts. Please retry later.\"}");
            return true;
        }
    }
}
