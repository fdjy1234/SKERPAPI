using System;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using System.Web.Http.Controllers;
using System.Web.Http.Routing;
using Microsoft.Owin;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SKERPAPI.Core.Filters;
using SKERPAPI.Core.Security;

namespace SKERPAPI.Core.Tests.Filters
{
    [TestClass]
    public class RateLimitAttributeTests
    {
        private class First01Controller : ApiController { }
        private class First02Controller : ApiController { }

        // 每個測試使用不同名稱，避免共用快取互相影響
        private readonly string _id = Guid.NewGuid().ToString("N");

        [TestMethod]
        public void OneClientOverLimit_DoesNotBlockAnotherClient()
        {
            Assert.IsNull(Call("a" + _id));
            Assert.IsNull(Call("a" + _id));
            Assert.AreEqual(429, Call("a" + _id));

            Assert.IsNull(Call("b" + _id));
        }

        [TestMethod]
        public void SameClientFromAnotherAddress_SharesLimit()
        {
            Assert.IsNull(Call("a" + _id, ip: "10.0.0.1"));
            Assert.IsNull(Call("a" + _id, ip: "10.0.0.2"));
            Assert.AreEqual(429, Call("a" + _id, ip: "10.0.0.3"));
        }

        [TestMethod]
        public void ClientIdCasing_DoesNotGiveExtraRequests()
        {
            Assert.IsNull(Call("client-a" + _id));
            Assert.IsNull(Call("CLIENT-A" + _id));
            Assert.AreEqual(429, Call("Client-A" + _id + " "));
        }

        [TestMethod]
        public void ConcurrentRequests_AreAllCounted()
        {
            var allowed = 0;
            Parallel.For(0, 200, _ =>
            {
                if (Call("a" + _id, limit: 50) == null)
                    Interlocked.Increment(ref allowed);
            });

            Assert.AreEqual(50, allowed);
        }

        [TestMethod]
        public void Controllers_AreCountedSeparately()
        {
            // Asp.Versioning 會去除名稱結尾的數字，兩者的 ControllerName 都是 "First"
            Assert.IsNull(Call("a" + _id));
            Assert.IsNull(Call("a" + _id));
            Assert.AreEqual(429, Call("a" + _id));

            Assert.IsNull(Call("a" + _id, controller: typeof(First02Controller)));
        }

        [TestMethod]
        public void UnauthenticatedCallers_AreCountedByAddress()
        {
            Assert.IsNull(Call(null, ip: "x" + _id));
            Assert.IsNull(Call(null, ip: "x" + _id));
            Assert.AreEqual(429, Call(null, ip: "x" + _id));

            Assert.IsNull(Call(null, ip: "y" + _id));
        }

        /// <summary>以指定的每分鐘上限呼叫一次；放行時回傳 null，否則回傳狀態碼。</summary>
        private static int? Call(string clientId, string ip = "10.0.0.1", Type controller = null, int limit = 2)
        {
            var config = new HttpConfiguration();
            var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/test");
            var owin = new OwinContext();
            owin.Request.RemoteIpAddress = ip;
            request.Properties["MS_OwinContext"] = owin;
            request.SetConfiguration(config);

            var controllerContext = new HttpControllerContext(config, new HttpRouteData(new HttpRoute()), request)
            {
                ControllerDescriptor = new HttpControllerDescriptor(config, "First", controller ?? typeof(First01Controller))
            };
            if (clientId != null)
            {
                controllerContext.RequestContext.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(SecurityConstants.ClientIdClaimType, clientId) }, "Test"));
            }
            else
            {
                controllerContext.RequestContext.Principal = new ClaimsPrincipal(new ClaimsIdentity());
            }

            var context = new HttpActionContext(controllerContext, new Mock<HttpActionDescriptor>().Object);
            new RateLimitAttribute(limit).OnActionExecuting(context);

            if (context.Response == null)
                return null;
            Assert.IsNotNull(context.Response.Headers.RetryAfter, "429 應附帶 Retry-After");
            return (int)context.Response.StatusCode;
        }
    }
}
