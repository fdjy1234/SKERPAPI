using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Admin.Core.Data;
using SKERPAPI.Admin.Core.Security;

namespace SKERPAPI.Admin.Tests.Data;

[TestClass]
public class AdminRepositoryTests
{
    private const string Actor = @"DOMAIN\tester";

    private static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try
        {
            await action();
        }
        catch (T ex)
        {
            return ex;
        }
        Assert.Fail($"Expected {typeof(T).Name} was not thrown.");
        return null!;
    }

    private AdminTestDatabase _db = null!;
    private AdminRepository _repo = null!;

    [TestInitialize]
    public void Init()
    {
        _db = AdminTestDatabase.Create();
        _repo = new AdminRepository(_db.ConnectionString);
    }

    [TestCleanup]
    public void Cleanup() => _db?.Dispose();

    [TestMethod]
    public async Task CreateClient_DuplicateThrowsDuplicateKey()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");

        await ThrowsAsync<DuplicateKeyException>(() =>
            _repo.CreateClientAsync(Actor, "c1", "name"));
    }

    [TestMethod]
    public async Task CreateClient_CaseVariantIsDuplicate()
    {
        // 資料庫的 varchar 比對不分大小寫，但主系統以 Ordinal 再比對一次。
        // 管理網頁建立 "C1" 時若已有 "c1"，應被視為重複，避免用戶端被混淆。
        await _repo.CreateClientAsync(Actor, "c1", "name");

        await ThrowsAsync<DuplicateKeyException>(() =>
            _repo.CreateClientAsync(Actor, "C1", "name"));
    }

    [TestMethod]
    public async Task IssueKey_StoresOnlyHash_AndAuditDoesNotContainKey()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");

        var plainKey = await _repo.IssueKeyAsync(Actor, "c1", "default", 0);

        Assert.AreEqual(64, plainKey.Length);
        using var connection = new SqlConnection(_db.ConnectionString);
        var stored = await connection.QuerySingleAsync<byte[]>(
            "SELECT KeyHash FROM dbo.ApiClientKey WHERE ClientId = 'c1';");
        CollectionAssert.AreEqual(ApiKeyGenerator.Hash(plainKey), stored);

        var audits = await _repo.ListAuditAsync(50);
        Assert.IsFalse(audits.Any(a => (a.Detail ?? "").Contains(plainKey)));
        Assert.IsFalse(audits.Any(a => a.Detail != null && a.Detail.Contains(Convert.ToHexString(stored).ToLowerInvariant())));
    }

    [TestMethod]
    public async Task IssueKey_InvalidExpiryIsRejected()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");

        await ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _repo.IssueKeyAsync(Actor, "c1", "default", -1));
    }

    [TestMethod]
    public async Task IssueKey_MissingExpiryIsRejected()
    {
        // 留空不可被當成 0（不過期）
        await _repo.CreateClientAsync(Actor, "c1", "name");

        await ThrowsAsync<ArgumentException>(() =>
            _repo.IssueKeyAsync(Actor, "c1", "default", null));

        Assert.AreEqual(0, (await _repo.ListKeysAsync("c1")).Count);
    }

    [TestMethod]
    public async Task DeleteRole_InUseIsRejected()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");
        await _repo.AssignRoleAsync(Actor, "c1", "AOI_Operator");

        await ThrowsAsync<InvalidOperationException>(() =>
            _repo.DeleteRoleAsync(Actor, "AOI_Operator"));
    }

    [TestMethod]
    public async Task DeletePermission_InUseIsRejected()
    {
        // 種子資料：AOI_Operator 使用 aoi:status:query
        await ThrowsAsync<InvalidOperationException>(() =>
            _repo.DeletePermissionAsync(Actor, "aoi:status:query"));
    }

    [TestMethod]
    public async Task SetRolePermissions_ReplacesList()
    {
        await _repo.SetRolePermissionsAsync(Actor, "AOI_Operator", new[] { "aoi:status:query" });

        var roles = await _repo.ListRolesAsync();
        var role = roles.Single(r => r.RoleId == "AOI_Operator");
        CollectionAssert.AreEqual(new[] { "aoi:status:query" }, role.Permissions.ToList());
    }

    [TestMethod]
    public async Task SetRolePermissions_InvalidCodeRollsBack()
    {
        var before = (await _repo.ListRolesAsync()).Single(r => r.RoleId == "AOI_Operator").Permissions.Count;

        await ThrowsAsync<ArgumentException>(() =>
            _repo.SetRolePermissionsAsync(Actor, "AOI_Operator", new[] { "bad code" }));

        var after = (await _repo.ListRolesAsync()).Single(r => r.RoleId == "AOI_Operator").Permissions.Count;
        Assert.AreEqual(before, after);
    }

    [TestMethod]
    public async Task SetRolePermissions_DeletedPermissionIsRejectedAndRollsBack()
    {
        // 頁面開啟後，權限被其他管理員刪除
        var before = (await _repo.ListRolesAsync()).Single(r => r.RoleId == "AOI_Operator").Permissions.ToList();

        var ex = await ThrowsAsync<KeyNotFoundException>(() =>
            _repo.SetRolePermissionsAsync(Actor, "AOI_Operator", new[] { "aoi:status:query", "aoi:gone:query" }));

        StringAssert.Contains(ex.Message, "aoi:gone:query");
        var after = (await _repo.ListRolesAsync()).Single(r => r.RoleId == "AOI_Operator").Permissions.ToList();
        CollectionAssert.AreEqual(before, after);
    }

    [TestMethod]
    public async Task AssignRole_UnknownRoleIsNotFound()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");

        await ThrowsAsync<KeyNotFoundException>(() =>
            _repo.AssignRoleAsync(Actor, "c1", "NO_SUCH_ROLE"));
    }

    [TestMethod]
    public async Task Writes_AreAudited()
    {
        await _repo.CreateClientAsync(Actor, "c1", "name");
        await _repo.SetClientEnabledAsync(Actor, "c1", false);

        var audits = await _repo.ListAuditAsync(10);
        CollectionAssert.Contains(audits.Select(a => a.Action).ToList(), "CreateClient");
        CollectionAssert.Contains(audits.Select(a => a.Action).ToList(), "DisableClient");
        Assert.IsTrue(audits.All(a => a.Actor == Actor));
    }
}
