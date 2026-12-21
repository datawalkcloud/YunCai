using Microsoft.AspNetCore.Hosting;

namespace YunCai.Tests.Support;

/// <summary>
/// 开发环境宿主：继承 <see cref="ApiTestFactory"/> 的内存 SQLite 换库，仅把环境切到 Development，
/// 从而挂上 <c>app.MapOpenApi()</c> 端点，供导出 openapi 文档给前端 openapi-generator 使用。
/// 全程内存 SQLite，不连接任何真实数据库。
/// </summary>
public sealed class DevelopmentApiTestFactory : ApiTestFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder); // 先装配 SQLite 换库（内含 UseEnvironment("Production")）
        builder.UseEnvironment("Development"); // 再覆盖为 Development，启用 OpenAPI 端点
    }
}
