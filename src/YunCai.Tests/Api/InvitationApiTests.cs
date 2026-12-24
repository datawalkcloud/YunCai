using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>账套成员邀请端点：发起 / 列表 / 重复拦截 / 手机号匹配守卫 / 成功接受 / 撤销。</summary>
public sealed class InvitationApiTests : IDisposable
{
    private const string InvitedPhone = "13900009999";
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    private async Task<string> FirstNonAdminRoleIdAsync(Guid accountSetId)
    {
        var roles = await _h.Client.GetFromJsonAsync<JsonElement>(ApiHarness.ResourcePath(accountSetId, "roles"));
        foreach (var r in roles.EnumerateArray())
        {
            if (!r.GetProperty("isAdmin").GetBoolean())
            {
                return r.GetProperty("id").GetString()!;
            }
        }
        throw new InvalidOperationException("未找到非管理员角色。");
    }

    [Fact]
    public async Task Create_List_Guard_Accept_Cancel_Works()
    {
        var setId = await _h.CreateAccountSetAsync("邀请测试");
        var roleId = await FirstNonAdminRoleIdAsync(setId);

        // 1) 发起邀请 → 201，带回令牌。
        var createResp = await _h.Client.PostAsJsonAsync(ApiHarness.ResourcePath(setId, "invitations"),
            new { phone = InvitedPhone, name = "受邀请人", roleId });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var token = created.GetProperty("token").GetString();
        Assert.False(string.IsNullOrEmpty(token));

        // 2) 待接受列表包含该邀请。
        var list = await _h.Client.GetFromJsonAsync<JsonElement>(
            ApiHarness.ResourcePath(setId, "invitations") + "?pendingOnly=true");
        Assert.Contains(list.EnumerateArray(), e => e.GetProperty("phone").GetString() == InvitedPhone);

        // 3) 同手机号重复邀请被拒。
        var dup = await _h.Client.PostAsJsonAsync(ApiHarness.ResourcePath(setId, "invitations"),
            new { phone = InvitedPhone, name = "重复", roleId });
        Assert.Equal(HttpStatusCode.BadRequest, dup.StatusCode);

        // 4) 非被邀请手机号（管理员无手机号）接受被守卫拦截。
        var wrongPhone = await _h.Client.PostAsJsonAsync("/invitations/accept", new { token });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPhone.StatusCode);

        // 5) 以被邀请手机号登录的账号接受 → 成功，并成为成员。
        var inviteeId = SeedUserWithPhone(InvitedPhone);
        var inviteeClient = _h.Factory.CreateAuthenticatedClient(inviteeId);
        var accept = await inviteeClient.PostAsJsonAsync("/invitations/accept", new { token });
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        var members = await _h.Client.GetFromJsonAsync<JsonElement>(ApiHarness.ResourcePath(setId, "members"));
        Assert.Contains(members.EnumerateArray(), e => e.GetProperty("phone").GetString() == InvitedPhone);

        // 6) 撤销一条新邀请 → 204。
        var second = await _h.Client.PostAsJsonAsync(ApiHarness.ResourcePath(setId, "invitations"),
            new { phone = "13900008888", name = "待撤销", roleId });
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        var cancel = await _h.Client.DeleteAsync($"{ApiHarness.ResourcePath(setId, "invitations")}/{secondId}");
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
    }

    /// <summary>直写一个带手机号的登录账号，返回其标识，供以该手机号身份调用接受端点。</summary>
    private string SeedUserWithPhone(string phone)
    {
        using var db = _h.NewContext();
        var user = new User
        {
            Id = Guid.CreateVersion7().ToString("N"),
            Username = phone,
            DisplayName = "受邀请人",
            Phone = phone,
        };
        user.SetPassword(PasswordHasher.Hash("invitee-password-123"));
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }
}
