using LiveChat.DevTools;
using LiveChat.Hubs;
using LiveChat.Repositories;
using LiveChat.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());

    if (!builder.Environment.IsDevelopment())
    {
        options.Conventions.Add(new DevelopmentOnlyConvention());
    }
});

// 預設上限 32KB，貼上超長內容會直接斷線；放寬後由 MessageService 回覆字數錯誤（R4）
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 128 * 1024);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.Cookie.Name = "LiveChat.Auth";
        // 已登入但權限不足時回 403，不導向其他頁面
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain; charset=utf-8";
            return context.Response.WriteAsync("403：你沒有權限瀏覽這個頁面。");
        };
    });

// 未標記 [AllowAnonymous] 的端點一律需要登入
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Repository 註冊區
builder.Services.AddSingleton(typeof(IRepository<>), typeof(JsonFileRepository<>));

// Service 註冊區（builder.Services.AddScoped<IXxxService, XxxService>();）
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IChannelService, ChannelService>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<IReadMarkerService, ReadMarkerService>();
builder.Services.AddSingleton<IMessageRateLimiter, MessageRateLimiter>();
builder.Services.AddScoped<IMuteService, MuteService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IMessageSearchService, MessageSearchService>();

// 線上狀態與「正在輸入」（記憶體內）
builder.Services.AddSingleton<IConnectionTracker, ConnectionTracker>();
builder.Services.AddSingleton<ITypingThrottle, TypingThrottle>();
builder.Services.AddSingleton<PresenceBroadcaster>();

// 管理動作的即時通知
builder.Services.AddSingleton<IModerationNotifier, ModerationBroadcaster>();

// SignalR Group 同步
builder.Services.AddSingleton<ChatGroupSynchronizer>();
builder.Services.AddSingleton<IChannelMembershipNotifier>(
    provider => provider.GetRequiredService<ChatGroupSynchronizer>());

// Development 工具
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<SeedResetService>();
}

var app = builder.Build();

// 首次啟動時建立 App_Data
SeedDataInitializer.Initialize(app.Environment.ContentRootPath);

// dotnet run -- --seed：重新產生測試資料並驗證後結束（僅 Development）
if (app.Environment.IsDevelopment() && args.Contains("--seed"))
{
    var checks = app.Services.GetRequiredService<SeedResetService>().Reset();
    foreach (var check in checks)
    {
        Console.WriteLine($"[{(check.Passed ? "通過" : "失敗")}] {check.Name}：{check.Detail}");
    }

    var failedCount = checks.Count(x => !x.Passed);
    Console.WriteLine($"SeedData 驗證：{checks.Count - failedCount}/{checks.Count} 項通過");
    Environment.ExitCode = failedCount == 0 ? 0 : 1;
    return;
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// 沒有內容的錯誤狀態（例如 404）顯示中文錯誤頁；403 已自行寫入內容，不受影響
app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapHub<ChatHub>("/hubs/chat");

app.Run();
