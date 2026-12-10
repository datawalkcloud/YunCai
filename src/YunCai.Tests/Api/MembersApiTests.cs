using System.Net;
using System.Net.Http.Json;
using YunCai.Modules.Identity.Domain;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 账套成员 HTTP 集成测试。重点锁住「新增成员时一并开通登录账号」这条链路
/// （对应 Gitee #IL1PJB 问题1：本地/内网未接短信通道时，被新增的成员不知道如何拿到密码登录）：
/// - 新增成员填了初始密码 → 按手机号建一个可密码登录的账号，并把它绑到成员的 UserId；
/// - 留空初始密码 → 只登记成员，不建登录账号（仍由对方短信首登后自设密码）；
/// - 手机号已存在登录账号但从未设密（短信首登自动建号）→ 补设初始密码，而不是拒绝；
/// - 同账套重复手机号 → 仍然拦截。
/// </summary>
public sealed class MembersApiTests : IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    public MembersApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    private static string Body(string name, string phone, Guid roleId, string? password)
        => System.Text.Json.JsonSerializer.Serialize(new { name, phone, roleId, password });

    private async Task<Guid> FirstNonAdminRoleId(Guid accountSetId)
    {
        var roles = await _client.GetFromJsonAsync<RoleStub[]>(
            ApiHarness.ResourcePath(accountSetId, "Roles"));
        return Array.Find(roles!, r => !r.IsAdmin)!.Id;
    }

    private async Task<(HttpStatusCode Status, string Message)> AddMemberAsync(
        Guid accountSetId, string name, string phone, string? password)
    {
        var roleId = await FirstNonAdminRoleId(accountSetId);
        var response = await _client.PostAsync(
            ApiHarness.ResourcePath(accountSetId, "Members"),
            new StringContent(Body(name, phone, roleId, password), System.Text.Encoding.UTF8, "application/json"));
        var payload = await response.Content.ReadAsStringAsync();
        string? message = null;
        try
        {
            message = System.Text.Json.JsonSerializer.Deserialize<ErrorStub>(payload)?.Message;
        }
        catch
        {
            // 成功时返回的是成员对象而非错误体，忽略解析失败。
        }

        return (response.StatusCode, message ?? payload);
    }

    [Fact]
    public async Task Create_WithInitialPassword_OpensLoginAccountBoundToMember()
    {
        var set = await _h.CreateAccountSetAsync("开登录账号");
        const string phone = "13800000001";
        const string password = "InitPass123";

        var (status, _) = await AddMemberAsync(set, "张三", phone, password);
        Assert.Equal(HttpStatusCode.Created, status);

        // 成员已绑定 UserId。
        using var db = _h.NewContext();
        var member = db.AccountSetMembers.Single(m => m.AccountSetId == set && m.Phone == phone);
        Assert.NotNull(member.UserId);

        var linked = db.Users.Single(u => u.Id == member.UserId);
        Assert.Equal(phone, linked.Phone);
        Assert.NotNull(linked.PasswordHash);

        // 该手机号可用初始密码登录。
        var login = await _client.PostAsJsonAsync("/Auth/login", new { username = phone, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Create_WithoutPassword_RegistersMemberOnly_NoLoginAccount()
    {
        var set = await _h.CreateAccountSetAsync("仅登记成员");
        const string phone = "13800000002";

        var (status, _) = await AddMemberAsync(set, "李四", phone, null);
        Assert.Equal(HttpStatusCode.Created, status);

        using var db = _h.NewContext();
        var member = db.AccountSetMembers.Single(m => m.AccountSetId == set && m.Phone == phone);
        Assert.Null(member.UserId);
        Assert.Null(db.Users.FirstOrDefault(u => u.Phone == phone));
    }

    [Fact]
    public async Task Create_WithPassword_BackfillsPhoneOnlyAccountCreatedBySmsLogin()
    {
        var set = await _h.CreateAccountSetAsync("补设密码");
        const string phone = "13800000003";
        const string password = "InitPass123";

        // 模拟短信首登自动建出的无密码账号。
        using (var db = _h.NewContext())
        {
            db.Users.Add(new User
            {
                Id = Guid.CreateVersion7().ToString("N"),
                Username = phone,
                DisplayName = "短信用户",
                Phone = phone,
            });
            db.SaveChanges();
        }

        var (status, _) = await AddMemberAsync(set, "王五", phone, password);
        Assert.Equal(HttpStatusCode.Created, status);

        using (var db = _h.NewContext())
        {
            var user = db.Users.Single(u => u.Phone == phone);
            Assert.NotNull(user.PasswordHash);
            var member = db.AccountSetMembers.Single(m => m.AccountSetId == set && m.Phone == phone);
            Assert.Equal(user.Id, member.UserId);
        }
    }

    [Fact]
    public async Task Create_DuplicatePhone_Rejected()
    {
        var set = await _h.CreateAccountSetAsync("重复手机号");
        const string phone = "13800000004";

        var first = await AddMemberAsync(set, "赵六", phone, "InitPass123");
        Assert.Equal(HttpStatusCode.Created, first.Status);

        var second = await AddMemberAsync(set, "赵六二", phone, "InitPass456");
        Assert.Equal(HttpStatusCode.BadRequest, second.Status);
        Assert.Contains("已存在于本账套成员", second.Message);
    }

    private sealed record RoleStub(Guid Id, bool IsAdmin);

    private sealed record ErrorStub(string? Message);
}
