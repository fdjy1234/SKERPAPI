using System.Threading;
using System.Threading.Tasks;

namespace SKERPAPI.Core.Interfaces
{
    /// <summary>API 金鑰查詢介面。</summary>
    public interface IApiKeyStore
    {
        /// <returns>金鑰所屬的 client_id；金鑰無效、停用、過期或用戶端停用時為 null</returns>
        /// <exception cref="RbacStoreUnavailableException">金鑰資料庫無法使用</exception>
        Task<string> FindClientIdAsync(string apiKey, CancellationToken cancellationToken = default);
    }
}
