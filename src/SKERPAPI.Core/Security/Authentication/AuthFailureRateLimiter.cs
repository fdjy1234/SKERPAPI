using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Configuration;
using System.Threading;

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

        private readonly ConcurrentDictionary<string, FailureEntry> _failures
            = new ConcurrentDictionary<string, FailureEntry>(StringComparer.OrdinalIgnoreCase);

        private long _nextSweepUtcTicks;

        private readonly Func<DateTimeOffset> _utcNow;

        public int MaxFailures { get; }
        public TimeSpan Window { get; }

        /// <summary>目前追蹤中的來源鍵數量（供監控與測試）。</summary>
        public int TrackedKeyCount => _failures.Count;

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

            if (!_failures.TryGetValue(key, out var entry))
            {
                retryAfterSeconds = 0;
                return false;
            }

            var now = _utcNow();
            lock (entry)
            {
                var timestamps = entry.Timestamps;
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
            SweepIfDue(now);

            while (true)
            {
                var entry = _failures.GetOrAdd(key, _ => new FailureEntry());
                lock (entry)
                {
                    // 取得後若已被清理或 Reset 移出字典，重新取得新的項目，避免失敗次數寫入孤兒清單
                    if (entry.Evicted)
                        continue;

                    PruneExpired(entry.Timestamps, now);
                    entry.Timestamps.Add(now);
                    return entry.Timestamps.Count;
                }
            }
        }

        /// <summary>
        /// 手動解除該來源的封鎖並清除失敗計數。
        /// 請勿在認證成功時呼叫，否則持有有效憑證者可藉此無限次猜測其他憑證。
        /// </summary>
        public void Reset(string key)
        {
            if (!string.IsNullOrEmpty(key) && _failures.TryRemove(key, out var entry))
            {
                lock (entry)
                {
                    entry.Evicted = true;
                }
            }
        }

        /// <summary>
        /// 每經過一個視窗長度，清除所有已無有效失敗紀錄的鍵，
        /// 避免只失敗、從未成功的來源 IP 永久佔用記憶體。
        /// </summary>
        private void SweepIfDue(DateTimeOffset now)
        {
            var due = Interlocked.Read(ref _nextSweepUtcTicks);
            if (now.UtcTicks < due)
                return;

            // 僅允許一個執行緒執行本輪清理
            if (Interlocked.CompareExchange(ref _nextSweepUtcTicks, (now + Window).UtcTicks, due) != due)
                return;

            foreach (var pair in _failures)
            {
                var entry = pair.Value;
                lock (entry)
                {
                    PruneExpired(entry.Timestamps, now);
                    if (entry.Timestamps.Count == 0
                        && ((ICollection<KeyValuePair<string, FailureEntry>>)_failures).Remove(pair))
                    {
                        entry.Evicted = true;
                    }
                }
            }
        }

        private sealed class FailureEntry
        {
            public readonly List<DateTimeOffset> Timestamps = new List<DateTimeOffset>();
            public bool Evicted;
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
