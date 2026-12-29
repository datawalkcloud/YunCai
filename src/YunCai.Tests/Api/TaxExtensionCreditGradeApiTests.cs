using System.Net;
using System.Net.Http.Json;
using YunCai.TaxGateway.Contracts;
using Xunit;
using YunCai.Tests.Support;

namespace YunCai.Tests.Api;

/// <summary>
/// 报税助手检测到税局首页已登录后，凭插件短期 token 静默回传纳税信用等级；
/// 回传税号必须与账套一致才写入，避免把别家企业的等级记到当前账套。
/// </summary>
public sealed class TaxExtensionCreditGradeApiTests : IDisposable
{
    private const string TaxpayerNumber = "000000000000000001";
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task PluginToken_税号与账套一致才写入_不匹配或非法等级不落库()
    {
        var accountSetId = await _h.CreateAccountSetAsync("插件信用等级账套");
        using (var db = _h.NewContext())
        {
            var account = db.AccountSets.Single(item => item.Id == accountSetId);
            account.UpdateTaxInfo(TaxpayerNumber, 13m, 25m);
            await db.SaveChangesAsync();
        }

        var ticketResponse = await _h.Client.PostAsJsonAsync(
            $"/TaxExtension/{accountSetId}/session/ticket", new { extensionId = "ext-credit-grade" });
        ticketResponse.EnsureSuccessStatusCode();
        var ticket = (await ticketResponse.Content.ReadFromJsonAsync<TaxExtensionTicketDto>())!;

        using var plugin = _h.Factory.CreateClient();
        var exchangeResponse = await plugin.PostAsJsonAsync(
            "/TaxExtension/session/exchange", new { ticket = ticket.Ticket, extensionId = "ext-credit-grade" });
        exchangeResponse.EnsureSuccessStatusCode();
        var session = (await exchangeResponse.Content.ReadFromJsonAsync<TaxExtensionTokenDto>())!;

        const string path = "/TaxExtension/tax-credit-grade";

        var mismatch = await plugin.PostAsJsonAsync(path, new
        {
            token = session.Token,
            taxpayerNumber = "000000000000000002",
            taxCreditGrade = "A",
        });
        mismatch.EnsureSuccessStatusCode();
        var mismatchAck = (await mismatch.Content.ReadFromJsonAsync<TaxExtensionCreditGradeAckDto>())!;
        Assert.False(mismatchAck.Saved);
        using (var db = _h.NewContext())
        {
            Assert.Null(db.AccountSets.Single(item => item.Id == accountSetId).TaxCreditGrade);
        }

        var saved = await plugin.PostAsJsonAsync(path, new
        {
            token = session.Token,
            taxpayerNumber = TaxpayerNumber.ToLowerInvariant(),
            taxCreditGrade = " b ",
        });
        saved.EnsureSuccessStatusCode();
        var savedAck = (await saved.Content.ReadFromJsonAsync<TaxExtensionCreditGradeAckDto>())!;
        Assert.True(savedAck.Saved);
        Assert.Equal("B", savedAck.TaxCreditGrade);
        using (var db = _h.NewContext())
        {
            Assert.Equal("B", db.AccountSets.Single(item => item.Id == accountSetId).TaxCreditGrade);
        }

        var invalid = await plugin.PostAsJsonAsync(path, new
        {
            token = session.Token,
            taxpayerNumber = TaxpayerNumber,
            taxCreditGrade = "E",
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var unauthorized = await plugin.PostAsJsonAsync(path, new
        {
            token = "invalid-token",
            taxpayerNumber = TaxpayerNumber,
            taxCreditGrade = "A",
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
    }
}
