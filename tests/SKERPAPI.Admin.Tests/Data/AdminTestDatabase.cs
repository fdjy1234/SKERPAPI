using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SKERPAPI.Admin.Tests.Data;

/// <summary>
/// 以 database/*.sql 建立的臨時 RBAC 資料庫，Dispose 時刪除。
/// 預設使用 LocalDB，可用環境變數 SKERPAPI_TEST_SQL 指定其他 SQL Server。無法連線時 Inconclusive。
/// </summary>
internal sealed class AdminTestDatabase : IDisposable
{
    private readonly string _serverConnectionString;
    private readonly string _databaseName = "SKERPAPI_AdminTest_" + Guid.NewGuid().ToString("N");

    private AdminTestDatabase(string serverConnectionString)
    {
        _serverConnectionString = serverConnectionString;
        ConnectionString = new SqlConnectionStringBuilder(serverConnectionString)
        {
            InitialCatalog = _databaseName
        }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static AdminTestDatabase Create()
    {
        var server = Environment.GetEnvironmentVariable("SKERPAPI_TEST_SQL")
                     ?? @"Data Source=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60";
        var database = new AdminTestDatabase(server);

        try
        {
            using (var connection = new SqlConnection(new SqlConnectionStringBuilder(server) { InitialCatalog = "master" }.ConnectionString))
                connection.Open();
        }
        catch (SqlException ex)
        {
            Assert.Inconclusive("SQL Server is not available: " + ex.Message);
        }

        Execute(server, $"CREATE DATABASE [{database._databaseName}]");
        try
        {
            foreach (var script in new[] { "001_rbac_schema.sql", "002_rbac_seed.sql", "003_admin_audit.sql" })
                Execute(database.ConnectionString, File.ReadAllText(FindScript(script)));
        }
        catch
        {
            database.Dispose();
            throw;
        }
        return database;
    }

    public void Dispose()
    {
        try
        {
            Execute(_serverConnectionString,
                $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]; END");
        }
        catch
        {
            // 清理失敗不影響測試結果
        }
    }

    private static string FindScript(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "database", fileName);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"找不到 database/{fileName}");
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        command.ExecuteNonQuery();
    }
}
