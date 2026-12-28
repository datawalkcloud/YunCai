using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>总账期初/发生额的一行聚合结果（按末级科目 + 完整辅助组合）。</summary>
    public sealed record FaLedgerBalanceRow(
        Guid AccountId,
        string AssistKey,
        string AssistLabels,
        decimal OpeningNet,
        decimal PostedDebit,
        decimal PostedCredit,
        decimal TrialDebit,
        decimal TrialCredit);

    /// <summary>待写入的科目期初目标余额（方向已折算为借减贷净额）。</summary>
    public sealed record FaTargetOpeningBalance(
        Guid AccountId,
        string AssistKey,
        decimal NetAmount,
        string AccountLabel,
        string AssistLabels,
        IReadOnlyDictionary<string, decimal>? AssistAmounts = null);

    /// <summary>全账套期初试算结果。</summary>
    public sealed record FaTrialBalance(decimal DebitTotal, decimal CreditTotal, decimal Difference)
    {
        public bool IsBalanced => Difference == 0m;
    }

    /// <summary>受限写入的结果：已写入科目清单与写入后的全账套试算。</summary>
    public sealed record FaApplyOpeningResult(IReadOnlyList<string> Applied, FaTrialBalance Trial);

    /// <summary>
    /// 资产域与总账 / 凭证 / 账套之间的跨模块只读与受限写入契约。
    /// 由 FixedAssets.Infrastructure 实现，Program.cs 注册；跨模块不直接引用 Application。
    /// </summary>
    public interface IAssetV2LedgerPort
    {
        /// <summary>按账簿口径取截至 P 月初的总账余额与全账套试算，聚合下推数据库。</summary>
        Task<IReadOnlyList<FaLedgerBalanceRow>> GetOpeningSnapshotAsync(
            Guid accountSetId, int startPeriod, int asOfPeriod, CancellationToken cancellationToken = default);

        /// <summary>
        /// 取全账套末级科目的试算平衡（含建议余额代入模拟）。
        /// proposals 中的 NetAmount 为借减贷净额；代入后仍叠加已过账发生额。
        /// </summary>
        Task<FaTrialBalance> SimulateTrialBalanceAsync(
            Guid accountSetId, IReadOnlyList<FaTargetOpeningBalance> proposals, CancellationToken cancellationToken = default);

        /// <summary>
        /// 受限写入空白末级科目期初：仅写入目标集合，不覆盖已有数据；
        /// 写入前按内存中「写入后」的余额重算全账套试算，不平整批拒绝，不留下脏状态。
        /// </summary>
        Task<FaApplyOpeningResult> ApplyBlankOpeningBalancesAsync(
            Guid accountSetId, IReadOnlyList<FaTargetOpeningBalance> targets, CancellationToken cancellationToken = default);

        /// <summary>结束建账阶段，持久关闭资产端反写科目期初的资格。</summary>
        Task CloseOpeningWriteEligibilityAsync(Guid accountSetId, CancellationToken cancellationToken = default);
    }

    /// <summary>凭证写入与反向操作的跨模块契约，由基础设施基于凭证领域实现。</summary>
    public interface IAssetV2VoucherPort
    {
        /// <summary>在当前事务内按过账口径创建一张凭证，返回凭证编号与标识。</summary>
        Task<(Guid VoucherId, string VoucherRef)> PostVoucherAsync(
            Guid accountSetId, int period, DateOnly date, string word, string summary,
            IReadOnlyList<FaVoucherLine> lines, Guid? sourceProtectionId, CancellationToken cancellationToken = default);

        /// <summary>校验来源保护并反过账 + 删除自动凭证（仅在权限与状态允许时）。</summary>
        Task ReverseAutoVoucherAsync(Guid accountSetId, Guid voucherId, CancellationToken cancellationToken = default);
    }

    /// <summary>凭证分录请求行。</summary>
    public sealed record FaVoucherLine(
        Guid AccountId,
        bool IsDebit,
        decimal Amount,
        string Summary,
        IReadOnlyList<(Guid ItemId, int AssistType)> Assists);

    /// <summary>期末结账/反结账与凭证受控写入的期间保护契约，由 Closing 实现。</summary>
    public interface IAssetPeriodGuard
    {
        /// <summary>校验账套期间可写（资产封存先于总账结转与结账）。</summary>
        Task EnsurePeriodWritableAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default);
    }
}
