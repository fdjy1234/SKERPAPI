using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Http;
using Microsoft.Owin;
using Microsoft.Owin.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Owin;
using SKERPAPI.Core.Services;
using SKERPAPI.Host;
using SKERPAPI.Tests.Shared;

namespace SKERPAPI.E2E.Tests
{
    /// <summary>
    /// 完整管線：真實 SQL Server → 認證 → 授權 → Controller。
    /// </summary>
    [TestClass]
    public class RbacDatabase_E2ETests
    {
        private const string AoiStatus = "/webapi/aoi/v1/aoi01/status";
        private const string CarList = "/webapi/car/v1/car01/list";

        private static TestRbacDatabase _db;
        private static Func<IDictionary<string, object>, Task> _pipeline;

        [ClassInitialize]
        public static void ClassInitialize(TestContext _)
        {
            _db = TestRbacDatabase.Create();
            _db.AddClient("client-aoi", true, "AOI_Operator");
            _db.AddKey("client-aoi", "aoi-key");
            _db.AddClient("client-revoked", true, "AOI_Operator");
            _db.AddKey("client-revoked", "revoked-key");
            _db.AddClient("client-busy", true, "AOI_Operator");
            _db.AddKey("client-busy", "busy-key");
            _db.AddClient("client-quiet", true, "AOI_Operator");
            _db.AddKey("client-quiet", "quiet-key");

            // 確保模組 Assembly 已載入（IIS 會自動載入 bin 內所有 DLL）
            GC.KeepAlive(new SKERPAPI.AOI.AOIModuleInitializer());
            GC.KeepAlive(new SKERPAPI.CAR.CARModuleInitializer());

            var store = new SqlRbacStore(_db.ConnectionString);
            var app = new AppBuilder();
            app.Properties["host.AppName"] = "SKERPAPI.E2E.Tests";
            Startup.ConfigureAuth(app, store);
            var config = new HttpConfiguration();
            WebApiConfig.Register(config, store);
            app.UseWebApi(config);
            _pipeline = (Func<IDictionary<string, object>, Task>)app.Build(
                typeof(Func<IDictionary<string, object>, Task>));
        }

        [ClassCleanup]
        public static void ClassCleanup() => _db?.Dispose();

        [TestMethod]
        public async Task ApiKey_IsAuthorizedByDatabaseRoles()
        {
            Assert.AreEqual(200, (await Get(AoiStatus, "X-Api-Key", "aoi-key")).Status);
            Assert.AreEqual(403, (await Get(CarList, "X-Api-Key", "aoi-key")).Status);
            Assert.AreEqual(401, (await Get(AoiStatus, "X-Api-Key", "wrong")).Status);
        }

        [TestMethod]
        public async Task BearerToken_IsAuthorizedByDatabaseRoles()
        {
            var bearer = await GetBearerToken("client-aoi", "aoi-key");

            Assert.AreEqual(200, (await Get(AoiStatus, "Authorization", bearer)).Status);
            Assert.AreEqual(403, (await Get(CarList, "Authorization", bearer)).Status);
        }

        [TestMethod]
        public async Task DisablingClient_BlocksItsKeyAndIssuedTokens()
        {
            var bearer = await GetBearerToken("client-revoked", "revoked-key");
            Assert.AreEqual(200, (await Get(AoiStatus, "Authorization", bearer)).Status);

            _db.Execute("UPDATE dbo.ApiClient SET IsEnabled = 0 WHERE ClientId = 'client-revoked'");

            Assert.AreEqual(401, (await Get(AoiStatus, "X-Api-Key", "revoked-key")).Status);
            Assert.AreEqual(403, (await Get(AoiStatus, "Authorization", bearer)).Status);
        }

        [TestMethod]
        public async Task RateLimit_IsPerClientAndPerController()
        {
            const string devices = "/webapi/aoi/v1/aoi02/devices";
            for (var i = 0; i < 100; i++)
                Assert.AreEqual(200, (await Get(devices, "X-Api-Key", "busy-key")).Status, $"request {i + 1}");

            Assert.AreEqual(429, (await Get(devices, "X-Api-Key", "busy-key")).Status);
            Assert.AreEqual(200, (await Get(AoiStatus, "X-Api-Key", "busy-key")).Status);
            Assert.AreEqual(200, (await Get(devices, "X-Api-Key", "quiet-key")).Status);
        }

        private static async Task<string> GetBearerToken(string clientId, string secret)
        {
            var token = await Send("POST", "/api/token", null, null,
                $"grant_type=client_credentials&client_id={clientId}&client_secret={secret}");
            Assert.AreEqual(200, token.Status, token.Body);
            return "Bearer " + JObject.Parse(token.Body)["access_token"];
        }

        private static Task<(int Status, string Body)> Get(string path, string header, string value)
            => Send("GET", path, header, value, null);

        private static async Task<(int Status, string Body)> Send(
            string method, string path, string header, string value, string form)
        {
            var context = new OwinContext();
            context.Set<Action<Action<object>, object>>("server.OnSendingHeaders", (callback, state) => { });
            context.Request.Method = method;
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("localhost");
            context.Request.PathBase = PathString.Empty;
            context.Request.Path = new PathString(path);
            context.Request.RemoteIpAddress = "10.0.1.1";
            context.Request.Body = Stream.Null;
            if (header != null)
                context.Request.Headers.Set(header, value);
            if (form != null)
            {
                context.Request.ContentType = "application/x-www-form-urlencoded";
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(form));
            }
            var body = new MemoryStream();
            context.Response.Body = body;

            await _pipeline(context.Environment);
            return (context.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
        }
    }
}
