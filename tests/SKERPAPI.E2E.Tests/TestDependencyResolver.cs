using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http.Dependencies;
using SKERPAPI.Core.Interfaces;
using SKERPAPI.Core.Models;

namespace SKERPAPI.E2E.Tests
{
    /// <summary>
    /// 簡易 DI Resolver，用於 E2E 測試環境
    /// </summary>
    public class TestDependencyResolver : IDependencyResolver
    {
        private readonly Dictionary<Type, Func<object>> _registrations = new Dictionary<Type, Func<object>>();

        public TestDependencyResolver()
        {
            // 註冊 AOI Service
            _registrations[typeof(SKERPAPI.AOI.Services.IAOIService)] =
                () => new SKERPAPI.AOI.Services.AOIService();

            // 註冊 CAR Service
            _registrations[typeof(SKERPAPI.CAR.Services.ICARService)] =
                () => new SKERPAPI.CAR.Services.CARService();

            // 註冊 RBAC Service（測試用 Stub，預設回傳所有 Permission 皆通過）
            _registrations[typeof(IRbacService)] =
                () => new AllPermissionsRbacServiceStub();
        }

        public object GetService(Type serviceType)
        {
            if (_registrations.ContainsKey(serviceType))
                return _registrations[serviceType]();

            // 嘗試建立 Controller
            if (!serviceType.IsAbstract && !serviceType.IsInterface)
            {
                try
                {
                    var ctors = serviceType.GetConstructors();
                    if (ctors.Length > 0)
                    {
                        var ctor = ctors.OrderByDescending(c => c.GetParameters().Length).First();
                        var parameters = ctor.GetParameters()
                            .Select(p => GetService(p.ParameterType))
                            .ToArray();
                        return ctor.Invoke(parameters);
                    }
                    return Activator.CreateInstance(serviceType);
                }
                catch { }
            }
            return null;
        }

        public IEnumerable<object> GetServices(Type serviceType) => Enumerable.Empty<object>();
        public IDependencyScope BeginScope() => this;
        public void Dispose() { }
    }

    /// <summary>
    /// E2E 測試用 RBAC Service Stub。
    /// 除 NO_PERMISSION_KEY 外，所有用戶端皆擁有全部權限。
    /// </summary>
    internal sealed class AllPermissionsRbacServiceStub : IRbacService
    {
        public const string E2ETestApiKey = "E2E_TEST_KEY";

        public Task<RbacContext> ResolveAsync(string clientId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new RbacContext
            {
                IsRegistered = true,
                ClientId = clientId,
                Permissions = clientId == "NO_PERMISSION_KEY" ? new string[0] : new[] { "*:*:*" }
            });
        }
    }

    /// <summary>
    /// 模擬 OWIN 認證層：以 X-Api-Key 的值作為 client_id，INVALID_KEY 視為認證失敗。
    /// </summary>
    internal sealed class TestAuthenticationHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.TryGetValues("X-Api-Key", out var values) && values.First() != "INVALID_KEY")
            {
                request.GetRequestContext().Principal = new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim("client_id", values.First()) }, "Test"));
            }
            return base.SendAsync(request, cancellationToken);
        }
    }
}
