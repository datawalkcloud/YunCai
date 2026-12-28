using System.Collections.Concurrent;
using YunCai.Modules.AccountSets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>异步复制作业状态（对外 JSON 用小写字符串）。</summary>
    public enum CopyJobStatus
    {
        Running,
        Succeeded,
        Failed,
    }

    /// <summary>复制作业的轮询快照。</summary>
    public sealed class CopyJobDto
    {
        public Guid JobId { get; init; }
        public string Status { get; init; } = null!;
        public int TotalTables { get; init; }
        public int DoneTables { get; init; }
        public int TotalRows { get; init; }
        public string? CurrentTable { get; init; }

        /// <summary>失败原因；成功或未定时为 null。</summary>
        public string? Message { get; init; }

        /// <summary>成功后的新账套标识。</summary>
        public Guid? TargetAccountSetId { get; init; }
    }

    /// <summary>
    /// 账套复制的后台作业执行器。完整复制对大账套耗时不可控，挂在 HTTP 请求上容易被网关掐断，
    /// 因此改成提交制：接口立刻返回作业标识并起后台线程，页面轮询到完成再刷新。
    ///
    /// 与税局取票的后台执行器同一套做法：内存表存实时进度、用 IServiceScopeFactory 取作用域服务，
    /// 不把请求作用域的 DbContext 带进后台线程。作业进度与结果只在内存保留一段时间，
    /// 服务重启会丢失在途作业——但复制本身在单事务内，要么整体完成要么整体回滚，不会留下半本账。
    /// </summary>
    public sealed class AccountSetCopyJobRunner
    {
        private static readonly TimeSpan ResultRetention = TimeSpan.FromMinutes(15);
        private const int MaxJobs = 100;

        private readonly ConcurrentDictionary<Guid, Job> _jobs = new();
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AccountSetCopyJobRunner> _logger;

        public AccountSetCopyJobRunner(IServiceScopeFactory scopeFactory, ILogger<AccountSetCopyJobRunner> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        /// <summary>提交一次复制：登记作业并交给后台线程，立刻返回快照。</summary>
        public CopyJobDto Submit(Guid sourceId, CopyAccountSetRequest request, string userId, string? phone, string displayName)
        {
            Trim();
            var job = new Job(Guid.NewGuid(), sourceId, request, userId, phone, displayName);
            _jobs[job.Id] = job;
            _ = Task.Run(() => RunAsync(job));
            return job.Snapshot();
        }

        /// <summary>轮询作业。仅作业归属者（同来源账套 + 同提交人）可见；否则与「不存在」同样返回 null，避免越权探测他人作业。</summary>
        public CopyJobDto? Get(Guid jobId, Guid accountSetId, string userId)
        {
            return _jobs.TryGetValue(jobId, out var job) && job.BelongsTo(accountSetId, userId) ? job.Snapshot() : null;
        }

        /// <summary>重试一个已失败的作业：仅归属者可触发，用原参数重新入队。</summary>
        public CopyJobDto? Retry(Guid jobId, Guid accountSetId, string userId)
        {
            if (!_jobs.TryGetValue(jobId, out var job) || !job.BelongsTo(accountSetId, userId) || job.Status != CopyJobStatus.Failed)
            {
                return null;
            }

            Trim();
            var retry = new Job(Guid.NewGuid(), job.SourceId, job.Request, job.UserId, job.Phone, job.DisplayName);
            _jobs[retry.Id] = retry;
            _ = Task.Run(() => RunAsync(retry));
            return retry.Snapshot();
        }

        private async Task RunAsync(Job job)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                // 复制的业务表读写走 Npgsql 专有连接；非 PostgreSQL 数据库直接给出明确失败原因，
                // 避免后台线程在 InvalidCastException 前先落库建了一半目标账套。
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (!db.Database.IsNpgsql())
                {
                    job.Fail("当前数据库不支持账套复制，需要 PostgreSQL 数据库。");
                    _logger.LogWarning("[账套复制·后台] 作业「{Name}」被拒绝：数据库不是 PostgreSQL", job.Request.Name);
                    return;
                }

                var service = scope.ServiceProvider.GetRequiredService<AccountSetCopyService>();
                var progress = new Progress<CopyProgress>(job.Apply);
                var result = await service.CopyAsync(job.SourceId, job.Request, job.UserId, job.Phone, job.DisplayName, progress, CancellationToken.None);

                job.Succeed(result.AccountSet.Id, result.TotalRows, result.Copied.Count);
                _logger.LogInformation("[账套复制·后台] 作业「{Name}」完成，目标账套 {Target}，共 {Rows} 行",
                    job.Request.Name, result.AccountSet.Id, result.TotalRows);
            }
            catch (AccountSetCopyException ex)
            {
                job.Fail(ex.Message);
                _logger.LogWarning("[账套复制·后台] 作业「{Name}」失败：{Message}", job.Request.Name, ex.Message);
            }
            catch (Exception ex)
            {
                job.Fail($"复制账套失败：{ex.Message}");
                _logger.LogError(ex, "[账套复制·后台] 作业「{Name}」异常", job.Request.Name);
            }
        }

        private void Trim()
        {
            var cutoff = DateTimeOffset.UtcNow - ResultRetention;
            foreach (var (id, job) in _jobs)
            {
                if (job.FinishedAt is { } finished && finished < cutoff)
                {
                    _jobs.TryRemove(id, out _);
                }
            }

            if (_jobs.Count <= MaxJobs)
            {
                return;
            }

            foreach (var stale in _jobs.Values
                         .Where(item => item.FinishedAt is not null)
                         .OrderBy(item => item.FinishedAt)
                         .Take(_jobs.Count - MaxJobs))
            {
                _jobs.TryRemove(stale.Id, out _);
            }
        }

        private sealed class Job
        {
            public Job(Guid id, Guid sourceId, CopyAccountSetRequest request, string userId, string? phone, string displayName)
            {
                Id = id;
                SourceId = sourceId;
                Request = request;
                UserId = userId;
                Phone = phone;
                DisplayName = displayName;
            }

            public Guid Id { get; }
            public Guid SourceId { get; }
            public CopyAccountSetRequest Request { get; }
            public string UserId { get; }
            public string? Phone { get; }
            public string DisplayName { get; }

            /// <summary>作业归属：来源账套与提交人须同时匹配，防止跨账套 / 跨用户探测或重试他人作业。</summary>
            public bool BelongsTo(Guid sourceAccountSetId, string userId)
                => SourceId == sourceAccountSetId && string.Equals(UserId, userId, StringComparison.Ordinal);

            public CopyJobStatus Status { get; private set; } = CopyJobStatus.Running;
            public int TotalTables { get; private set; }
            public int DoneTables { get; private set; }
            public int TotalRows { get; private set; }
            public string? CurrentTable { get; private set; }
            public string? Message { get; private set; }
            public Guid? TargetAccountSetId { get; private set; }
            public DateTimeOffset? FinishedAt { get; private set; }

            public void Apply(CopyProgress progress)
            {
                TotalTables = progress.TotalTables;
                DoneTables = progress.DoneTables;
                TotalRows = progress.TotalRows;
                CurrentTable = progress.Table;
            }

            public void Succeed(Guid targetId, int totalRows, int tableCount)
            {
                TargetAccountSetId = targetId;
                TotalRows = totalRows;
                DoneTables = TotalTables == 0 ? tableCount : TotalTables;
                CurrentTable = null;
                Status = CopyJobStatus.Succeeded;
                FinishedAt = DateTimeOffset.UtcNow;
            }

            public void Fail(string message)
            {
                Message = message;
                Status = CopyJobStatus.Failed;
                FinishedAt = DateTimeOffset.UtcNow;
            }

            public CopyJobDto Snapshot() => new()
            {
                JobId = Id,
                Status = Status.ToString().ToLowerInvariant(),
                TotalTables = TotalTables,
                DoneTables = DoneTables,
                TotalRows = TotalRows,
                CurrentTable = CurrentTable,
                Message = Message,
                TargetAccountSetId = TargetAccountSetId,
            };
        }
    }
}
