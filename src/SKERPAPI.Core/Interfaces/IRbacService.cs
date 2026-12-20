using System.Threading;
using System.Threading.Tasks;
using SKERPAPI.Core.Models;

namespace SKERPAPI.Core.Interfaces
{
    /// <summary>
    /// RBAC 授權服務介面。
    /// 依已通過認證的 client_id 解析角色與權限清單。
    /// </summary>
    public interface IRbacService
    {
        /// <param name="clientId">認證層確認過的用戶端識別碼</param>
        /// <param name="cancellationToken">取消符記</param>
        /// <returns>授權上下文；用戶端未登記或已停用時 IsRegistered = false</returns>
        /// <exception cref="RbacStoreUnavailableException">權限資料庫無法使用（Fail-Closed）</exception>
        Task<RbacContext> ResolveAsync(string clientId, CancellationToken cancellationToken = default);
    }
}
