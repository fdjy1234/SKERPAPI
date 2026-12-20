using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Owin;
using Microsoft.Owin.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Owin;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Host;

namespace SKERPAPI.E2E.Tests
{
    /// <summary>
    /// 以正式環境的認證管線（Startup.ConfigureAuth）驗證 /api/token 的失敗次數限制。
    /// </summary>
    [TestClass]
    public class TokenRateLimit_E2ETests
    {
        private const int MaxFailures = 3;
        private const string ClientIp = "10.0.0.1";
        private const string ValidSecret = "valid-secret";

        private static readonly string[] _settingKeys =
        {
            "Security:AuthRateLimitMaxFailures", "Security:AuthRateLimitWindowSeconds"
        };

        private readonly Dictionary<string, string> _originalSettings = new Dictionary<string, string>();
        private Func<IDictionary<string, object>, Task> _pipeline;
        private readonly StubKeyStore _keyStore = new StubKeyStore();

        private sealed class StubKeyStore : IApiKeyStore
        {
            public bool Unavailable { get; set; }

            public Task<string> FindClientIdAsync(string apiKey, CancellationToken cancellationToken = default)
            {
                if (Unavailable)
                    throw new RbacStoreUnavailableException(new Exception("down"));
                return Task.FromResult(apiKey == ValidSecret ? "client-a" : null);
            }
        }

        [TestInitialize]
        public void TestInitialize()
        {
            foreach (var key in _settingKeys)
                _originalSettings[key] = ConfigurationManager.AppSettings[key];

            ConfigurationManager.AppSettings["Security:AuthRateLimitMaxFailures"] = MaxFailures.ToString();
            ConfigurationManager.AppSettings["Security:AuthRateLimitWindowSeconds"] = "600";

            var app = new AppBuilder();
            app.Properties["host.AppName"] = "SKERPAPI.E2E.Tests";
            Startup.ConfigureAuth(app, _keyStore);
            app.Run(context =>
            {
                context.Response.StatusCode = 200;
                return Task.CompletedTask;
            });
            _pipeline = (Func<IDictionary<string, object>, Task>)app.Build(
                typeof(Func<IDictionary<string, object>, Task>));
        }

        [TestCleanup]
        public void TestCleanup()
        {
            foreach (var pair in _originalSettings)
                ConfigurationManager.AppSettings[pair.Key] = pair.Value;
        }

        [TestMethod]
        public async Task Token_AfterMaxFailures_Returns429WithRetryAfter_EvenForValidSecret()
        {
            await FailTokenRequests(MaxFailures);

            var response = await RequestToken(ValidSecret);

            Assert.AreEqual(429, response.StatusCode);
            Assert.IsTrue(int.Parse(response.Headers["Retry-After"]) > 0);
        }

        [TestMethod]
        public async Task Token_SuccessfulRequests_AreNotLimited()
        {
            for (var i = 0; i < MaxFailures + 2; i++)
            {
                Assert.AreEqual(200, (await RequestToken(ValidSecret)).StatusCode);
            }
        }

        [TestMethod]
        public async Task Token_SuccessBetweenFailures_DoesNotResetFailureCount()
        {
            await FailTokenRequests(MaxFailures - 1);
            Assert.AreEqual(200, (await RequestToken(ValidSecret)).StatusCode);
            await FailTokenRequests(1);

            Assert.AreEqual(429, (await RequestToken("wrong")).StatusCode);
        }

        [TestMethod]
        public async Task Token_Failures_AreIsolatedPerClientIp()
        {
            await FailTokenRequests(MaxFailures);

            Assert.AreEqual(429, (await RequestToken(ValidSecret)).StatusCode);
            Assert.AreEqual(200, (await RequestToken(ValidSecret, "10.0.0.2")).StatusCode);
        }

        [TestMethod]
        public async Task TokenFailures_And_ApiFailures_ShareTheSameLimit()
        {
            await FailTokenRequests(MaxFailures - 1);
            Assert.AreEqual(401, (await Send("GET", "/webapi/aoi/v1/aoi01/status", null, ClientIp)).StatusCode);

            Assert.AreEqual(429, (await RequestToken(ValidSecret)).StatusCode);
            Assert.AreEqual(429, (await Send("GET", "/webapi/aoi/v1/aoi01/status", null, ClientIp)).StatusCode);
        }

        [TestMethod]
        public async Task ApiSuccessBetweenFailures_DoesNotResetFailureCount()
        {
            await FailTokenRequests(MaxFailures - 1);
            Assert.AreEqual(200, (await SendApi(ValidSecret)).StatusCode);
            Assert.AreEqual(401, (await SendApi("wrong")).StatusCode);

            Assert.AreEqual(429, (await SendApi("wrong")).StatusCode);
            Assert.AreEqual(429, (await RequestToken("wrong")).StatusCode);
        }

        [TestMethod]
        public async Task KeyStoreUnavailable_Returns503_AndIsNotCountedAsFailure()
        {
            _keyStore.Unavailable = true;
            for (var i = 0; i < MaxFailures + 1; i++)
            {
                Assert.AreEqual(503, (await RequestToken(ValidSecret)).StatusCode);
                Assert.AreEqual(503, (await SendApi(ValidSecret)).StatusCode);
            }

            _keyStore.Unavailable = false;
            Assert.AreEqual(200, (await RequestToken(ValidSecret)).StatusCode);
            Assert.AreEqual(200, (await SendApi(ValidSecret)).StatusCode);
        }

        private Task<IOwinResponse> SendApi(string apiKey)
        {
            return Send("GET", "/webapi/aoi/v1/aoi01/status", null, ClientIp, apiKey);
        }

        private async Task FailTokenRequests(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Assert.AreEqual(400, (await RequestToken("wrong-" + i)).StatusCode);
            }
        }

        private Task<IOwinResponse> RequestToken(string secret, string clientIp = ClientIp)
        {
            return Send("POST", "/api/token",
                "grant_type=client_credentials&client_id=client-a&client_secret=" + secret, clientIp);
        }

        private async Task<IOwinResponse> Send(string method, string path, string form, string clientIp, string apiKey = null)
        {
            var context = new OwinContext();
            context.Set<Action<Action<object>, object>>("server.OnSendingHeaders", (callback, state) => { });
            context.Request.Method = method;
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("localhost");
            context.Request.PathBase = PathString.Empty;
            context.Request.Path = new PathString(path);
            context.Request.RemoteIpAddress = clientIp;
            if (apiKey != null)
                context.Request.Headers.Set("X-Api-Key", apiKey);
            if (form != null)
            {
                context.Request.ContentType = "application/x-www-form-urlencoded";
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(form));
            }
            context.Response.Body = new MemoryStream();

            await _pipeline(context.Environment);
            return context.Response;
        }
    }
}
