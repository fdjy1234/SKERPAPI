using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Caching;
using System.Security.Claims;
using System.Threading;
using System.Web.Http.Controllers;
using System.Web.Http.Filters;
using SKERPAPI.Core.Security;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Filters
{
    /// <summary>
    /// API 限速過濾器，以 MemoryCache 計數，每個時間窗固定為一分鐘。
    /// </summary>
    /// <remarks>
    /// 使用方式：
    ///   [RateLimit(MaxRequestsPerMinute = 100)]
    ///   public class MyController
    ///
    /// 限速依據：client_id（未認證時為來源 IP）+ Controller 類別。
    /// 時間窗由第一個請求開始計算，後續請求不會延長。計數存在單一程序的記憶體中，多台主機各自計數。
    /// </remarks>
    public class RateLimitAttribute : ActionFilterAttribute
    {
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

        public int MaxRequestsPerMinute { get; set; } = 60;

        public RateLimitAttribute() { }

        public RateLimitAttribute(int maxRequestsPerMinute)
        {
            MaxRequestsPerMinute = maxRequestsPerMinute;
        }

        public override void OnActionExecuting(HttpActionContext actionContext)
        {
            // 使用類別全名：Asp.Versioning 會去除 ControllerName 結尾的數字，AOI01 與 AOI02 會變成同名
            var controller = actionContext.ControllerContext.ControllerDescriptor.ControllerType.FullName;
            var cacheKey = $"RateLimit_{controller}_{GetCaller(actionContext)}";

            var created = new Counter(DateTimeOffset.UtcNow.Add(Window));
            var counter = (Counter)MemoryCache.Default.AddOrGetExisting(cacheKey, created, created.ExpiresAt) ?? created;

            if (Interlocked.Increment(ref counter.Count) > MaxRequestsPerMinute)
            {
                var response = actionContext.Request.CreateResponse((HttpStatusCode)429, new Models.ApiResponse<object>
                {
                    Success = false,
                    ErrorMessage = $"Rate limit exceeded. Max {MaxRequestsPerMinute} requests per minute."
                });
                var retryAfter = Math.Max(1, Math.Ceiling((counter.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds));
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfter));
                actionContext.Response = response;
                return;
            }

            base.OnActionExecuting(actionContext);
        }

        private static string GetCaller(HttpActionContext actionContext)
        {
            var principal = actionContext.RequestContext.Principal as ClaimsPrincipal;
            var clientId = principal?.Identity?.IsAuthenticated == true
                ? principal.FindFirst(SecurityConstants.ClientIdClaimType)?.Value
                : null;

            // 資料庫比對 client_id 時不分大小寫並忽略尾端空白，計數也必須視為同一用戶端
            return string.IsNullOrWhiteSpace(clientId)
                ? "ip:" + AuthRateLimitHelper.GetClientIp(actionContext.Request)
                : "client:" + clientId.TrimEnd().ToUpperInvariant();
        }

        private sealed class Counter
        {
            public Counter(DateTimeOffset expiresAt) => ExpiresAt = expiresAt;

            public readonly DateTimeOffset ExpiresAt;
            public int Count;
        }
    }
}
