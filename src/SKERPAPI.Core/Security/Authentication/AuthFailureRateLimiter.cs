using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Configuration;

namespace SKERPAPI.Core.Security.Authentication
{
    /// <summary>
    /// 認證失敗滑動視窗速率限制器（Gap A-4 / Fix-6）。
    /// 以來源 IP 為鍵追蹤近期認證失敗次數，防止暴力猜測 API Key 或憑證。
    /// </summary>
    public class AuthFailureRateLimiter
    {
        public const int DefaultMaxFailures = 20;
        public const int DefaultWindowSeconds = 60;

        private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _failures
            = new ConcurrentDictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);

        private readonly Func<DateTimeOffset> _utcNow;

        public int MaxFailures { get; }
        public TimeSpan Window { get; }

        public AuthFailureRateLimiter(int maxFailures, TimeSpan window, Func<DateTimeOffset> utcNow = null)
        {
            MaxFailures = maxFailures;
            Window = window > TimeSpan.Zero ? window : TimeSpan.FromSeconds(DefaultWindowSeconds);
            _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        }

        /// <summary>
        /// 檢查指定鍵目前是否已被封鎖；若被封鎖，回傳建議的 Retry-After 秒數。
        /// </summary>
        public bool IsBlocked(string key, out int retryAfterSeconds)
        {
            if (MaxFailures <= 0 || string.IsNullOrEmpty(key))
            {
                retryAfterSeconds = 0;
                return false;
            }

            if (!_failures.TryGetValue(key, out var timestamps))
            {
                retryAfterSeconds = 0;
                return false;
            }

            var now = _utcNow();
            lock (timestamps)
            {
                PruneExpired(timestamps, now);
                if (timestamps.Count >= MaxFailures)
                {
                    var oldestInWindow = timestamps[0];
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((oldestInWindow + Window - now).TotalSeconds));
                    return true;
                }
            }

            retryAfterSeconds = 0;
            return false;
        }

        /// <summary>
        /// 記錄一次認證失敗，回傳目前視窗內的累積失敗次數。
        /// </summary>
        public int RecordFailure(string key)
        {
            if (MaxFailures <= 0 || string.IsNullOrEmpty(key))
                return 0;

            var now = _utcNow();
            var timestamps = _failures.GetOrAdd(key, _ => new List<DateTimeOffset>());
            lock (timestamps)
            {
                PruneExpired(timestamps, now);
                timestamps.Add(now);
                return timestamps.Count;
            }
        }

        /// <summary>
        /// 認證成功後清除該來源的失敗計數。
        /// </summary>
        public void Reset(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                _failures.TryRemove(key, out _);
            }
        }

        /// <summary>
        /// 從 Web.config appSettings 建立實例。
        /// </summary>
        public static AuthFailureRateLimiter FromAppSettings()
        {
            var maxFailures = DefaultMaxFailures;
            var maxStr = ConfigurationManager.AppSettings[SecurityConstants.AppSettingsAuthRateLimitMaxFailuresKey];
            if (int.TryParse(maxStr, out var parsedMax) && parsedMax >= 0)
            {
                maxFailures = parsedMax;
            }

            var windowSeconds = DefaultWindowSeconds;
            var windowStr = ConfigurationManager.AppSettings[SecurityConstants.AppSettingsAuthRateLimitWindowSecondsKey];
            if (int.TryParse(windowStr, out var parsedWindow) && parsedWindow > 0)
            {
                windowSeconds = parsedWindow;
            }

            return new AuthFailureRateLimiter(maxFailures, TimeSpan.FromSeconds(windowSeconds));
        }

        private void PruneExpired(List<DateTimeOffset> timestamps, DateTimeOffset now)
        {
            var cutoff = now - Window;
            timestamps.RemoveAll(t => t <= cutoff);
        }
    }
}
