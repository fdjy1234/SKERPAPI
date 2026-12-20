using System.Threading;
using System.Threading.Tasks;
using Microsoft.Owin;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Security;
using SKERPAPI.Core.Security.Authentication;

namespace SKERPAPI.Core.Tests.Security
{
    [TestClass]
    public class ApiKeyAuthMiddlewareTests
    {
        private sealed class NextMiddleware : OwinMiddleware
        {
            public bool Called { get; private set; }
            public NextMiddleware() : base(null) { }
            public override Task Invoke(IOwinContext context)
            {
                Called = true;
                return Task.CompletedTask;
            }
        }

        private static async Task<(IOwinContext Context, bool NextCalled)> Invoke(string apiKey, Mock<IApiKeyStore> store)
        {
            var next = new NextMiddleware();
            var context = new OwinContext();
            if (apiKey != null)
                context.Request.Headers.Set("X-Api-Key", apiKey);
            await new ApiKeyAuthMiddleware(next, store.Object).Invoke(context);
            return (context, next.Called);
        }

        [TestMethod]
        public async Task ValidKey_SetsPrincipalWithClientId()
        {
            var store = new Mock<IApiKeyStore>();
            store.Setup(s => s.FindClientIdAsync("good", It.IsAny<CancellationToken>())).ReturnsAsync("client-aoi");

            var (context, nextCalled) = await Invoke("good", store);

            Assert.IsTrue(nextCalled);
            Assert.AreEqual("client-aoi",
                context.Authentication.User.FindFirst(SecurityConstants.ClientIdClaimType).Value);
        }

        [TestMethod]
        public async Task InvalidKey_PassesThroughUnauthenticated()
        {
            var (context, nextCalled) = await Invoke("bad", new Mock<IApiKeyStore>());

            Assert.IsTrue(nextCalled);
            Assert.AreNotEqual(true, context.Authentication.User?.Identity?.IsAuthenticated);
        }

        [TestMethod]
        public async Task MissingKey_DoesNotQueryStore()
        {
            var store = new Mock<IApiKeyStore>();

            await Invoke(null, store);

            store.Verify(s => s.FindClientIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
