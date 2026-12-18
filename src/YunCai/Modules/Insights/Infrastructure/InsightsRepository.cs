using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Inights.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Inights.Infrastructure;

/// <summary>基于 AppDbContext 的跨租户只读聚合实现。仅取必要列、AsNoTracking，分桶在内存完成。</summary>
public sealed class InsightsRepository : IInsightsRepository
{
    private readonly AppDbContext _context;

    public InsightsRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<UserRow>> GetUsersAsync(CancellationToken cancellationToken = default)
        => await _context.Users.AsNoTracking()
            .Select(u => new UserRow(u.Id, u.CreatedAt, u.LastLoginAt, u.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TenantRow>> GetAccountSetsAsync(CancellationToken cancellationToken = default)
        => await _context.AccountSets.AsNoTracking()
            .Select(a => new TenantRow(
                a.Id, a.Name, a.CreatedAt,
                (int)a.Standard, (int)a.TaxpayerType, a.TaxRegion,
                a.ClosedPeriod, a.StartYear, a.StartMonth))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OperationRow>> GetOperationsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
        => await _context.OperationLogs.AsNoTracking()
            .Where(l => l.Time >= sinceUtc)
            .Select(l => new OperationRow(l.Time, l.UserId, l.AccountSetId, l.Module))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LoginLogRow>> GetLoginLogsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
        => await _context.LoginLogs.AsNoTracking()
            .Where(l => l.Time >= sinceUtc)
            .Select(l => new LoginLogRow(l.Time, l.UserId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TenantMemberCountRow>> GetTenantMemberCountsAsync(CancellationToken cancellationToken = default)
        => await _context.AccountSetMembers.AsNoTracking()
            .GroupBy(m => m.AccountSetId)
            .Select(g => new TenantMemberCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VoucherRow>> GetVouchersAsync(DateOnly sinceDate, CancellationToken cancellationToken = default)
        => await _context.Vouchers.AsNoTracking()
            .Where(v => v.DeletedAt == null && v.Date >= sinceDate)
            .Select(v => new VoucherRow(v.AccountSetId, v.Date))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetVoucherTenantIdsAsync(CancellationToken cancellationToken = default)
        => await _context.Vouchers.AsNoTracking()
            .Where(v => v.DeletedAt == null)
            .Select(v => v.AccountSetId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OwnerRow>> GetOwnersAsync(CancellationToken cancellationToken = default)
        => await _context.AccountSetMembers.AsNoTracking()
            .Where(m => m.IsOwner && m.UserId != null)
            .Select(m => new OwnerRow(m.UserId!, m.AccountSetId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TicketRow>> GetTicketsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
        => await _context.Tickets.AsNoTracking()
            .Where(t => t.CreatedAt >= sinceUtc)
            .Select(t => new TicketRow(t.CreatedAt, (int)t.Status))
            .ToListAsync(cancellationToken);

    public async Task<int> GetTicketCountAsync(CancellationToken cancellationToken = default)
        => await _context.Tickets.AsNoTracking().CountAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetTaxActiveTenantIdsAsync(CancellationToken cancellationToken = default)
        => await _context.TaxTasks.AsNoTracking()
            .Select(t => t.AccountSetId)
            .Distinct()
            .ToListAsync(cancellationToken);
}
