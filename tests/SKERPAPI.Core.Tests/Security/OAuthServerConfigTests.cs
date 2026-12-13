using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Tests.Security
{
    /// <summary>
    /// SkerpApiOAuthProvider 單元測試（Fix-3 / Gap O-1、O-6）。
    /// </summary>
    [TestClass]
    public class OAuthServerConfigTests
    {
        private const string MultiKeys = "client-aoi:key123,client-car:key456";

        private static ApiKeyValidationResult Validate(string secret)
            => ApiKeyAuthMiddleware.ValidateApiKey(secret, MultiKeys, null, false);

        [TestMethod]
        public void IsValidClient_MatchingIdAndSecret_ReturnsTrue()
        {
            Assert.IsTrue(SkerpApiOAuthProvider.IsValidClient("client-aoi", "key123", Validate));
        }

        [TestMethod]
        public void IsValidClient_SecretOfAnotherClient_ReturnsFalse()
        {
            // 不可用 client-car 的金鑰冒充 client-aoi
            Assert.IsFalse(SkerpApiOAuthProvider.IsValidClient("client-aoi", "key456", Validate));
        }

        [TestMethod]
        public void IsValidClient_WrongSecret_ReturnsFalse()
        {
            Assert.IsFalse(SkerpApiOAuthProvider.IsValidClient("client-aoi", "nope", Validate));
        }

        [TestMethod]
        [DataRow(null, "key123")]
        [DataRow("", "key123")]
        [DataRow("client-aoi", null)]
        [DataRow("client-aoi", "")]
        public void IsValidClient_MissingCredentials_ReturnsFalse(string clientId, string secret)
        {
            // Gap O-6：匿名用戶端不可通過
            Assert.IsFalse(SkerpApiOAuthProvider.IsValidClient(clientId, secret, Validate));
        }

        [TestMethod]
        public void IsPasswordGrantEnabled_DefaultsToFalse()
        {
            // Gap O-1：未設定 Security:OAuthPasswordGrantEnabled 時預設停用
            Assert.IsFalse(SkerpApiOAuthProvider.IsPasswordGrantEnabled());
        }
    }
}
