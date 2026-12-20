using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Permissions;
using SKERPAPI.Core.Services;
using SKERPAPI.Tests.Shared;

namespace SKERPAPI.Core.Tests.Services
{
    /// <summary>SqlRbacStore 整合測試，使用真實 SQL Server（LocalDB）與 database/*.sql。</summary>
    [TestClass]
    public class SqlRbacStoreTests
    {
        private static TestRbacDatabase _db;
        private static SqlRbacStore _store;

        [ClassInitialize]
        public static void ClassInitialize(TestContext _)
        {
            _db = TestRbacDatabase.Create();
            _store = new SqlRbacStore(_db.ConnectionString);

            _db.AddClient("client-aoi", true, "AOI_Operator");
            _db.AddKey("client-aoi", "key-old");
            _db.AddKey("client-aoi", "key-new");
            _db.AddKey("client-aoi", "key-disabled", enabled: false);
            _db.AddKey("client-aoi", "key-expired", expiresAtUtc: DateTime.UtcNow.AddMinutes(-1));
            _db.AddKey("client-aoi", "key-future", expiresAtUtc: DateTime.UtcNow.AddHours(1));
            _db.AddClient("client-off", false, "AOI_Admin");
            _db.AddKey("client-off", "key-of-disabled-client");
            _db.AddClient("client-multi", true, "AOI_Operator", "CAR_Admin");
            _db.AddClient("client-norole");
            _db.AddClient(new string('a', 64), true, "AOI_Admin");
        }

        [ClassCleanup]
        public static void ClassCleanup() => _db?.Dispose();

        [TestMethod]
        [DataRow("key-old", "client-aoi")]
        [DataRow("key-new", "client-aoi")]
        [DataRow("key-future", "client-aoi")]
        [DataRow("KEY-OLD", null)]
        [DataRow("unknown", null)]
        [DataRow("key-disabled", null)]
        [DataRow("key-expired", null)]
        [DataRow("key-of-disabled-client", null)]
        [DataRow("", null)]
        [DataRow(null, null)]
        public async Task FindClientId_ReturnsOwnerOnlyForUsableKeys(string apiKey, string expectedClientId)
        {
            Assert.AreEqual(expectedClientId, await _store.FindClientIdAsync(apiKey));
        }

        [TestMethod]
        public async Task Resolve_RegisteredClient_ReturnsRolesAndPermissions()
        {
            var context = await _store.ResolveAsync("client-aoi");

            Assert.IsTrue(context.IsRegistered);
            Assert.AreEqual("client-aoi", context.ClientId);
            CollectionAssert.AreEquivalent(new[] { "AOI_Operator" }, context.Roles.ToArray());
            Assert.IsTrue(context.HasPermission(RbacPermissions.Aoi.InspectionExecute));
            Assert.IsFalse(context.HasPermission(RbacPermissions.Car.VehicleQuery));
        }

        [TestMethod]
        public async Task Resolve_MultipleRoles_CombinesPermissions()
        {
            var context = await _store.ResolveAsync("client-multi");

            Assert.IsTrue(context.HasPermission(RbacPermissions.Aoi.StatusQuery));
            Assert.IsTrue(context.HasPermission(RbacPermissions.Car.VehicleCreate), "car:*:* 應涵蓋 CAR 權限");
        }

        [TestMethod]
        public async Task Resolve_ClientWithoutRoles_IsRegisteredWithoutPermissions()
        {
            var context = await _store.ResolveAsync("client-norole");

            Assert.IsTrue(context.IsRegistered);
            Assert.AreEqual(0, context.Permissions.Count);
        }

        [TestMethod]
        [DataRow("client-off")]
        [DataRow("unknown")]
        [DataRow("CLIENT-AOI")]
        [DataRow("client-aoi ")]
        [DataRow("\uFF43lient-aoi")] // 全形 c，轉為 varchar 時可能變成半形
        [DataRow("")]
        [DataRow(null)]
        public async Task Resolve_DisabledUnknownOrLookalikeClient_IsNotRegistered(string clientId)
        {
            Assert.IsFalse((await _store.ResolveAsync(clientId)).IsRegistered);
        }

        [TestMethod]
        public async Task Resolve_OverlongClientId_IsNotTruncatedToAnExistingClient()
        {
            Assert.IsTrue((await _store.ResolveAsync(new string('a', 64))).IsRegistered);
            Assert.IsFalse((await _store.ResolveAsync(new string('a', 65))).IsRegistered);
        }

        [TestMethod]
        public async Task UnreachableDatabase_ThrowsRbacStoreUnavailable()
        {
            var store = new SqlRbacStore(
                @"Data Source=(localdb)\SKERPAPI_NoSuchInstance;Integrated Security=True;Connect Timeout=1");

            await Assert.ThrowsExactlyAsync<RbacStoreUnavailableException>(() => store.ResolveAsync("client-aoi"));
            await Assert.ThrowsExactlyAsync<RbacStoreUnavailableException>(() => store.FindClientIdAsync("key"));
        }

        [TestMethod]
        public void Seed_ContainsEveryPermissionConstant()
        {
            var codes = typeof(RbacPermissions).GetNestedTypes()
                .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
                .Select(f => (string)f.GetRawConstantValue())
                .ToList();

            Assert.AreNotEqual(0, codes.Count);
            var missing = new List<string>();
            foreach (var code in codes)
            {
                if ((int)_db.Scalar($"SELECT COUNT(*) FROM dbo.[Permission] WHERE PermissionCode = '{code}'") == 0)
                    missing.Add(code);
            }
            Assert.AreEqual(0, missing.Count, "Missing in 002_rbac_seed.sql: " + string.Join(", ", missing));
        }

        [TestMethod]
        public void Scripts_CanRunAgain_WithoutRestoringRevokedPermissions()
        {
            _db.Execute("DELETE FROM dbo.RolePermission WHERE RoleId = 'CAR_Operator' AND PermissionCode = 'car:vehicle:create'");

            _db.RunScript("001_rbac_schema.sql");
            _db.RunScript("002_rbac_seed.sql");

            Assert.AreEqual(4, _db.Scalar("SELECT COUNT(*) FROM dbo.RolePermission WHERE RoleId = 'CAR_Operator'"));
        }
    }
}
