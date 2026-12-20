using System;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Models;

namespace SKERPAPI.Core.Services
{
    /// <summary>
    /// 從 SQL Server 讀取 API 金鑰、用戶端角色與權限。資料表定義見 database/001_rbac_schema.sql。
    /// </summary>
    public sealed class SqlRbacStore : IRbacService, IApiKeyStore
    {
        private const int MaxClientIdLength = 64;

        private const string FindKeySql = @"
SELECT c.ClientId
FROM dbo.ApiClientKey k
JOIN dbo.ApiClient c ON c.ClientId = k.ClientId
WHERE k.KeyHash = @KeyHash
  AND k.IsEnabled = 1
  AND c.IsEnabled = 1
  AND (k.ExpiresAt IS NULL OR k.ExpiresAt > SYSUTCDATETIME());";

        private const string ResolveSql = @"
SELECT ClientId FROM dbo.ApiClient WHERE ClientId = @ClientId AND IsEnabled = 1;

SELECT RoleId FROM dbo.ClientRole WHERE ClientId = @ClientId;

SELECT DISTINCT rp.PermissionCode
FROM dbo.ClientRole cr
JOIN dbo.RolePermission rp ON rp.RoleId = cr.RoleId
WHERE cr.ClientId = @ClientId;";

        private readonly string _connectionString;

        public SqlRbacStore(string connectionString)
        {
            // 連線字串格式錯誤時於啟動階段就失敗
            _connectionString = new SqlConnectionStringBuilder(connectionString).ConnectionString;
        }

        /// <inheritdoc />
        public async Task<string> FindClientIdAsync(string apiKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(apiKey))
                return null;

            byte[] keyHash;
            using (var sha = SHA256.Create())
                keyHash = sha.ComputeHash(Encoding.UTF8.GetBytes(apiKey));

            var parameters = new DynamicParameters();
            parameters.Add("KeyHash", keyHash, DbType.Binary, size: 32);

            return await QueryAsync(connection => connection.QuerySingleOrDefaultAsync<string>(
                new CommandDefinition(FindKeySql, parameters, cancellationToken: cancellationToken)),
                cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<RbacContext> ResolveAsync(string clientId, CancellationToken cancellationToken = default)
        {
            // 過長的 ID 會被參數長度截斷，可能對應到別的用戶端
            if (string.IsNullOrEmpty(clientId) || clientId.Length > MaxClientIdLength)
                return RbacContext.NotRegistered(clientId);

            var parameters = new DynamicParameters();
            parameters.Add("ClientId", clientId, DbType.AnsiString, size: MaxClientIdLength);

            return await QueryAsync(async connection =>
            {
                using (var results = await connection.QueryMultipleAsync(
                    new CommandDefinition(ResolveSql, parameters, cancellationToken: cancellationToken))
                    .ConfigureAwait(false))
                {
                    var storedId = await results.ReadSingleOrDefaultAsync<string>().ConfigureAwait(false);

                    // SQL 比對會忽略大小寫與尾端空白，varchar 轉換也可能改變字元，因此須再逐字比對
                    if (!string.Equals(storedId, clientId, StringComparison.Ordinal))
                        return RbacContext.NotRegistered(clientId);

                    return new RbacContext
                    {
                        IsRegistered = true,
                        ClientId = storedId,
                        Roles = (await results.ReadAsync<string>().ConfigureAwait(false)).ToList(),
                        Permissions = (await results.ReadAsync<string>().ConfigureAwait(false)).ToList()
                    };
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        private async Task<T> QueryAsync<T>(Func<SqlConnection, Task<T>> query, CancellationToken cancellationToken)
        {
            try
            {
                using (var connection = new SqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    return await query(connection).ConfigureAwait(false);
                }
            }
            // InvalidOperationException：連線集區耗盡
            catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException)
            {
                throw new RbacStoreUnavailableException(ex);
            }
        }
    }
}
