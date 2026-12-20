using System;
using System.Collections.Generic;
using System.Linq;

namespace SKERPAPI.Core.Models
{
    /// <summary>
    /// 用戶端的授權上下文，在 RbacAuthorizeAttribute 中用於授權判斷。
    /// </summary>
    public sealed class RbacContext
    {
        /// <summary>用戶端是否已登記且啟用</summary>
        public bool IsRegistered { get; set; }

        public string ClientId { get; set; }

        public IReadOnlyList<string> Roles { get; set; } = new List<string>();

        /// <summary>擁有的權限清單（格式：module:resource:action）</summary>
        public IReadOnlyList<string> Permissions { get; set; } = new List<string>();

        public static RbacContext NotRegistered(string clientId) =>
            new RbacContext { IsRegistered = false, ClientId = clientId };

        /// <summary>檢查是否擁有指定的權限；已授予的權限任一段可為萬用字元 *</summary>
        public bool HasPermission(string permission)
        {
            if (string.IsNullOrEmpty(permission) || Permissions == null) return false;
            var required = permission.Split(':');
            return Permissions.Any(granted => Matches(granted.Split(':'), required));
        }

        private static bool Matches(string[] granted, string[] required)
        {
            return granted.Length == required.Length
                && granted.Zip(required, (g, r) => g == "*" || string.Equals(g, r, StringComparison.OrdinalIgnoreCase))
                          .All(match => match);
        }
    }
}
