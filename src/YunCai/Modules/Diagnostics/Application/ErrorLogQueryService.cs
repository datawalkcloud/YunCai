using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Diagnostics.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using YunCai.Modules.Tickets.Application;

namespace YunCai.Modules.Diagnostics.Application
{
    /// <summary>异常日志查询服务（管理后台只读）。</summary>
    public sealed class ErrorLogQueryService(AppDbContext context)
    {
        /// <summary>列表项：不带异常全文，消息截断预览，异常是否完整用 hasException 标记。</summary>
        public sealed record ErrorLogListItemDto(Guid Id, DateTime LoggedAt, string Level, string MessagePreview,
            bool HasException, string? SourceContext, string? RequestMethod, string? RequestPath, string? UserId, string? TraceId);

        /// <summary>详情：完整消息与异常全文。</summary>
        public sealed record ErrorLogDetailDto(Guid Id, DateTime LoggedAt, string Level, string Message,
            string? Exception, string? SourceContext, string? RequestMethod, string? RequestPath, string? UserId, string? TraceId);

        /// <summary>
        /// 分页查询：时间窗 + 级别 + 关键词（消息 / 异常模糊）+ 请求路径前缀，按时间倒序。
        /// </summary>
        public async Task<PagedResult<ErrorLogListItemDto>> PageAsync(
            DateTime? from, DateTime? to, string? level, string? keyword, string? path,
            int page, int pageSize, CancellationToken cancellationToken)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var query = context.ErrorLogs.AsNoTracking().AsQueryable();
            if (from is not null) query = query.Where(e => e.LoggedAt >= from);
            if (to is not null) query = query.Where(e => e.LoggedAt <= to);
            if (!string.IsNullOrWhiteSpace(level)) query = query.Where(e => e.Level == level);
            if (!string.IsNullOrWhiteSpace(path)) query = query.Where(e => e.RequestPath != null && e.RequestPath.StartsWith(path));
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                // 用 ToLower+Contains 而非 Npgsql 专有的 ILike：集成测试跑 SQLite，两端都要能翻译。
                var needle = keyword.Trim().ToLower();
                query = query.Where(e => e.Message.ToLower().Contains(needle) || (e.Exception != null && e.Exception.ToLower().Contains(needle)));
            }

            var total = await query.CountAsync(cancellationToken);
            // 倒序展示（最新在上）；同秒多条按 v7 主键（时间有序）兜底，保证翻页稳定不重不漏。
            var items = await query
                .OrderByDescending(e => e.LoggedAt)
                .ThenByDescending(e => e.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(e => new ErrorLogListItemDto(
                    e.Id, e.LoggedAt, e.Level,
                    e.Message.Length > 200 ? e.Message.Substring(0, 200) : e.Message,
                    e.Exception != null,
                    e.SourceContext, e.RequestMethod, e.RequestPath, e.UserId, e.TraceId))
                .ToListAsync(cancellationToken);

            return new PagedResult<ErrorLogListItemDto>(items, total, page, pageSize);
        }

        /// <summary>单条详情（含异常全文）；不存在返回 null。</summary>
        public async Task<ErrorLogDetailDto?> DetailAsync(Guid id, CancellationToken cancellationToken)
            => await context.ErrorLogs.AsNoTracking()
                .Where(e => e.Id == id)
                .Select(e => new ErrorLogDetailDto(
                    e.Id, e.LoggedAt, e.Level, e.Message, e.Exception,
                    e.SourceContext, e.RequestMethod, e.RequestPath, e.UserId, e.TraceId))
                .FirstOrDefaultAsync(cancellationToken);
    }
}
