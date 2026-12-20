using System;
using System.Data.SqlClient;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SKERPAPI.Tests.Shared
{
    /// <summary>
    /// 以 database/*.sql 建立的臨時 RBAC 資料庫，Dispose 時刪除。
    /// 預設使用 LocalDB，可用環境變數 SKERPAPI_TEST_SQL 指定其他 SQL Server。
    /// </summary>
    internal sealed class TestRbacDatabase : IDisposable
    {
        private readonly string _masterConnectionString;
        private readonly string _databaseName = "SKERPAPI_Test_" + Guid.NewGuid().ToString("N");

        public string ConnectionString { get; }

        private TestRbacDatabase(string serverConnectionString)
        {
            _masterConnectionString = new SqlConnectionStringBuilder(serverConnectionString)
            {
                InitialCatalog = "master"
            }.ConnectionString;
            ConnectionString = new SqlConnectionStringBuilder(serverConnectionString)
            {
                InitialCatalog = _databaseName
            }.ConnectionString;
        }

        public static TestRbacDatabase Create()
        {
            var database = new TestRbacDatabase(
                Environment.GetEnvironmentVariable("SKERPAPI_TEST_SQL")
                ?? @"Data Source=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60");

            try
            {
                using (var connection = new SqlConnection(database._masterConnectionString))
                    connection.Open();
            }
            catch (SqlException ex)
            {
                Assert.Inconclusive("SQL Server is not available: " + ex.Message);
            }

            Execute(database._masterConnectionString, $"CREATE DATABASE [{database._databaseName}]");
            try
            {
                database.RunScript("001_rbac_schema.sql");
                database.RunScript("002_rbac_seed.sql");
            }
            catch
            {
                database.Dispose();
                throw;
            }
            return database;
        }

        public void RunScript(string fileName)
        {
            Execute(File.ReadAllText(Path.Combine(FindRepositoryRoot(), "database", fileName)));
        }

        public void Execute(string sql, params SqlParameter[] parameters)
        {
            Execute(ConnectionString, sql, parameters);
        }

        public object Scalar(string sql)
        {
            using (var connection = new SqlConnection(ConnectionString))
            using (var command = new SqlCommand(sql, connection))
            {
                connection.Open();
                return command.ExecuteScalar();
            }
        }

        public void AddClient(string clientId, bool enabled = true, params string[] roles)
        {
            Execute("INSERT INTO dbo.ApiClient (ClientId, ClientName, IsEnabled) VALUES (@id, @id, @enabled)",
                new SqlParameter("@id", clientId), new SqlParameter("@enabled", enabled));
            foreach (var role in roles)
            {
                Execute("INSERT INTO dbo.ClientRole (ClientId, RoleId) VALUES (@id, @role)",
                    new SqlParameter("@id", clientId), new SqlParameter("@role", role));
            }
        }

        public void AddKey(string clientId, string apiKey, bool enabled = true, DateTime? expiresAtUtc = null)
        {
            using (var sha = SHA256.Create())
            {
                Execute(@"INSERT INTO dbo.ApiClientKey (ClientId, KeyHash, KeyName, IsEnabled, ExpiresAt)
                          VALUES (@id, @hash, N'test', @enabled, @expires)",
                    new SqlParameter("@id", clientId),
                    new SqlParameter("@hash", sha.ComputeHash(Encoding.UTF8.GetBytes(apiKey))),
                    new SqlParameter("@enabled", enabled),
                    new SqlParameter("@expires", (object)expiresAtUtc ?? DBNull.Value));
            }
        }

        public void Dispose()
        {
            SqlConnection.ClearAllPools();
            Execute(_masterConnectionString,
                $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]");
        }

        private static void Execute(string connectionString, string sql, params SqlParameter[] parameters)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(sql, connection))
            {
                command.Parameters.AddRange(parameters);
                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SKERPAPI.sln")))
                directory = directory.Parent;
            return directory?.FullName ?? throw new DirectoryNotFoundException("SKERPAPI.sln not found.");
        }
    }
}
