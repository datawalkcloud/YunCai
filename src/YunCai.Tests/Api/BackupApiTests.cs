using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 备份恢复接口测试。恢复是「先清空本账套全部业务表再写回」的高危操作，
/// 而导出/写回本身走 Npgsql 专有 SQL（information_schema、::uuid 显式转换），内存库跑不通，
/// 所以这里锁的是**破坏发生之前**必须成立的三道闸门：二次确认、账套归属、账套管理员 + 权限，
/// 并用「账还在」证明校验确实排在 DELETE 之前。
/// </summary>
public sealed class BackupApiTests : IDisposable
{
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private sealed record RoleStub(Guid Id);

    private sealed record StepUpStub(string Token);

    /// <summary>建一本有科目有凭证的账，返回账套标识与科目数。</summary>
    private async Task<(Guid Set, int Rows)> SeededBookAsync(string name)
    {
        var set = await _harness.CreateAccountSetAsync(name);
        var cash = _harness.AddRootAccount(set, "1001", "库存现金");
        var receivable = _harness.AddRootAccount(set, "1122", "应收票据");
        await _harness.CreatePostedVoucherAsync(set, "2026-05-09", (cash, 88m, 0m), (receivable, 0m, 88m));
        return (set, LiveRows(set));
    }

    /// <summary>账套内的业务数据行数（科目 + 凭证），用于断言高危操作被拒后数据未被动过。</summary>
    private int LiveRows(Guid accountSetId)
    {
        using var db = _harness.NewContext();
        return db.Accounts.Count(a => a.AccountSetId == accountSetId)
               + db.Vouchers.Count(v => v.AccountSetId == accountSetId);
    }

    private static MultipartFormDataContent PackageContent(string json)
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var form = new MultipartFormDataContent();
        form.Add(file, "file", "账套备份.json");
        return form;
    }

    /// <summary>本系统导出的数据包形态：version / accountSetId / createdAt / tables。</summary>
    private static string PackageOf(Guid accountSetId, string tablesJson = "{}")
        => $$"""{"version":1,"accountSetId":"{{accountSetId}}","createdAt":"2026-05-01T00:00:00Z","tables":{{tablesJson}}}""";

    private Task<HttpResponseMessage> RestoreAsync(Guid accountSetId, string json, HttpClient client)
        => client.PostAsync($"/accountsets/{accountSetId}/backup/restore", PackageContent(json));

    private static async Task<string> MessageAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("message", out var message)
            ? message.GetString() ?? string.Empty
            : document.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() ?? string.Empty : string.Empty;
    }

    /// <summary>播一个能登录的账号，并以手机号把它挂成账套成员（成员身份按手机号回查）。</summary>
    private async Task<string> AddMemberAsync(Guid accountSetId, string username, string phone, string role, string[] permissions)
    {
        var userId = Guid.CreateVersion7().ToString("N");
        using (var db = _harness.NewContext())
        {
            var user = new User { Id = userId, Username = username, DisplayName = username, Phone = phone };
            user.SetPassword(PasswordHasher.Hash("member-login-password"));
            db.Users.Add(user);
            db.SaveChanges();
        }

        var roleResponse = await _harness.Client.PostAsJsonAsync(
            $"/accountsets/{accountSetId}/roles", new { name = role, permissions });
        Assert.True(roleResponse.IsSuccessStatusCode, $"建角色失败：{await roleResponse.Content.ReadAsStringAsync()}");
        var roleId = (await roleResponse.Content.ReadFromJsonAsync<RoleStub>())!.Id;

        var memberResponse = await _harness.Client.PostAsJsonAsync(
            $"/accountsets/{accountSetId}/members", new { name = username, phone, roleId });
        Assert.True(memberResponse.IsSuccessStatusCode, $"加成员失败：{await memberResponse.Content.ReadAsStringAsync()}");
        return userId;
    }

    /// <summary>以该成员身份换取二次确认令牌（模拟前端 StepUpProvider 走一遍密码确认）。</summary>
    private async Task<string> StepUpTokenAsync(string userId)
    {
        using var client = _harness.Factory.CreateAuthenticatedClient(userId);
        var response = await client.PostAsJsonAsync("/Auth/step-up", new { password = "member-login-password" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<StepUpStub>())!.Token;
    }

    [Fact]
    public async Task Restore_WithoutStepUpConfirmation_IsRefusedWith428AndBooksSurvive()
    {
        var (set, rows) = await SeededBookAsync("未确认恢复");

        // 裸客户端：有 Bearer 但没有 X-Step-Up-Token，等价于前端绕过二次确认直接提交
        using var raw = _harness.Factory.CreateAuthenticatedClient();
        var response = await RestoreAsync(set, PackageOf(set), raw);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("step_up_required", body.RootElement.GetProperty("code").GetString());
        Assert.Contains("二次身份确认", body.RootElement.GetProperty("message").GetString());

        // 一个空 tables 的合法包若被放行，等于把整账套业务表清干净，故必须挡在 DELETE 之前
        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Restore_StepUpTokenIssuedForAnotherUser_DoesNotConfirmThisAccount()
    {
        var (set, rows) = await SeededBookAsync("令牌串号");
        var other = await AddMemberAsync(set, "backup-issuer", "13900002222", "签发成员", ["vouchers.view"]);
        var foreignToken = await StepUpTokenAsync(other);

        using var admin = _harness.Factory.CreateAuthenticatedClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/accountsets/{set}/backup/restore")
        {
            Content = PackageContent(PackageOf(set)),
        };
        request.Headers.Add("X-Step-Up-Token", foreignToken);

        var response = await admin.SendAsync(request);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Restore_MissingOrEmptyFile_NamesTheBackupFileAsTheMissingInput()
    {
        var (set, rows) = await SeededBookAsync("空文件恢复");

        // 表单里没有 file 字段（前端只带了别的字段），控制器要点名缺的是备份包
        var noFileForm = new MultipartFormDataContent();
        noFileForm.Add(new StringContent("remark"), "remark");
        var noFile = await _harness.Client.PostAsync($"/accountsets/{set}/backup/restore", noFileForm);
        Assert.Equal(HttpStatusCode.BadRequest, noFile.StatusCode);
        Assert.Contains("请选择要恢复的备份数据包", await noFile.Content.ReadAsStringAsync());

        var empty = await RestoreAsync(set, string.Empty, _harness.Client);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("请选择要恢复的备份数据包", await empty.Content.ReadAsStringAsync());

        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Restore_ContentThatIsNotJson_IsRefusedBeforeAnythingIsDeleted()
    {
        var (set, rows) = await SeededBookAsync("坏格式恢复");

        var response = await RestoreAsync(set, "这不是 JSON 数据包 {{{", _harness.Client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var message = await MessageAsync(response);
        Assert.Contains("备份文件格式不正确", message);
        // 不能把解析器异常原文（含位置信息）甩给用户
        Assert.DoesNotContain("JsonReaderException", message);
        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Restore_PackageWithoutTables_IsRefusedAsNotOurBackup()
    {
        var (set, rows) = await SeededBookAsync("缺表恢复");

        // 缺 tables 段但其他字段齐全：可能是别的系统导出的 JSON，不能当成「恢复成空账」
        var response = await RestoreAsync(
            set, $$"""{"version":1,"accountSetId":"{{set}}","createdAt":"2026-05-01T00:00:00Z"}""", _harness.Client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("缺少数据表内容", await MessageAsync(response));

        // tables 写成数组（手工拼的包）同样不是本系统的备份，不能因为能枚举就往下走
        var wrongKind = await RestoreAsync(set, $$"""{"version":1,"accountSetId":"{{set}}","tables":[]}""", _harness.Client);
        Assert.Equal(HttpStatusCode.BadRequest, wrongKind.StatusCode);
        var wrongKindMessage = await MessageAsync(wrongKind);
        Assert.Contains("缺少数据表内容", wrongKindMessage);

        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Restore_PackageOfAnotherAccountSet_IsRefusedAndNeitherSetLosesData()
    {
        var (set, rows) = await SeededBookAsync("恢复目标账套");
        var (source, sourceRows) = await SeededBookAsync("备份来源账套");

        var response = await RestoreAsync(set, PackageOf(source), _harness.Client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var message = await MessageAsync(response);
        Assert.Contains("其他账套", message);
        // 只允许落到空白账套：提示要点明当前账套已有业务数据，不能跨账套覆盖
        Assert.Contains("空白账套", message);
        Assert.Equal(rows, LiveRows(set));
        Assert.Equal(sourceRows, LiveRows(source));
    }

    [Fact]
    public async Task Restore_ByMemberHoldingBackupEditButNotAdmin_IsRefusedByTheAdminGate()
    {
        var (set, rows) = await SeededBookAsync("非管理员恢复");
        var userId = await AddMemberAsync(set, "backup-editor", "13900003333", "备份操作员", ["backup.view", "backup.edit"]);
        var token = await StepUpTokenAsync(userId);

        using var client = _harness.Factory.CreateAuthenticatedClient(userId);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/accountsets/{set}/backup/restore")
        {
            Content = PackageContent(PackageOf(set)),
        };
        request.Headers.Add("X-Step-Up-Token", token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        // 管理员闸门排在权限闸门之前：给了 backup.edit 也不能恢复
        Assert.Contains("该操作需要账套管理员权限", await MessageAsync(response));
        Assert.Equal(rows, LiveRows(set));
    }

    [Fact]
    public async Task Export_ByMemberWithoutBackupView_IsRefusedAndNamesThePermission()
    {
        var (set, _) = await SeededBookAsync("无权导出");
        var userId = await AddMemberAsync(set, "backup-none", "13900004444", "受限成员", ["vouchers.view"]);

        using var client = _harness.Factory.CreateAuthenticatedClient(userId);
        var response = await client.GetAsync($"/accountsets/{set}/backup");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var message = await MessageAsync(response);
        // 文案要点名是哪条权限（备份恢复·查看），不能只说「无权访问」
        Assert.Contains("备份恢复", message);
        Assert.Contains("查看", message);
    }

    [Fact]
    public async Task Restore_PackageWithNonStringAccountSetId_GetsAChineseFourHundred()
    {
        var (set, rows) = await SeededBookAsync("字段类型异常");

        // 手改过的包里 accountSetId 可能是数字或 null，解析器异常不能变成 500「服务器处理请求时发生错误」
        var numeric = await RestoreAsync(set, """{"version":1,"accountSetId":12345,"tables":{}}""", _harness.Client);
        Assert.Equal(HttpStatusCode.BadRequest, numeric.StatusCode);
        Assert.Contains("其他账套", await MessageAsync(numeric));

        var nullId = await RestoreAsync(set, """{"version":1,"accountSetId":null,"tables":{}}""", _harness.Client);
        Assert.Equal(HttpStatusCode.BadRequest, nullId.StatusCode);
        Assert.Contains("其他账套", await MessageAsync(nullId));

        // 顶层是数组时按属性取值同样会抛解析异常，要归到「不是本系统的备份」
        var arrayRoot = await RestoreAsync(set, """[{"accountSetId":"x","tables":{}}]""", _harness.Client);
        Assert.Equal(HttpStatusCode.BadRequest, arrayRoot.StatusCode);
        Assert.Contains("缺少数据表内容", await MessageAsync(arrayRoot));

        Assert.Equal(rows, LiveRows(set));
    }
}
