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

        // 资产 v2：所有动作须声明 200 响应体，避免生成客户端把返回值当成 void 丢弃。
        Assert.True(schemas.TryGetProperty("FaV2WorkbenchDto", out _),
            "openapi 文档应暴露 FaV2WorkbenchDto");
        Assert.True(schemas.TryGetProperty("FaV2DocumentListDto", out _),
            "openapi 文档应暴露 FaV2DocumentListDto");
        var paths = doc.RootElement.GetProperty("paths");
        var workbench = paths.GetProperty("/accountsets/{accountSetId}/fixedassets/v2/workbench")
            .GetProperty("get").GetProperty("responses").GetProperty("200");
        Assert.True(workbench.TryGetProperty("content", out _),
            "资产 v2 workbench 的 200 响应须声明 content，生成客户端才能解析响应体");

        // 落盘供生成器读取。
        var path = Path.Combine(AppContext.BaseDirectory, "openapi-dump.json");
        File.WriteAllText(path, json);
        _out.WriteLine("openapi written: " + path);
        Assert.True(File.Exists(path));
    }
}
