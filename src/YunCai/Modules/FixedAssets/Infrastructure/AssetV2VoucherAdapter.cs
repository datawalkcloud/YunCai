using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>资产 v2 凭证写入适配：在当前工作单元内使用凭证领域创建并过账，保持自动凭证来源保护。</summary>
    public sealed class AssetV2VoucherAdapter : IAssetV2VoucherPort
    {
        private readonly AppDbContext _db;

        public AssetV2VoucherAdapter(AppDbContext db) => _db = db;

        public async Task<(Guid VoucherId, string VoucherRef)> PostVoucherAsync(
            Guid accountSetId, int period, DateOnly date, string word, string summary,
            IReadOnlyList<FaVoucherLine> lines, Guid? sourceProtectionId, CancellationToken cancellationToken = default)
        {
            if (lines.Count == 0)
            {
                throw new InvalidOperationException("凭证没有分录，不能生成。");
            }

            var debit = lines.Where(l => l.IsDebit).Sum(l => l.Amount);
            var credit = lines.Where(l => !l.IsDebit).Sum(l => l.Amount);
            if (debit != credit || debit == 0m)
            {
                throw new InvalidOperationException($"凭证借贷不平衡（借 {debit:0.00} / 贷 {credit:0.00}）。");
            }

            if (sourceProtectionId.HasValue)
            {
                var linked = await _db.FaPostings
                    .AnyAsync(p => p.AccountSetId == accountSetId && p.VoucherId == sourceProtectionId && p.Status == FaPostingStatus.Active, cancellationToken);
                if (linked)
                {
                    throw new InvalidOperationException("该凭证已关联资产来源，禁止重复制证。");
                }
            }

            var nextNumber = (await _db.Vouchers
                .Where(v => v.AccountSetId == accountSetId && v.Word == word)
                .Select(v => (int?)v.Number)
                .MaxAsync(cancellationToken) ?? 0) + 1;

            var voucher = Voucher.Create(accountSetId, word, nextNumber, date, "资产系统");
            foreach (var line in lines)
            {
                voucher.AddEntry(
                    string.IsNullOrWhiteSpace(line.Summary) ? summary : line.Summary,
                    line.AccountId,
                    line.IsDebit ? line.Amount : 0m,
                    line.IsDebit ? 0m : line.Amount,
                    line.Assists.Select(a => new AssistRef((AssistType)a.AssistType, a.ItemId)).ToList());
            }

            voucher.Post();
            await _db.Vouchers.AddAsync(voucher, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            return (voucher.Id, $"{voucher.Word}-{voucher.Number:D4}");
        }

        public async Task ReverseAutoVoucherAsync(Guid accountSetId, Guid voucherId, CancellationToken cancellationToken = default)
        {
            var voucher = await _db.Vouchers
                .FirstOrDefaultAsync(v => v.Id == voucherId && v.AccountSetId == accountSetId, cancellationToken)
                ?? throw new InvalidOperationException("当前账套内找不到要撤销的自动凭证。");

            var linked = await _db.FaPostings
                .AnyAsync(p => p.AccountSetId == accountSetId && p.VoucherId == voucherId && p.Status == FaPostingStatus.Active, cancellationToken);
            if (!linked)
            {
                throw new InvalidOperationException("只允许撤销资产模块生成的自动凭证，手工凭证请先解除来源关联。");
            }

            voucher.Unpost();
            voucher.SoftDelete(DateTimeOffset.UtcNow);
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
