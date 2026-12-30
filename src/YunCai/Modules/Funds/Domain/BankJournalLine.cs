namespace YunCai.Modules.Funds.Domain;

/// <summary>经应用服务验证、待登记的银行流水。</summary>
public sealed record BankJournalLine(DateOnly Date, string Summary, decimal Income, decimal Expense,
    string? Category, string? Counterparty, string? Remark, string Serial, string Key);
