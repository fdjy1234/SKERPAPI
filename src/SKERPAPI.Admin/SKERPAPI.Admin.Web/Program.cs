using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;
using SKERPAPI.Admin.Core.Data;
using SKERPAPI.Admin.Core.Security;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("RbacAdmin");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("缺少連線字串 ConnectionStrings:RbacAdmin（管理網頁專用的資料庫帳號）。");

var adminGroup = builder.Configuration["Admin:AdminGroup"];
if (string.IsNullOrWhiteSpace(adminGroup))
    throw new InvalidOperationException("缺少設定 Admin:AdminGroup（管理員 AD 群組的 SID 或名稱）。");

// Windows 驗證（Negotiate / Kerberos）。IIS 端需停用匿名並啟用 Windows 驗證。
builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme)
    .AddNegotiate();

builder.Services.AddAuthorization(options =>
{
    // 預設拒絕：所有頁面都需要已驗證且屬於管理群組
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => AdminGroupAuthorizer.IsInGroup(ctx.User, adminGroup))
        .Build();
});

builder.Services.AddRazorPages();
builder.Services.AddSingleton(new AdminRepository(connectionString));
builder.Services.AddSingleton(new AdminOptions(
    MainWebConfigPath: builder.Configuration["Admin:MainWebConfigPath"]));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();

app.Run();

/// <summary>管理網頁的非敏感設定。</summary>
public sealed record AdminOptions(string? MainWebConfigPath);
