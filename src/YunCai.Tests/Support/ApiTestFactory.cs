using System.Net.Http.Headers;
using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace YunCai.Tests.Support;

/// <summary>
/// HTTP 集成测试装置：跑真实的 <c>Program.cs</c> 组合根，认证、限流、模型绑定、
/// Problem Details 全部生效，只把数据库换成内存 SQLite（生产注册的最后一条生效）。
/// 正式环境的账号与账套由用户注册、建账产生，这里在宿主启动后直接落库，
/// 让用例有一个可登录、且对默认账套有权限的身份。
/// 每个实例一套独立库与宿主，测试类各自 new，用完即弃。
/// </summary>
public class ApiTestFactory : WebApplicationFactory<Program>
{
    /// <summary>签名密钥仅测试用；生产环境缺失会直接启动失败，这里给足 32 位避免踩闸门。</summary>
    public const string TestJwtKey = "yuncai-integration-test-signing-key-not-for-production";

    public const string SeededAdminUsername = "admin";
    public const string SeededAdminPassword = "integration-test-admin-password";

    /// <summary>税局服务的内部共享密钥（测试用固定值），让内部回写接口的鉴权分支可测。</summary>
    public const string TestTaxGatewayInternalKey = "yuncai-integration-test-tax-gateway-internal-key";

    private readonly SqliteConnection _connection;

    static ApiTestFactory()
    {
        // Program.cs 用 WebApplicationBuilder 建配置，WAF 的 ConfigureAppConfiguration 注不进去；
        // 它在建完默认源后又调 AddEnvironmentVariables()，所以环境变量是唯一能稳定盖过
        // appsettings*.json 的入口——开发者本机的真实连接串与密钥放在 appsettings.Development.json（不入库），CI 没有，
        // 两边都必须能起来，测试不能依赖开发者本机机密文件。
        foreach (var (key, value) in new Dictionary<string, string>
        {
            // 连接串只为过启动闸门，真正的上下文由下面的 SQLite 注册接管。
            ["ConnectionStrings__DefaultConnection"] = "Host=localhost;Database=yuncai_tests;Username=test;Password=test",
            ["Jwt__Key"] = TestJwtKey,
            ["YunCai__Database__AutoMigrate"] = "false",
            ["YunCai__Networking__HttpsRedirection"] = "false",
            ["YunCai__Networking__UseHsts"] = "false",
            ["YunCai__Logging__File"] = "",
            // 税局通道拆成独立服务后，主站的转发入口按这两个键判断「有没有启用」：
            // 密钥给固定值（内部回写接口要测鉴权），BaseUrl 留空 = 这套部署没起税局服务，
            // 用例据此断言接口给出「未启用」的中文提示而不是 500。
            ["YunCai__TaxGateway__InternalKey"] = TestTaxGatewayInternalKey,
            ["YunCai__TaxGateway__BaseUrl"] = "",
            ["Serilog__MinimumLevel__Default"] = "Error",
        })
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }

    public ApiTestFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        // Program.cs 在 Build() 之后立刻访问数据库，表结构必须赶在宿主启动前建好，
        // 所以这里用一次性上下文建表，而不是等 ConfigureTestServices 里的注册生效。
        using var bootstrapping = new AppDbContext(SqliteOptions());
        bootstrapping.Database.EnsureCreated();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Production 环境走真实管道（UseExceptionHandler + Problem Details），
        // 开发环境的 OpenAPI 端点由 DevelopmentApiTestFactory 单独覆盖。
        builder.UseEnvironment("Production");

        builder.ConfigureTestServices(services =>
        {
            // 供接线闸门枚举真实注册表：漏注册的服务依赖只能靠这张表在运行时发现。
            ServiceRegistrations = services;
            // 生产的 AddDbContext 已经挂了 Npgsql provider，只追加一条 SQLite 注册会让 EF 抛
            // 「Only a single database provider can be registered」，必须先把上下文与其 Options 描述符摘干净。
            foreach (var descriptor in services.Where(d =>
                         d.ServiceType == typeof(AppDbContext)
                         || d.ServiceType.FullName?.Contains("DbContextOptions") == true).ToList())
            {
                services.Remove(descriptor);
            }

            // 与生产一致：审计拦截器按请求作用域解析，实体级变更自动留痕。
            services.AddDbContext<AppDbContext>((sp, options) => options
                .UseSqlite(_connection)
                .AddInterceptors(
                    sp.GetRequiredService<YunCai.Modules.Auditing.Infrastructure.AuditSaveChangesInterceptor>()));

            services.AddHostedService<FixtureStartup>();

            // 生产环境不会自动挂 Mock 短信通道（仅 Development+Provider=Mock 才挂），但测试要能端到端跑
            // 「忘记密码 / 验证码登录」：直接覆盖 ISmsSender 为 MockSmsSender，发码回显 DebugCode。
            foreach (var descriptor in services.Where(d =>
                         d.ServiceType == typeof(YunCai.Modules.Identity.Application.ISmsSender)).ToList())
            {
                services.Remove(descriptor);
            }

            services.AddSingleton<YunCai.Modules.Identity.Application.ISmsSender,
                YunCai.Modules.Identity.Infrastructure.Sms.MockSmsSender>();
        });
    }

    /// <summary>宿主最终使用的服务注册表（含 Program.cs 与测试覆盖项），只读枚举用。</summary>
    public IServiceCollection? ServiceRegistrations { get; private set; }

    private DbContextOptions<AppDbContext> SqliteOptions() =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

    /// <summary>新开一个上下文等于一次新的请求作用域，用于直查数据库做断言或补充种子数据。</summary>
    public AppDbContext NewContext() => new(SqliteOptions());

    /// <summary>
    /// 签发访问令牌。走生产 <see cref="ITokenService"/>，顺带覆盖令牌签发链路；
    /// 不经 /Auth/login 也就不会消耗该端点的按 IP 限流额度。
    /// </summary>
    public string CreateToken(string userId)
    {
        // 鉴权时会按 sub 回查账号状态与令牌版本，令牌必须对应真实存在的启用账号。
        using var db = NewContext();
        var user = db.Users.AsNoTracking().Single(u => u.Id == userId);
        return Services.GetRequiredService<ITokenService>().CreateToken(user).Token;
    }

    /// <summary>
    /// 带 Bearer 令牌的客户端，用于访问受 <c>[Authorize]</c> 保护的端点。
    /// 不指定用户时以播种管理员身份访问——账套访问校验按成员身份放行，
    /// 播种出的默认账套只有管理员是成员。
    /// 传 <paramref name="stepUpPassword"/> 时再挂一层自动二次确认（模拟前端 StepUpProvider），
    /// 写请求会带上 X-Step-Up-Token；验证 428 分支的用例不要传。
    /// </summary>
    public HttpClient CreateAuthenticatedClient(string? userId = null, string? stepUpPassword = null)
    {
        // 先建客户端触发宿主启动与播种，账号才在库里。
        var client = CreateClient();
        userId ??= GetSeededAdminUserId();
        var token = CreateToken(userId);

        if (stepUpPassword is not null)
        {
            client.Dispose();
            client = CreateDefaultClient(new StepUpHandler(() =>
            {
                var inner = CreateClient();
                inner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return inner;
            }, stepUpPassword));
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>播种管理员的用户标识；先建客户端触发宿主启动与播种。</summary>
    public string GetSeededAdminUserId()
    {
        using var db = NewContext();
        return db.Users.Single(u => u.Username == SeededAdminUsername).Id;
    }

    /// <summary>
    /// 宿主启动时准备测试身份：一个系统管理员登录账号 + 一个默认账套，并把账套的创建者成员绑到该账号，
    /// 否则账套访问校验会把用例挡在门外。建账走真实的 <see cref="MemberService"/>，与 POST /AccountSets 同口径。
    /// </summary>
    private sealed class FixtureStartup : IHostedService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public FixtureStartup(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var admin = new User
            {
                Id = Guid.CreateVersion7().ToString("N"),
                Username = SeededAdminUsername,
                DisplayName = "管理员"
            };
            admin.SetPassword(PasswordHasher.Hash(SeededAdminPassword));
            admin.PromoteToSystemAdmin();
            db.Users.Add(admin);

            var defaultSet = AccountSet.Create(
                "默认账套",
                "默认单位",
                AccountingStandard.Enterprise,
                TaxpayerType.General,
                "人民币",
                DateTime.UtcNow.Year,
                1);
            defaultSet.MarkAsCurrent();
            db.AccountSets.Add(defaultSet);
            await db.SaveChangesAsync(cancellationToken);

            await scope.ServiceProvider.GetRequiredService<MemberService>()
                .EnsureOwnerAsync(defaultSet.Id, "默认单位", admin.Id, admin.Phone, cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
