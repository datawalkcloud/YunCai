using System.Text.Json;
using YunCai.Tests.Support;
using Xunit;
using Xunit.Abstractions;

namespace YunCai.Tests.Api;

/// <summary>
/// 用内存 SQLite 的开发态宿主导出后端 OpenAPI 文档，并回归本次新增的发票预览完整分录字段，
/// 供前端 openapi-generator 重新生成 TS 客户端。全程不连接真实数据库。
/// </summary>
public sealed class OpenApiExportTests : IDisposable
{
    private readonly DevelopmentApiTestFactory _factory = new();
    private readonly ITestOutputHelper _out;

    public OpenApiExportTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ExportDevelopmentOpenApiDocument()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(json);
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        // 回归 #2：预览返回体应包含完整分录行 schema 与 entries 字段。
        Assert.True(schemas.TryGetProperty("InvoiceVoucherEntryPreviewDto", out _),
            "openapi 文档应暴露 InvoiceVoucherEntryPreviewDto（预览完整分录行）");
        var preview = schemas.GetProperty("InvoiceVoucherPreviewDto");
        Assert.True(preview.GetProperty("properties").TryGetProperty("entries", out _),
            "InvoiceVoucherPreviewDto 应含 entries 字段");

        // 落盘供生成器读取。
        var path = Path.Combine(AppContext.BaseDirectory, "openapi-dump.json");
        File.WriteAllText(path, json);
        _out.WriteLine("openapi written: " + path);
        Assert.True(File.Exists(path));
    }
}
