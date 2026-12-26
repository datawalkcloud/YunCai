using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 建账预置测试：科目清单已经由代码里的硬编码表改为 <c>preset_accounts</c> 表
/// （数据随迁移写入，来源是 <see cref="PresetChart"/>），因此这里同时锁两件事：
/// 一是表里的清单与代码清单一致、层级完整；二是建账按账套准则各取各的清单。
/// </summary>
public sealed class AccountPresetSeederTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountRepository _accounts;
    private readonly PresetAccountRepository _presets;

    public AccountPresetSeederTests()
    {
        _accounts = new AccountRepository(_db.Context);
        _presets = new PresetAccountRepository(_db.Context);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task PresetTable_HasEveryChartInCodeList()
    {
        var enterprise = await _presets.GetByStandardAsync(AccountingStandard.Enterprise);
        var small = await _presets.GetByStandardAsync(AccountingStandard.SmallBusiness);
        var standard2006 = await _presets.GetByStandardAsync(AccountingStandard.NewEnterprise2006);
        var current = await _presets.GetByStandardAsync(AccountingStandard.EnterpriseCurrent);
        var nonProfit = await _presets.GetByStandardAsync(AccountingStandard.NonProfit);
        var nonProfit2024 = await _presets.GetByStandardAsync(AccountingStandard.NonProfit2024);

        Assert.Equal(PresetChart.Enterprise.Count, enterprise.Count);
        Assert.Equal(PresetChart.SmallBusiness.Count, small.Count);
        Assert.Equal(PresetChart.NewEnterprise2006.Count, standard2006.Count);
        Assert.Equal(PresetChart.Current.Count, current.Count);
        Assert.Equal(PresetChart.NonProfit.Count, nonProfit.Count);
        Assert.Equal(PresetChart.NonProfit2024.Count, nonProfit2024.Count);
        Assert.Equal(257, enterprise.Count);
        Assert.Equal(210, small.Count);
        Assert.Equal(275, standard2006.Count);
        Assert.Equal(311, current.Count);
        Assert.Equal(84, nonProfit.Count);
        Assert.Equal(92, nonProfit2024.Count);

        // 顺序号即清单原序，上级必须先于下级出现，建树时才不会退化成顶级科目。
        foreach (var rows in new[] { enterprise, small, standard2006, current, nonProfit, nonProfit2024 })
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (row.ParentCode is { Length: > 0 })
                {
                    Assert.True(seen.Contains(row.ParentCode), $"上级「{row.ParentCode}」排在「{row.Code}」之后");
                }

                seen.Add(row.Code);
            }
        }
    }

    [Fact]
    public async Task PresetTable_SmallBusinessCoversOfficialFirstLevelAccounts()
    {
        var small = await _presets.GetByStandardAsync(AccountingStandard.SmallBusiness);

        // 财会〔2011〕17 号附录的一级科目必须齐全（5403 用现行名「税金及附加」）。
        var topLevel = small.Where(p => p.ParentCode is null).Select(p => p.Code).ToList();
        Assert.Contains("1001", topLevel);
        Assert.Contains("2221", topLevel);
        Assert.Contains("3103", topLevel);
        Assert.Contains("5801", topLevel);
        Assert.Equal(topLevel.Count, topLevel.Distinct().Count());
        Assert.All(topLevel, code => Assert.Equal(4, code.Length));
    }

    [Fact]
    public async Task Seed_EnterpriseAccountSet_CreatesEnterpriseChart()
    {
        // 企业准则预置清单是 4-3-2 九位体系，账套方案须与其一致，编码才不会被逐段压缩。
        var accountSet = _db.AddAccountSet("企业账套", "4-3-2-2", standard: AccountingStandard.Enterprise);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(257, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(257, all.Count);
        Assert.All(all, account => Assert.True(account.IsPreset));

        var cash = all.Single(a => a.Code == "1001");
        Assert.Equal("库存现金", cash.Name);
        Assert.Equal(AccountCategory.Asset, cash.Category);
        Assert.Equal(BalanceDirection.Debit, cash.Direction);
        Assert.Equal(1, cash.Level);
        Assert.Null(cash.ParentId);

        // 三级编码的上级是二级编码，不能因为编码长度就挂到一级下面。
        var provision = all.Single(a => a.Code == "1231001");
        var parent = all.Single(a => a.Code == "1231");
        Assert.Equal(parent.Id, provision.ParentId);
        Assert.Equal(2, provision.Level);
        Assert.False(parent.IsLeaf);
    }

    [Fact]
    public async Task Seed_SmallBusinessAccountSet_CreatesSmallBusinessChart()
    {
        // 回归：旧实现只给企业准则账套预置，小企业账套建出来是空科目表。
        var accountSet = _db.AddAccountSet("小企业账套", "4-2-2", standard: AccountingStandard.SmallBusiness);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(210, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(210, all.Count);

        // 小企业准则的损益在 5xxx、成本在 4xxx，与 2007 企业准则的首位含义相反。
        var income = all.Single(a => a.Code == "5001");
        Assert.Equal("主营业务收入", income.Name);
        Assert.Equal(AccountCategory.ProfitAndLoss, income.Category);
        Assert.Equal(BalanceDirection.Credit, income.Direction);

        var production = all.Single(a => a.Code == "4001");
        Assert.Equal("生产成本", production.Name);
        Assert.Equal(AccountCategory.Cost, production.Category);

        // 企业准则独有的编码不应出现在小企业科目表里。
        Assert.Null(all.SingleOrDefault(a => a.Code == "6602"));
    }

    [Fact]
    public async Task Seed_SmallBusiness_KeepsThreeLevelVatDetail()
    {
        var accountSet = _db.AddAccountSet("小企业账套", "4-2-2", standard: AccountingStandard.SmallBusiness);

        await AccountPresetSeeder.SeedAsync(accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);

        // 2221 应交税费 → 222101 应交增值税 → 22210101 进项税额：三级明细挂在二级下，不平铺到一级。
        var vat = all.Single(a => a.Code == "2221");
        var output = all.Single(a => a.Code == "222101");
        var input = all.Single(a => a.Code == "22210101");
        Assert.Equal(1, vat.Level);
        Assert.Equal(vat.Id, output.ParentId);
        Assert.Equal(output.Id, input.ParentId);
        Assert.Equal(3, input.Level);
        Assert.Equal("进项税额", input.Name);
        Assert.Equal(AccountCategory.Liability, input.Category); // 明细类别继承上级
    }

    [Fact]
    public async Task Seed_NewEnterprise2006AccountSet_CreatesNewStandardChart()
    {
        // 新会计准则（2006年颁）是另一套编码：权益 4xxx、成本 5xxx、损益 6xxx，
        // 与企业会计准则预置表（沿用 2001 版编码：权益 3xxx、成本 4xxx）不能混用。
        var accountSet = _db.AddAccountSet("新准则账套", standard: AccountingStandard.NewEnterprise2006);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(275, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(275, all.Count);

        var capital = all.Single(a => a.Code == "4001");
        Assert.Equal("实收资本", capital.Name);
        Assert.Equal(AccountCategory.Equity, capital.Category);
        Assert.Equal(BalanceDirection.Credit, capital.Direction);

        var production = all.Single(a => a.Code == "5001");
        Assert.Equal("生产成本", production.Name);
        Assert.Equal(AccountCategory.Cost, production.Category);

        var income = all.Single(a => a.Code == "6001");
        Assert.Equal("主营业务收入", income.Name);
        Assert.Equal(AccountCategory.ProfitAndLoss, income.Category);
        Assert.Equal(BalanceDirection.Credit, income.Direction);

        // 共同类（衍生工具/套期工具/被套期项目）本系统没有对应类别，按借方余额归入资产。
        var derivative = all.Single(a => a.Code == "3101");
        Assert.Equal("衍生工具", derivative.Name);
        Assert.Equal(AccountCategory.Asset, derivative.Category);
        Assert.Equal(BalanceDirection.Debit, derivative.Direction);

        // 生物资产三分类：生产性(1621/1622)原有，消耗性(1421)与公益性(1623)补齐。
        var consumable = all.Single(a => a.Code == "1421");
        Assert.Equal("消耗性生物资产", consumable.Name);
        Assert.Equal(AccountCategory.Asset, consumable.Category);
        Assert.Equal(BalanceDirection.Debit, consumable.Direction);
        var publicWelfare = all.Single(a => a.Code == "1623");
        Assert.Equal("公益性生物资产", publicWelfare.Name);
        Assert.Equal(AccountCategory.Asset, publicWelfare.Category);
        // 原错字「受托代湮商品款」已更正。
        Assert.Equal("受托代销商品款", all.Single(a => a.Code == "2314").Name);

        var levels = all.GroupBy(a => a.Level).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(95, levels[1]);
        Assert.Equal(160, levels[2]);
        Assert.Equal(20, levels[3]);
    }

    [Fact]
    public async Task Seed_CurrentEnterpriseAccountSet_CreatesCurrentChart()
    {
        // 现行企业会计准则在 2006 科目体系上补齐新收入、新金融工具、新租赁及 2019 报表格式科目，
        // 编码仍为 4-2-2（权益 4xxx、成本 5xxx、损益 6xxx）。
        var accountSet = _db.AddAccountSet("现行准则账套", standard: AccountingStandard.EnterpriseCurrent);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(311, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(311, all.Count);

        // 新金融工具准则：债权投资、其他债权投资、其他权益工具投资、其他非流动金融资产、应收款项融资。
        Assert.Equal("债权投资", all.Single(a => a.Code == "1501").Name);
        Assert.Equal("债权投资减值准备", all.Single(a => a.Code == "1502").Name);
        Assert.Equal("其他债权投资", all.Single(a => a.Code == "1503").Name);
        Assert.Equal("其他权益工具投资", all.Single(a => a.Code == "1504").Name);
        Assert.Equal("其他非流动金融资产", all.Single(a => a.Code == "1505").Name);
        Assert.Equal("应收款项融资", all.Single(a => a.Code == "1124").Name);

        // 新收入准则：合同资产/合同负债、合同履约成本与合同取得成本、应收退货成本、衍生金融工具。
        var contractAsset = all.Single(a => a.Code == "1125");
        Assert.Equal("合同资产", contractAsset.Name);
        Assert.Equal(AccountCategory.Asset, contractAsset.Category);
        var contractLiability = all.Single(a => a.Code == "2204");
        Assert.Equal("合同负债", contractLiability.Name);
        Assert.Equal(AccountCategory.Liability, contractLiability.Category);
        Assert.Equal("合同履约成本", all.Single(a => a.Code == "1472").Name);
        Assert.Equal("合同取得成本", all.Single(a => a.Code == "1474").Name);
        Assert.Equal("应收退货成本", all.Single(a => a.Code == "1476").Name);
        Assert.Equal("衍生金融资产", all.Single(a => a.Code == "1102").Name);
        Assert.Equal("衍生金融负债", all.Single(a => a.Code == "2102").Name);

        // 新租赁准则：使用权资产及累计折旧/减值、租赁负债。
        Assert.Equal("使用权资产", all.Single(a => a.Code == "1607").Name);
        Assert.Equal("使用权资产累计折旧", all.Single(a => a.Code == "1608").Name);
        Assert.Equal("使用权资产减值准备", all.Single(a => a.Code == "1609").Name);
        var lease = all.Single(a => a.Code == "2703");
        Assert.Equal("租赁负债", lease.Name);
        Assert.Equal(AccountCategory.Liability, lease.Category);

        // 2019 版利润表/资产负债表格式涉及科目：研发费用及明细、其他收益、资产处置损益、信用减值损失、
        // 净敞口套期损益、持有待售资产/负债、其他权益工具、专项储备。
        var rd = all.Single(a => a.Code == "6604");
        Assert.Equal("研发费用", rd.Name);
        Assert.Equal(AccountCategory.ProfitAndLoss, rd.Category);
        var rdStaff = all.Single(a => a.Code == "660401");
        Assert.Equal("人员人工费用", rdStaff.Name);
        Assert.Equal(rd.Id, rdStaff.ParentId);
        Assert.Equal(2, rdStaff.Level);
        Assert.Equal("其他收益", all.Single(a => a.Code == "6117").Name);
        Assert.Equal("资产处置损益", all.Single(a => a.Code == "6115").Name);
        Assert.Equal("净敞口套期损益", all.Single(a => a.Code == "6116").Name);
        Assert.Equal("信用减值损失", all.Single(a => a.Code == "6702").Name);
        Assert.Equal("持有待售资产", all.Single(a => a.Code == "1481").Name);
        Assert.Equal("持有待售负债", all.Single(a => a.Code == "2245").Name);
        Assert.Equal("其他权益工具", all.Single(a => a.Code == "4004").Name);
        Assert.Equal("专项储备", all.Single(a => a.Code == "4005").Name);
        Assert.Equal("所得税费用", all.Single(a => a.Code == "6801").Name);

        // 原 2006 版遗留的「持有至到期投资 / 可供出售金融资产」已按新金融工具准则拆分为新科目。
        Assert.DoesNotContain(all, a => a.Name.Contains("持有至到期"));
        Assert.DoesNotContain(all, a => a.Name.Contains("可供出售"));
    }

    [Fact]
    public async Task Seed_NonProfitAccountSet_CreatesNonProfitChart()
    {
        // 民非制度：净资产 3xxx、收入 4xxx、费用 5xxx。收入与费用都归损益类，靠余额方向区分借贷。
        var accountSet = _db.AddAccountSet("民非账套", standard: AccountingStandard.NonProfit);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(84, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(84, all.Count);

        var unrestricted = all.Single(a => a.Code == "3101");
        Assert.Equal("非限定性净资产", unrestricted.Name);
        Assert.Equal(AccountCategory.Equity, unrestricted.Category);
        Assert.Equal(BalanceDirection.Credit, unrestricted.Direction);

        var donation = all.Single(a => a.Code == "4101");
        Assert.Equal("捐赠收入", donation.Name);
        Assert.Equal(AccountCategory.ProfitAndLoss, donation.Category);
        Assert.Equal(BalanceDirection.Credit, donation.Direction);

        var cost = all.Single(a => a.Code == "5101");
        Assert.Equal("业务活动成本", cost.Name);
        Assert.Equal(AccountCategory.ProfitAndLoss, cost.Category);
        Assert.Equal(BalanceDirection.Debit, cost.Direction);

        var levels = all.GroupBy(a => a.Level).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new[] { 1, 2 }, levels.Keys.OrderBy(k => k));
        Assert.Equal(48, levels[1]);
        Assert.Equal(36, levels[2]);
    }

    [Fact]
    public async Task Seed_NonProfit2024AccountSet_CreatesCurrentChart()
    {
        // 财会〔2024〕25 号：56 个一级科目；费用编码整体后移，新增净资产调整/总部拨款/税金及附加等科目。
        var accountSet = _db.AddAccountSet("民非2024账套", standard: AccountingStandard.NonProfit2024);

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(92, created);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(92, all.Count);
        Assert.Equal(56, all.Count(a => a.Level == 1));

        // 新旧制度编码冲突：同一编码名称不同，必须按 2024 口径建账。
        Assert.Equal("应付职工薪酬", all.Single(a => a.Code == "2204").Name);
        Assert.Equal("应交税费", all.Single(a => a.Code == "2206").Name);
        Assert.Equal("管理费用", all.Single(a => a.Code == "5301").Name);
        Assert.Equal("筹资费用", all.Single(a => a.Code == "5401").Name);
        Assert.Equal("税金及附加", all.Single(a => a.Code == "5201").Name);
        Assert.Equal("其他费用", all.Single(a => a.Code == "5901").Name);
        Assert.Equal("长期待摊费用", all.Single(a => a.Code == "1701").Name);
        Assert.Equal("受托代理资产", all.Single(a => a.Code == "1801").Name);
        Assert.Equal("预计负债", all.Single(a => a.Code == "2503").Name);
        Assert.Equal("文物资源", all.Single(a => a.Code == "1506").Name);

        // 2024 新增科目。
        Assert.Equal("以前年度净资产调整", all.Single(a => a.Code == "3201").Name);
        Assert.Equal("总部拨款收入", all.Single(a => a.Code == "4701").Name);
        Assert.Equal("资产减值损失", all.Single(a => a.Code == "5501").Name);
        Assert.Equal("所得税费用", all.Single(a => a.Code == "5601").Name);
        Assert.Equal("其他长期投资", all.Single(a => a.Code == "1403").Name);
        Assert.Equal("累计摊销", all.Single(a => a.Code == "1602").Name);

        // 2004 独有编码在新账套不复存在。
        Assert.DoesNotContain(all, a => a.Code == "2401"); // 2004 预计负债
        Assert.DoesNotContain(all, a => a.Name.Contains("文物文化资产"));
    }

    [Fact]
    public async Task Seed_StandardWithoutChart_SeedsNothing()
    {
        // 库里出现没有预置清单的准则取值（历史数据或脏数据）时，预置必须安静地什么都不做。
        var accountSetId = Guid.NewGuid();

        var created = await AccountPresetSeeder.SeedAsync(
            accountSetId, (AccountingStandard)99, "4-2-2", _presets, _accounts);

        Assert.Equal(0, created);
        Assert.Empty(await _accounts.GetAllAsync(accountSetId));
    }

    [Fact]
    public async Task Seed_AccountSetWithExistingAccounts_IsNoOp()
    {
        var accountSet = _db.AddAccountSet("已建账账套", standard: AccountingStandard.SmallBusiness);
        _db.AddAccount(accountSet, "1001", "库存现金");

        var created = await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);

        Assert.Equal(0, created);
        Assert.Single(await _accounts.GetAllAsync(accountSet.Id));
    }

    [Fact]
    public async Task AddMissing_AfterStandardSwitch_AddsOnlyMissingPresetAccounts()
    {
        var accountSet = _db.AddAccountSet("切换准则账套", "4-3-2-2", standard: AccountingStandard.NewEnterprise2006);
        await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);
        _db.DetachAll();

        var before = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(275, before.Count);
        var cashIdBefore = before.Single(a => a.Code == "1001").Id;

        var created = await AccountPresetSeeder.AddMissingAsync(
            accountSet.Id, AccountingStandard.EnterpriseCurrent, accountSet.AccountCodingScheme, _presets, _accounts);
        _db.DetachAll();

        Assert.True(created > 0);
        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(311, all.Count);
        Assert.Equal(cashIdBefore, all.Single(a => a.Code == "1001").Id);

        // 2019 版新增的一级科目要补上。
        var contractAsset = all.Single(a => a.Code == "1125");
        Assert.Equal("合同资产", contractAsset.Name);
        Assert.Equal(AccountCategory.Asset, contractAsset.Category);
        Assert.Equal(BalanceDirection.Debit, contractAsset.Direction);
        Assert.Equal(1, contractAsset.Level);
        Assert.Null(contractAsset.ParentId);
        Assert.True(contractAsset.IsPreset);

        // 挂在已有上级下的新增明细科目，编码按账套编码方案对齐后挂到该上级下。
        var creditParent = all.Single(a => a.Code == "1503");
        var addedChild = all.Single(a => a.Name == "投资成本" && a.ParentId == creditParent.Id);
        Assert.Equal("1503001", addedChild.Code);
        Assert.Equal(2, addedChild.Level);
        Assert.False(creditParent.IsLeaf);

        // 再次切换/补齐是幂等的。
        _db.DetachAll();
        Assert.Equal(0, await AccountPresetSeeder.AddMissingAsync(
            accountSet.Id, AccountingStandard.EnterpriseCurrent, accountSet.AccountCodingScheme, _presets, _accounts));
    }

    [Fact]
    public async Task Seed_PersistsAcrossDbContext_SoAccountsApiCanReadImmediately()
    {
        var accountSet = _db.AddAccountSet("企业账套", standard: AccountingStandard.Enterprise);

        await AccountPresetSeeder.SeedAsync(accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme, _presets, _accounts);
        _db.DetachAll();

        // 层级关系靠父子导航属性建立，落库后必须能从库里读回完整的树。
        var levels = await _db.Context.Accounts
            .Where(a => a.AccountSetId == accountSet.Id)
            .GroupBy(a => a.Level)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        Assert.Equal(new[] { 1, 2, 3 }, levels.Keys.OrderBy(k => k));
        Assert.Equal(159, levels[1]);
        Assert.Equal(88, levels[2]);
        Assert.Equal(10, levels[3]);
    }
}
