using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>重新初始化仓储实现：批量清空账套业务数据（ExecuteDelete 直删）。</summary>
    public class ReinitRepository : IReinitRepository
    {
        private readonly AppDbContext _context;

        public ReinitRepository(AppDbContext context)
        {
            _context = context;
        }

        /// <summary>清空账套全部业务数据。科目：删除非预置科目（预置科目保留但清零期初余额 / 数量 / 累计），辅助期初明细行整表清空。</summary>
        public async Task<IReadOnlyDictionary<string, int>> WipeBusinessDataAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var wiped = new Dictionary<string, int>();

            wiped["凭证"] = await _context.Vouchers.Where(v => v.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["日记账"] = await _context.Journals.Where(j => j.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["转账"] = await _context.Transfers.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["票据"] = await _context.Bills.Where(b => b.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["税务同步记录"] = await _context.TaxBrowserSnapshots.Where(s => s.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["发票"] = await _context.Invoices.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["工资单"] = await _context.SalaryBills.Where(b => b.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["员工"] = await _context.Employees.Where(e => e.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["五险一金"] = await _context.InsuranceItems.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            // 资产 v2：按反向依赖清除全部新表，避免组合外键与唯一约束产生孤儿。
            wiped["资产v2命令回执"] = await DeleteFaAsync<FaCommand>(accountSetId, cancellationToken);
            wiped["资产v2正式期初"] = await DeleteFaAsync<FaOpening>(accountSetId, cancellationToken);
            wiped["资产v2期初余额"] = await DeleteFaAsync<FaOpeningBalance>(accountSetId, cancellationToken);
            wiped["资产v2期初批次"] = await DeleteFaAsync<FaOpeningBatch>(accountSetId, cancellationToken);
            wiped["资产v2凭证来源行"] = await DeleteFaAsync<FaPostingLine>(accountSetId, cancellationToken);
            wiped["资产v2凭证关联"] = await DeleteFaAsync<FaPosting>(accountSetId, cancellationToken);
            wiped["资产v2流水"] = await DeleteFaAsync<FaMovement>(accountSetId, cancellationToken);
            wiped["资产v2分摊"] = await DeleteFaAsync<FaExpense>(accountSetId, cancellationToken);
            wiped["资产v2月结存"] = await DeleteFaAsync<FaMonth>(accountSetId, cancellationToken);
            wiped["资产v2计提批次"] = await DeleteFaAsync<FaRun>(accountSetId, cancellationToken);
            wiped["资产v2期间"] = await DeleteFaAsync<FaPeriod>(accountSetId, cancellationToken);
            wiped["资产v2工作量"] = await DeleteFaAsync<FaWorkload>(accountSetId, cancellationToken);
            wiped["资产v2单据行"] = await DeleteFaAsync<FaDocumentLine>(accountSetId, cancellationToken);
            wiped["资产v2单据"] = await DeleteFaAsync<FaDocument>(accountSetId, cancellationToken);
            wiped["资产v2凭证模板"] = await DeleteFaAsync<FaRule>(accountSetId, cancellationToken);
            wiped["资产v2分配"] = await DeleteFaAsync<FaAllocation>(accountSetId, cancellationToken);
            wiped["资产v2版本"] = await DeleteFaAsync<FaVersion>(accountSetId, cancellationToken);
            wiped["资产v2账簿"] = await DeleteFaAsync<FaBook>(accountSetId, cancellationToken);

            wiped["盘点明细"] = await _context.AssetInventoryLines.Where(l => l.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["资产盘点"] = await _context.AssetInventories.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["资产变动单"] = await _context.FixedAssetChangeOrders.Where(o => o.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["资产变动"] = await _context.FixedAssetChanges.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["资产"] = await _context.FixedAssets.Where(a => a.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["资产类别"] = await _context.FixedAssetCategories.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["电子档案"] = await _context.ArchiveItems.Where(a => a.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["凭证模板"] = await _context.VoucherTemplates.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["期末结转模板"] = await _context.ClosingTemplates.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["收支类别"] = await _context.EntryCategories.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            wiped["辅助核算档案"] = await _context.AssistItems.Where(a => a.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);

            // 辅助核算期初明细行随业务数据一并清空（科目行本身由下面的删除 / 清零处理）。
            wiped["辅助期初明细"] = await _context.Set<AccountOpeningAssistLine>()
                .Where(l => l.AccountSetId == accountSetId)
                .ExecuteDeleteAsync(cancellationToken);

            // 科目：预置科目保留并清零期初余额；非预置（新增）科目删除。
            var accounts = await _context.Accounts
                .Where(a => a.AccountSetId == accountSetId)
                .ToListAsync(cancellationToken);
            var presetIds = accounts.Where(a => a.IsPreset).Select(a => a.Id).ToList();
            wiped["非预置科目"] = await _context.Accounts
                .Where(a => a.AccountSetId == accountSetId && !a.IsPreset)
                .ExecuteDeleteAsync(cancellationToken);
            await _context.Set<AccountCurrency>().Where(c => presetIds.Contains(c.AccountId))
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ForeignAmount, 0m)
                    .SetProperty(c => c.ExchangeRate, 0m).SetProperty(c => c.ConvertType, 0), cancellationToken);
            // 保留科目设置，清空期初金额、数量和累计。
            await _context.Accounts
                .Where(a => a.AccountSetId == accountSetId && presetIds.Contains(a.Id))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.OpeningBalance, 0m)
                    .SetProperty(a => a.OpeningQuantity, 0m)
                    .SetProperty(a => a.OpeningDebitAccum, (decimal?)null)
                    .SetProperty(a => a.OpeningCreditAccum, (decimal?)null), cancellationToken);

            return wiped;
        }

        public async Task ResetPeriodsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await _context.AccountSets
                .Where(s => s.Id == accountSetId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.CarriedPeriod, 0)
                    .SetProperty(a => a.ClosedPeriod, 0)
                    .SetProperty(a => a.OpeningWriteClosedAt, (DateTime?)null), cancellationToken);
        }

        /// <summary>
        /// 级联删除账套。账套下各表外键多为 Restrict，必须按「引用方 → 被引用方」顺序删除；
        /// 分录、附件、模板行等子表由数据库级联，这里只删聚合根。整个过程在同一事务内完成。
        /// </summary>
        public async Task DeleteAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            // 资产 v2 表对账套与凭证均为 Restrict，先于凭证按反向依赖清除。
            await DeleteFaAsync<FaCommand>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaOpening>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaOpeningBalance>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaOpeningBatch>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaPostingLine>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaPosting>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaMovement>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaExpense>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaMonth>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaRun>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaPeriod>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaWorkload>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaDocumentLine>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaDocument>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaRule>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaAllocation>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaVersion>(accountSetId, cancellationToken);
            await DeleteFaAsync<FaBook>(accountSetId, cancellationToken);

            // 凭证会级联删除分录、分录辅助核算与附件；分录辅助核算删掉后辅助档案才能删除。
            await _context.Vouchers.Where(v => v.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.Journals.Where(j => j.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.Transfers.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.Bills.Where(b => b.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.TaxBrowserSnapshots.Where(s => s.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.Invoices.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.ExpenseBills.Where(b => b.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.SalaryBills.Where(b => b.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.Employees.Where(e => e.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.InsuranceItems.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.SalaryVoucherSettings.Where(s => s.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.AssetInventoryLines.Where(l => l.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.AssetInventories.Where(i => i.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.FixedAssetChangeOrders.Where(o => o.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.FixedAssetChanges.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.FixedAssets.Where(a => a.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.FixedAssetCategories.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.FixedAssetVoucherSettings.Where(s => s.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.ArchiveItems.Where(a => a.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.VoucherTemplates.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.ClosingTemplates.Where(t => t.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.EntryCategories.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.CustomReports.Where(r => r.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.OperationLogs.Where(l => l.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);

            // 辅助档案与科目都是自引用树，RESTRICT 不允许一条语句同时删父子，按层级自下而上。
            var assistLevels = await _context.AssistItems
                .Where(a => a.AccountSetId == accountSetId)
                .Select(a => a.Level)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (var level in assistLevels.OrderByDescending(l => l))
            {
                await _context.AssistItems
                    .Where(a => a.AccountSetId == accountSetId && a.Level == level)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            var accountLevels = await _context.Accounts
                .Where(a => a.AccountSetId == accountSetId)
                .Select(a => a.Level)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (var level in accountLevels.OrderByDescending(l => l))
            {
                await _context.Accounts
                    .Where(a => a.AccountSetId == accountSetId && a.Level == level)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            await _context.Currencies.Where(c => c.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.VoucherWords.Where(w => w.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.AccountSetMembers.Where(m => m.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
            await _context.AccountSets.Where(s => s.Id == accountSetId).ExecuteDeleteAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        private async Task<int> DeleteFaAsync<T>(Guid accountSetId, CancellationToken cancellationToken) where T : FaEntity
            => await _context.Set<T>().Where(e => e.AccountSetId == accountSetId).ExecuteDeleteAsync(cancellationToken);
    }
}
