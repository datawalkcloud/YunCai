namespace YunCai.Modules.Inights.Domain
{
    /// <summary>用户行投影（仅取运营报表需要的列，时间为 UTC）。</summary>
    public sealed record UserRow(string Id, DateTime CreatedAt, DateTime? LastLoginAt, bool IsActive);

    /// <summary>账套行投影（含结构与健康度所需字段）。</summary>
    public sealed record TenantRow(
        Guid Id, string Name, DateTime CreatedAt,
        int Standard, int TaxpayerType, string? TaxRegion,
        int ClosedPeriod, int StartYear, int StartMonth);

    /// <summary>操作日志行投影（跨账套，用于活跃度与功能热度）。</summary>
    public sealed record OperationRow(DateTime Time, string UserId, Guid AccountSetId, string Module);

    /// <summary>账套成员数行投影。</summary>
    public sealed record TenantMemberCountRow(Guid AccountSetId, int Members);

    /// <summary>凭证行投影（仅取录入量趋势所需列，Date 为凭证业务日期）。</summary>
    public sealed record VoucherRow(Guid AccountSetId, DateOnly Date);

    /// <summary>账套创建者行投影（已绑定登录账号的 owner 成员）。</summary>
    public sealed record OwnerRow(string UserId, Guid AccountSetId);

    /// <summary>工单行投影。</summary>
    public sealed record TicketRow(DateTime CreatedAt, int Status);

    /// <summary>登录审计事件投影（严格登录口径）。</summary>
    public sealed record LoginLogRow(DateTime Time, string UserId);
}
