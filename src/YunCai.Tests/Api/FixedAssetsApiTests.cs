using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 旧版固定资产卡片 HTTP 回归：使用部门多选与折旧费用分摊行经真实路由落库、
/// 按卡片回显，供新增资产抽屉的多选部门 + 自动分摊表对接使用。
/// </summary>
public sealed class FixedAssetsApiTests : IDisposable
{
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task CreateAsset_MultiDepartmentAndExpenseAllocations_PersistsAndReturnsRows()
    {
        var accountSetId = await _h.CreateAccountSetAsync("资产分摊接口");
        var assetAccount = _h.AddRootAccount(accountSetId, "1601", "固定资产", AccountCategory.Asset, BalanceDirection.Debit);
        _h.AddRootAccount(accountSetId, "1602", "累计折旧", AccountCategory.Asset, BalanceDirection.Credit);
        var adminExpense = _h.AddRootAccount(accountSetId, "660201", "管理费用-折旧费", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var opsExpense = _h.AddRootAccount(accountSetId, "660202", "运营成本-折旧费", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);

        Guid deptA, deptB;
        using (var db = _h.NewContext())
        {
            var first = AssistItem.Create(accountSetId, AssistType.Department, "01", "总经办");
            var second = AssistItem.Create(accountSetId, AssistType.Department, "02", "人力资源部");
            db.AssistItems.AddRange(first, second);
            db.SaveChanges();
            deptA = first.Id;
            deptB = second.Id;
        }

        var category = await _h.Client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "fixedassets")}/categories", new
            {
                code = "01", name = "电子设备", method = 1, attr = 1,
                subjectAccountId = assetAccount, months = 12, residualRate = 0m,
            });
        Assert.True(category.IsSuccessStatusCode, await category.Content.ReadAsStringAsync());
        var categoryId = (await category.Content.ReadFromJsonAsync<IdStub>())!.Id;

        var created = await _h.Client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "fixedassets")}/assets", new
            {
                code = "FA-001", categoryId, name = "笔记本电脑", startDate = "2025-11-05", originValue = 12000m,
                deptAssistItemIds = new[] { deptA, deptB },
                expenseAllocations = new object[]
                {
                    new { deptAssistItemId = deptA, percent = 60m, expenseAccountId = adminExpense },
                    new { deptAssistItemId = deptB, percent = 40m, expenseAccountId = opsExpense },
                },
            });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());

        var list = await _h.Client.GetStringAsync($"{ApiHarness.ResourcePath(accountSetId, "fixedassets")}/assets");
        using var doc = JsonDocument.Parse(list);
        var card = doc.RootElement.EnumerateArray().Single(item => item.GetProperty("code").GetString() == "FA-001");
        Assert.Equal("总经办；人力资源部", card.GetProperty("dept").GetString());
        var allocations = card.GetProperty("expenseAllocations").EnumerateArray().ToList();
        Assert.Equal(2, allocations.Count);
        Assert.Equal(60m, allocations[0].GetProperty("percent").GetDecimal());
        Assert.Equal(deptA, allocations[0].GetProperty("deptAssistItemId").GetGuid());
        Assert.Equal(opsExpense, allocations[1].GetProperty("expenseAccountId").GetGuid());
    }

    private sealed record IdStub(Guid Id);
}
