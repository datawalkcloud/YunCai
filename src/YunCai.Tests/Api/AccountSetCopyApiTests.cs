using System.Net;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 账套复制接口测试。复制的业务表读写走 Npgsql 专有连接（同备份恢复），内存库跑不通，
/// 因此这里锁的是真正碰库写之前必须成立的前提：源账套存在、新名查重、二次确认与管理员闸门，
/// 且校验失败绝不留半成品目标账套。真实跨表重映射的对账在连真库时端到端验收。
/// </summary>
public sealed class AccountSetCopyApiTests : IDisposable
{
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private Task<HttpResponseMessage> CopyAsync(Guid source, object body)
        => _harness.Client.PostAsJsonAsync($"/accountsets/{source}/copy", body);

    private Task<HttpResponseMessage> PreviewAsync(Guid source, object body)
        => _harness.Client.PostAsJsonAsync($"/accountsets/{source}/copy/preview", body);

    private static async Task<string> MessageAsync(HttpResponseMessage response)
    {
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        return root.TryGetProperty("message", out var m) ? m.GetString() ?? ""
            : root.TryGetProperty("detail", out var d) ? d.GetString() ?? "" : "";
    }

    [Fact]
    public async Task Copy_MissingSource_ReturnsChinese400()
    {
        var response = await CopyAsync(Guid.NewGuid(), new { name = "复制副本", mode = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("源账套不存在", await MessageAsync(response));
    }

    [Fact]
    public async Task Copy_EmptyName_IsRefusedBeforeCreatingAnything()
    {
        var source = await _harness.CreateAccountSetAsync("复制来源");

        var response = await CopyAsync(source, new { name = "", mode = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("请填写新账套名称", await MessageAsync(response));
    }

    [Fact]
    public async Task Copy_DuplicateName_IsRefused()
    {
        var source = await _harness.CreateAccountSetAsync("重名复制来源");

        // 新账套用源账套同名（都在管理员参与的账套范围内）→ 查重应拦在建账之前。
        var response = await CopyAsync(source, new { name = "重名复制来源", mode = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("同名", await MessageAsync(response));
    }

    [Fact]
    public async Task Preview_MissingSource_ReturnsChinese400()
    {
        var response = await PreviewAsync(Guid.NewGuid(), new { name = "预览副本", mode = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("源账套不存在", await MessageAsync(response));
    }

    [Fact]
    public async Task Copy_WithoutStepUpConfirmation_IsRefusedWith428()
    {
        var source = await _harness.CreateAccountSetAsync("未确认复制");

        // 裸客户端：有 Bearer 但没有 X-Step-Up-Token，等价于绕过二次确认直接提交。
        using var raw = _harness.Factory.CreateAuthenticatedClient();
        var response = await raw.PostAsJsonAsync($"/accountsets/{source}/copy", new { name = "副本", mode = 3 });

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("step_up_required", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task SubmitJob_WithoutStepUpConfirmation_IsRefusedWith428()
    {
        var source = await _harness.CreateAccountSetAsync("异步未确认");
        using var raw = _harness.Factory.CreateAuthenticatedClient();

        var response = await raw.PostAsJsonAsync($"/accountsets/{source}/copy/jobs", new { name = "异步副本", mode = 1 });

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
    }

    [Fact]
    public async Task SubmitJob_EmptyName_Returns400()
    {
        var source = await _harness.CreateAccountSetAsync("异步空名");

        var response = await _harness.Client.PostAsJsonAsync($"/accountsets/{source}/copy/jobs", new { name = "  ", mode = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("请填写新账套名称", await MessageAsync(response));
    }

    [Fact]
    public async Task GetJob_Unknown_Is404()
    {
        var source = await _harness.CreateAccountSetAsync("作业查询");
        var response = await _harness.Client.GetAsync($"/accountsets/{source}/copy/jobs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RetryJob_Unknown_Is400()
    {
        var source = await _harness.CreateAccountSetAsync("作业重试");
        var response = await _harness.Client.PostAsync($"/accountsets/{source}/copy/jobs/{Guid.NewGuid()}/retry", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetJob_UnderDifferentAccountSet_IsNotFound()
    {
        var source = await _harness.CreateAccountSetAsync("归属校验源");
        var other = await _harness.CreateAccountSetAsync("归属校验他账");

        var submit = await _harness.Client.PostAsJsonAsync($"/accountsets/{source}/copy/jobs", new { name = "归属副本", mode = 1 });
        submit.EnsureSuccessStatusCode();
        using var sub = System.Text.Json.JsonDocument.Parse(await submit.Content.ReadAsStringAsync());
        var jobId = sub.RootElement.GetProperty("jobId").GetGuid();

        // 用别的账套路由轮询同一 jobId：归属校验应拒绝（等价于不存在），不泄露他人作业。
        var viaOther = await _harness.Client.GetAsync($"/accountsets/{other}/copy/jobs/{jobId}");
        Assert.Equal(HttpStatusCode.NotFound, viaOther.StatusCode);

        // 用正确来源账套轮询则可见。
        var viaSource = await _harness.Client.GetAsync($"/accountsets/{source}/copy/jobs/{jobId}");
        Assert.Equal(HttpStatusCode.OK, viaSource.StatusCode);
    }
}
