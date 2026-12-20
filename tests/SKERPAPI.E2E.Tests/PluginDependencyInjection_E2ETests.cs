using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Http;
using Microsoft.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Modules;
using SKERPAPI.Host;

namespace SKERPAPI.E2E.Tests
{
    /// <summary>
    /// 以真實的 WebApiConfig.Register 啟動，驗證 App_Data/Plugins 內的外掛 DLL
    /// 能取得 DI 注入的服務。外掛於測試期間動態編譯，確保測試專案未直接參考它。
    /// </summary>
    [TestClass]
    public class PluginDependencyInjection_E2ETests
    {
        private const string PluginSource = @"
using System.Web.Http;
using SKERPAPI.Core.Modules;

namespace SKERPAPI.PluginTest
{
    public interface IGreetingService { string Greet(); }

    public class GreetingService : IGreetingService
    {
        public string Greet() { return ""hello-from-plugin""; }
    }

    public class PluginTestController : ApiController
    {
        private readonly IGreetingService _service;
        public PluginTestController(IGreetingService service) { _service = service; }

        [HttpGet, Route(""webapi/plugintest/greet"")]
        public string Greet() { return _service.Greet(); }
    }

    public class PluginTestModuleInitializer : IModuleInitializer
    {
        public string ModuleName { get { return ""PluginTest""; } }
        public string ModuleVersion { get { return ""1.0.0""; } }
        public void Initialize(HttpConfiguration config)
        {
            config.Properties.TryAdd(""PluginTest.ResolverAtInit"", config.DependencyResolver.GetType().Name);
            config.Properties.AddOrUpdate(""PluginTest.InitCount"", 1, (key, count) => (int)count + 1);
        }
    }
}";

        private const string MissingDependencySource =
            "namespace SKERPAPI.MissingDep { public class Base { } }";

        private const string BrokenPluginSource =
            "namespace SKERPAPI.PluginBroken { public class BrokenService : SKERPAPI.MissingDep.Base { } }";

        private static HttpConfiguration _config;
        private static HttpServer _server;
        private static HttpClient _client;

        /// <summary>任何測試啟動 Host 後外掛 DLL 就會被鎖定，因此須在所有測試之前編譯。</summary>
        [AssemblyInitialize]
        public static void AssemblyInitialize(TestContext _) => CompilePlugins();

        [ClassInitialize]
        public static void ClassInitialize(TestContext _)
        {
            _config = new HttpConfiguration();
            WebApiConfig.Register(_config, new AllPermissionsRbacServiceStub());
            _server = new HttpServer(_config);
            _client = new HttpClient(_server) { BaseAddress = new Uri("http://localhost/") };
        }

        [ClassCleanup]
        public static void ClassCleanup()
        {
            _client?.Dispose();
            _server?.Dispose();
        }

        [TestMethod]
        public async Task PluginController_WithConstructorInjectedService_ReturnsServiceResult()
        {
            var response = await _client.GetAsync("webapi/plugintest/greet");
            var body = await response.Content.ReadAsStringAsync();

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);
            Assert.AreEqual("\"hello-from-plugin\"", body);
        }

        [TestMethod]
        public void PluginInitializer_RunsAfterDependencyResolverIsConfigured()
        {
            Assert.IsTrue(_config.Properties.TryGetValue("PluginTest.ResolverAtInit", out var resolver),
                "Plugin initializer was not executed.");
            Assert.AreEqual("AutofacWebApiDependencyResolver", resolver);
        }

        [TestMethod]
        public void PluginInitializer_RunsExactlyOnce()
        {
            Assert.IsTrue(_config.Properties.TryGetValue("PluginTest.InitCount", out var count),
                "Plugin initializer was not executed.");
            Assert.AreEqual(1, count);
        }

        [TestMethod]
        public void PluginWithMissingDependency_IsSkipped_WithoutBreakingStartup()
        {
            // ClassInitialize 已在壞掉的 Plugin 存在時完成啟動
            var loaded = PluginLoader.GetLoadedPluginAssemblies().Select(a => a.GetName().Name).ToArray();

            CollectionAssert.Contains(loaded, "SKERPAPI.PluginTest");
            CollectionAssert.DoesNotContain(loaded, "SKERPAPI.PluginBroken");
        }

        private static void CompilePlugins()
        {
            var pluginDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "Plugins");
            Directory.CreateDirectory(pluginDir);

            // 固定檔名：DLL 載入後無法刪除，下次執行時直接覆寫，不會累積
            Compile(Path.Combine(pluginDir, "SKERPAPI.PluginTest.dll"), PluginSource);

            // 相依 DLL 放在暫存目錄，編譯後即刪除，使 PluginBroken 執行期找不到它
            var tempDir = Path.Combine(Path.GetTempPath(), "SKERPAPI_Plugin_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var dependency = Path.Combine(tempDir, "MissingDep.dll");
                Compile(dependency, MissingDependencySource);
                Compile(Path.Combine(pluginDir, "SKERPAPI.PluginBroken.dll"), BrokenPluginSource, dependency);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        private static void Compile(string outputPath, string source, params string[] extraReferences)
        {
            var parameters = new CompilerParameters
            {
                OutputAssembly = outputPath,
                GenerateInMemory = false
            };
            parameters.ReferencedAssemblies.Add("System.dll");
            parameters.ReferencedAssemblies.Add("System.Core.dll");
            parameters.ReferencedAssemblies.Add(typeof(HttpClient).Assembly.Location);
            parameters.ReferencedAssemblies.Add(typeof(ApiController).Assembly.Location);
            parameters.ReferencedAssemblies.Add(typeof(IModuleInitializer).Assembly.Location);
            parameters.ReferencedAssemblies.AddRange(extraReferences);

            using (var provider = new CSharpCodeProvider())
            {
                var result = provider.CompileAssemblyFromSource(parameters, source);
                Assert.IsFalse(result.Errors.HasErrors,
                    string.Join(Environment.NewLine, result.Errors.Cast<CompilerError>()));
            }
        }
    }
}
