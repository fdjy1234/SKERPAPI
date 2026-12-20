using System;

namespace SKERPAPI.Core.Interfaces
{
    /// <summary>RBAC 資料庫無法使用。呼叫端應回應 503，不可放行。</summary>
    public sealed class RbacStoreUnavailableException : Exception
    {
        public RbacStoreUnavailableException(Exception innerException)
            : base("RBAC database is unavailable.", innerException)
        {
        }
    }
}
