using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Tests.Security
{
    /// <summary>
    /// SkerpApiOAuthProvider 單元測試（Fix-3 / Gap O-1、O-6）。
    /// </summary>
    [TestClass]
    public class OAuthServerConfigTests
    {
        private static Task<bool> IsValidClient(string clientId, string secret)
        {
            var store = new Mock<IApiKeyStore>();
            store.Setup(s => s.FindClientIdAsync("key123", It.IsAny<CancellationToken>())).ReturnsAsync("client-aoi");
            store.Setup(s => s.FindClientIdAsync("key456", It.IsAny<CancellationToken>())).ReturnsAsync("client-car");
            return new SkerpApiOAuthProvider(store.Object).IsValidClientAsync(clientId, secret);
        }

        [TestMethod]
        public async Task IsValidClient_MatchingIdAndSecret_ReturnsTrue()
        {
            Assert.IsTrue(await IsValidClient("client-aoi", "key123"));
        }

        [TestMethod]
        public async Task IsValidClient_SecretOfAnotherClient_ReturnsFalse()
        {
            // 不可用 client-car 的金鑰冒充 client-aoi
            Assert.IsFalse(await IsValidClient("client-aoi", "key456"));
        }

        [TestMethod]
        public async Task IsValidClient_WrongSecret_ReturnsFalse()
        {
            Assert.IsFalse(await IsValidClient("client-aoi", "nope"));
        }

        [TestMethod]
        [DataRow(null, "key123")]
        [DataRow("", "key123")]
        [DataRow("client-aoi", null)]
        [DataRow("client-aoi", "")]
        public async Task IsValidClient_MissingCredentials_ReturnsFalse(string clientId, string secret)
        {
            // Gap O-6：匿名用戶端不可通過
            Assert.IsFalse(await IsValidClient(clientId, secret));
        }

        [TestMethod]
        public void IsPasswordGrantEnabled_DefaultsToFalse()
        {
            // Gap O-1：未設定 Security:OAuthPasswordGrantEnabled 時預設停用
            Assert.IsFalse(SkerpApiOAuthProvider.IsPasswordGrantEnabled());
        }
    }
}
