using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 导出/打印的装订顺序回归（对应「列表默认改降序」的调整）：
/// 无论查询按何种方向排序，凭证导出必须锁定「日期→字号→凭证号」升序，
/// 保证降序查看凭证时导出的明细仍是正序可装订。
/// </summary>
public sealed class VoucherBindingOrderTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly Guid _accountSetId;
    private readonly Guid _cash;
    private readonly VoucherService _service;

    public VoucherBindingOrderTests()
    {
        var accountSet = _db.AddAccountSet("测试账套");
        _accountSetId = accountSet.Id;
        _cash = _db.AddAccount(accountSet, "1001", "库存现金").Id;

        _service = new VoucherService(
            new AccountSetRepository(_db.Context),
            new AccountRepository(_db.Context),
            new AssistItemRepository(_db.Context),
            new VoucherRepository(_db.Context),
            new AccountAssistGuard());
    }

    public void Dispose() => _db.Dispose();

    /// <summary>绕过服务直接落一张单分录凭证，日期/字号/号可自由构造。</summary>
    private void Seed(string word, int number, DateOnly date)
    {
        var voucher = Voucher.Create(_accountSetId, word, number, date, "制单人");
        voucher.AddEntry("种子分录", _cash, 100m, 0m);
        _db.Context.Vouchers.Add(voucher);
        _db.Context.SaveChanges();
    }

    /// <summary>导出行的首次出现顺序（按凭证聚合），用于核对装订顺序。</summary>
    private static List<string> FirstSeenOrder(IReadOnlyList<VoucherExportRow> rows)
    {
        var seen = new List<string>();
        foreach (var r in rows)
        {
            var key = $"{r.Date:yyyy-MM-dd}|{r.VoucherNo}";
            if (!seen.Contains(key)) seen.Add(key);
        }

        return seen;
    }

    [Fact]
    public async Task Export_LocksAscendingBindingOrder_EvenWhenQuerySortsDescending()
    {
        // 故意按 3→1→2 号、跨月乱序插入，验证导出结果与插入顺序、查询排序方向都无关。
        Seed("记", 3, new DateOnly(2026, 3, 5));
        Seed("记", 1, new DateOnly(2026, 1, 10));
        Seed("记", 2, new DateOnly(2026, 2, 20));

        var rows = await _service.ExportRowsAsync(_accountSetId, new VoucherQuery { SortBy = "date", SortDesc = true }, null);

        Assert.Equal(
            ["2026-01-10|记-1", "2026-02-20|记-2", "2026-03-05|记-3"],
            FirstSeenOrder(rows));
    }

    [Fact]
    public async Task Export_ByNumberDescendingQuery_StillAscendingByDate()
    {
        Seed("记", 2, new DateOnly(2026, 2, 20));
        Seed("记", 1, new DateOnly(2026, 1, 10));

        var rows = await _service.ExportRowsAsync(_accountSetId, new VoucherQuery { SortBy = "number", SortDesc = true }, null);

        Assert.Equal(["2026-01-10|记-1", "2026-02-20|记-2"], FirstSeenOrder(rows));
    }
}
