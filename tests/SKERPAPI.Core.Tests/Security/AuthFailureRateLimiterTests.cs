using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Tests.Security
{
    /// <summary>
    /// AuthFailureRateLimiter 單元測試（Gap A-4 / Fix-6）。
    /// </summary>
    [TestClass]
    public class AuthFailureRateLimiterTests
    {
        private static readonly DateTimeOffset BaseTime = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);

        [TestMethod]
        public void IsBlocked_BelowMaxFailures_ReturnsFalse()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(3, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            limiter.RecordFailure("10.0.0.1");

            Assert.IsFalse(limiter.IsBlocked("10.0.0.1", out var retryAfter));
            Assert.AreEqual(0, retryAfter);
        }

        [TestMethod]
        public void IsBlocked_ReachingMaxFailures_ReturnsTrueWithPositiveRetryAfter()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(3, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            now = now.AddSeconds(10);
            limiter.RecordFailure("10.0.0.1");
            now = now.AddSeconds(10);
            limiter.RecordFailure("10.0.0.1");

            Assert.IsTrue(limiter.IsBlocked("10.0.0.1", out var retryAfter));
            Assert.IsTrue(retryAfter > 0, $"Expected positive Retry-After, got {retryAfter}");
            Assert.AreEqual(40, retryAfter);
        }

        [TestMethod]
        public void IsBlocked_AfterWindowExpires_UnblocksAutomatically()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(2, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            limiter.RecordFailure("10.0.0.1");
            Assert.IsTrue(limiter.IsBlocked("10.0.0.1", out _));

            // 推進時鐘超過滑動視窗
            now = now.AddSeconds(61);

            Assert.IsFalse(limiter.IsBlocked("10.0.0.1", out var retryAfter));
            Assert.AreEqual(0, retryAfter);
        }

        [TestMethod]
        public void Reset_ClearsBlockImmediately()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(2, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            limiter.RecordFailure("10.0.0.1");
            Assert.IsTrue(limiter.IsBlocked("10.0.0.1", out _));

            limiter.Reset("10.0.0.1");

            Assert.IsFalse(limiter.IsBlocked("10.0.0.1", out var retryAfter));
            Assert.AreEqual(0, retryAfter);
        }

        [TestMethod]
        public void IsBlocked_MaxFailuresZero_NeverBlocks()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(0, TimeSpan.FromSeconds(60), () => now);

            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(0, limiter.RecordFailure("10.0.0.1"));
            }

            Assert.IsFalse(limiter.IsBlocked("10.0.0.1", out var retryAfter));
            Assert.AreEqual(0, retryAfter);
        }

        [TestMethod]
        public void IsBlocked_IsolatedPerClientIp()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(2, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            limiter.RecordFailure("10.0.0.1");

            Assert.IsTrue(limiter.IsBlocked("10.0.0.1", out _));
            Assert.IsFalse(limiter.IsBlocked("10.0.0.2", out _));
        }

        [TestMethod]
        public void RecordFailure_AfterWindowExpires_EvictsStaleKeys()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(5, TimeSpan.FromSeconds(60), () => now);

            // 大量不同來源 IP 各失敗一次且從未成功（模擬分散式掃描）
            for (int i = 0; i < 1000; i++)
            {
                limiter.RecordFailure($"10.0.{i / 256}.{i % 256}");
            }
            Assert.AreEqual(1000, limiter.TrackedKeyCount);

            // 視窗過期後，下一次失敗記錄應順便清除所有已無有效紀錄的鍵
            now = now.AddSeconds(61);
            limiter.RecordFailure("192.168.0.1");

            Assert.AreEqual(1, limiter.TrackedKeyCount);
        }

        [TestMethod]
        public void RecordFailure_KeepsKeysStillWithinWindow()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(2, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");          // 將過期
            now = now.AddSeconds(30);
            limiter.RecordFailure("10.0.0.2");          // 仍在視窗內
            now = now.AddSeconds(31);
            limiter.RecordFailure("10.0.0.2");          // 觸發清理

            Assert.AreEqual(1, limiter.TrackedKeyCount);
            Assert.IsTrue(limiter.IsBlocked("10.0.0.2", out _));
        }

        [TestMethod]
        public void RecordFailure_AfterKeyEvicted_StartsCountingAgain()
        {
            var now = BaseTime;
            var limiter = new AuthFailureRateLimiter(2, TimeSpan.FromSeconds(60), () => now);

            limiter.RecordFailure("10.0.0.1");
            now = now.AddSeconds(61);
            limiter.RecordFailure("10.0.0.9");          // 觸發清理，移除 10.0.0.1

            limiter.RecordFailure("10.0.0.1");
            limiter.RecordFailure("10.0.0.1");

            Assert.IsTrue(limiter.IsBlocked("10.0.0.1", out _));
        }
    }
}
