using YunCai.TaxGateway.Application;
using YunCai.TaxGateway.Contracts;
using YunCai.TaxGateway.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

var internalKey = builder.Configuration["TaxGateway:InternalKey"];
var mainApiBaseUrl = builder.Configuration["TaxGateway:MainApiBaseUrl"];

// 与主站同口径：配置不全就直接让进程起不来，而不是「照常服务但税局接口默默失败」。
if (string.IsNullOrWhiteSpace(internalKey) || internalKey.Length < 32)
{
    throw new InvalidOperationException(
        "缺少 TaxGateway:InternalKey（至少 32 位随机串）：主 API 与税局服务之间的内部凭据。");
}

if (!Uri.TryCreate(mainApiBaseUrl, UriKind.Absolute, out _))
{
    throw new InvalidOperationException("缺少或非法的 TaxGateway:MainApiBaseUrl：登录态要回写给主站。");
}

var loggerConfiguration = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext();

// 容器里工作目录不可靠，默认只输出到控制台；需要落盘时配置 TaxGateway:Logging:File 为绝对路径。
var loggingFile = builder.Configuration["TaxGateway:Logging:File"];
if (!string.IsNullOrWhiteSpace(loggingFile))
{
    loggerConfiguration.WriteTo.File(
        loggingFile,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff} {Level:u3}] {Message:lj}{NewLine}{Exception}");
}

Log.Logger = loggerConfiguration.CreateLogger();
builder.Services.AddSerilog(Log.Logger);

builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<TaxPortalBrowserHandoffStore>();
builder.Services.AddSingleton<ITaxPortalStateStore, RemoteTaxPortalStateStore>();
builder.Services.AddHttpClient<RemoteTaxPortalStateStore>();
// 无头浏览器与登录会话常驻本进程：单例，且本服务只能单副本部署。
builder.Services.AddSingleton<TaxPortalService>();

var app = builder.Build();

// 与主站同口径的兜底：业务校验类异常把中文文案回给主站（主站会原样透给网页），
// 其余异常只给通用提示，不外泄堆栈。
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { message = ex.Message }, context.RequestAborted);
    }
    catch (Exception ex)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(
            new { message = "税局服务处理这次请求时出错，请查看税局服务日志。" },
            context.RequestAborted);
        app.Logger.LogError(ex, "税局接口 {Path} 未处理异常", context.Request.Path);
    }
});

// 探针放行，其余内部接口一律校验共享密钥。税局服务不做用户认证：
// 用户身份与账套权限由主 API 校验完再随请求带进来。
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/health"))
    {
        await next();
        return;
    }

    if (!TaxGatewayAuth.KeyMatches(
            context.Request.Headers[TaxGatewayAuth.HeaderName].ToString(),
            internalKey))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { message = "内部接口密钥不匹配。" }, context.RequestAborted);
        return;
    }

    await next();
});

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

// 退出前销毁浏览器进程，避免残留 Chromium 子进程占着内存。
app.Lifetime.ApplicationStopping.Register(() =>
{
    app.Services.GetRequiredService<TaxPortalService>().DisposeAsync().AsTask().GetAwaiter().GetResult();
});

try
{
    app.Run();
}
finally
{
    Log.CloseAndFlush();
}
