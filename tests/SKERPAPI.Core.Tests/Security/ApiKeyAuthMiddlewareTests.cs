using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Tests.Security
{
    /// <summary>
    /// ApiKeyAuthMiddleware 單元測試。
    /// 測試 API Key 驗證邏輯（不含 OWIN Pipeline，使用純函式多載注入設定值）。
    /// </summary>
    [TestClass]
    public class ApiKeyAuthMiddlewareTests
    {
        private const string MultiKeys = "client-aoi:key123, client-car:key456";

        // ── Fix-1 / Gap A-1：開發模式預設關閉 ─────────────────────────

        [TestMethod]
        public void ValidateApiKey_NoKeysConfigured_DevModeDisabled_ReturnsInvalid()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("any-key", null, null, allowDevMode: false);

            Assert.IsFalse(result.IsValid, "未配置金鑰且未啟用開發模式時必須拒絕");
            Assert.IsNull(result.ClientId);
        }

        [TestMethod]
        public void ValidateApiKey_FromConfig_NoKeysConfigured_ReturnsInvalid()
        {
            // 測試環境 app.config 未設定任何金鑰或 AllowDevApiKey → 預設拒絕
            var result = ApiKeyAuthMiddleware.ValidateApiKey("any-key");

            Assert.IsFalse(result.IsValid);
        }

        [TestMethod]
        public void ValidateApiKey_NoKeysConfigured_DevModeEnabled_ReturnsDevClient()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("any-key", "", "", allowDevMode: true);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(ApiKeyAuthMiddleware.DevClientId, result.ClientId);
        }

        [TestMethod]
        public void ValidateApiKey_DevModeEnabled_ButKeysConfigured_DoesNotBypass()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("wrong-key", MultiKeys, null, allowDevMode: true);

            Assert.IsFalse(result.IsValid, "已設定金鑰時，開發模式不得繞過驗證");
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void ValidateApiKey_NullOrEmptyKey_ReturnsInvalid_EvenInDevMode(string apiKey)
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey(apiKey, null, null, allowDevMode: true);

            Assert.IsFalse(result.IsValid);
        }

        // ── 多金鑰模式 ─────────────────────────────────────────────

        [TestMethod]
        public void ValidateApiKey_MultiKeys_ValidKey_ReturnsMatchingClientId()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("key456", MultiKeys, null, false);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual("client-car", result.ClientId);
        }

        [TestMethod]
        public void ValidateApiKey_MultiKeys_InvalidKey_ReturnsInvalid()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("key999", MultiKeys, null, false);

            Assert.IsFalse(result.IsValid);
        }

        [TestMethod]
        public void ValidateApiKey_MultiKeys_TakesPrecedenceOverSingleKey()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("single", MultiKeys, "single", false);

            Assert.IsFalse(result.IsValid, "設定多金鑰時，舊版單一金鑰不應生效");
        }

        // ── 單一金鑰模式（向後相容）──────────────────────────────────

        [TestMethod]
        public void ValidateApiKey_SingleKey_Valid_ReturnsDefaultClient()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("single", null, "single", false);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(ApiKeyAuthMiddleware.DefaultClientId, result.ClientId);
        }

        [TestMethod]
        public void ValidateApiKey_SingleKey_Invalid_ReturnsInvalid()
        {
            var result = ApiKeyAuthMiddleware.ValidateApiKey("other", null, "single", false);

            Assert.IsFalse(result.IsValid);
        }

        // ── Gap A-5：常數時間比較 ───────────────────────────────────

        [TestMethod]
        [DataRow("abc", "abc", true)]
        [DataRow("abc", "abd", false)]
        [DataRow("abc", "abcd", false)]
        [DataRow("abcd", "abc", false)]
        [DataRow("", "", true)]
        [DataRow(null, "abc", false)]
        [DataRow("abc", null, false)]
        public void FixedTimeEquals_ComparesCorrectly(string expected, string actual, bool equal)
        {
            Assert.AreEqual(equal, ApiKeyAuthMiddleware.FixedTimeEquals(expected, actual));
        }

        // ── DTO ──────────────────────────────────────────────────

        [TestMethod]
        public void ApiKeyValidationResult_DefaultValues_AreCorrect()
        {
            var result = new ApiKeyValidationResult();

            Assert.IsFalse(result.IsValid);
            Assert.IsNull(result.ClientId);
        }
    }
}
