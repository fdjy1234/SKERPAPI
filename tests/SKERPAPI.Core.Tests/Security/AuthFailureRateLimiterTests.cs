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
    }
}
