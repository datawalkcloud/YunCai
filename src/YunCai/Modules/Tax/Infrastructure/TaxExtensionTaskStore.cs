using YunCai.TaxGateway.Contracts;
using YunCai.Modules.Tax.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Tax.Infrastructure
{
    /// <summary>
    /// 浏览器插件通道任务的落库与领取。按「账套 + 用户」隔离：
    /// 网页建任务带 JWT 身份，插件领任务凭 token 归属，两者必须一致。
    /// 领取用事务 + 并发令牌防止同一任务被派给多个插件（重复取数尚可接受，写操作绝不允许）。
    /// </summary>
    public sealed class TaxExtensionTaskStore
    {
        /// <summary>领取后多久没回传就视为插件崩溃，退回待办。</summary>
        private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

        /// <summary>最多重领次数，避免坏任务无限循环。</summary>
        private const int MaxAttempts = 3;

        private readonly AppDbContext _db;

        public TaxExtensionTaskStore(AppDbContext db)
        {
            _db = db;
        }

        /// <summary>网页创建一条取数任务。</summary>
        public async Task<TaxExtensionTask> CreateAsync(
            Guid accountSetId,
            string userId,
            TaxExtensionTaskKind kind,
            string payload,
            CancellationToken cancellationToken = default)
        {
            var task = new TaxExtensionTask(accountSetId, userId, kind, payload, DateTimeOffset.UtcNow);
            _db.TaxExtensionTasks.Add(task);
            await _db.SaveChangesAsync(cancellationToken);
            return task;
        }

        /// <summary>
        /// 插件按 token 归属领取待办任务。领 pending 与 waiting_environment 两类：
        /// 前者是新建的，后者是「环境没准备好、等用户登录或开页面」的任务——
        /// 环境一旦就绪就要能接着跑，不能让它烂在库里。
        /// 领取即置 running 并落开始时间。
        /// 用 Skip/Take 逐条推进，配合事务把并发领取的冲突降到最低。
        /// </summary>
        public async Task<IReadOnlyList<TaxExtensionTask>> ClaimAsync(
            Guid accountSetId,
            string userId,
            int maxTasks,
            CancellationToken cancellationToken = default)
        {
            var now = DateTimeOffset.UtcNow;

            // 先回收超时未回传的任务：插件崩溃、页面被关、网络中断都会让任务卡在 running。
            var cutoff = now - StaleAfter;
            var stale = await _db.TaxExtensionTasks
                .Where(t => t.AccountSetId == accountSetId
                            && t.UserId == userId
                            && t.Status == TaxExtensionTaskStatus.Running
                            && t.StartedAt != null
                            && t.StartedAt < cutoff)
                .ToListAsync(cancellationToken);
            foreach (var task in stale)
            {
                task.Requeue(MaxAttempts);
            }
            if (stale.Count > 0)
            {
                await _db.SaveChangesAsync(cancellationToken);
            }

            var candidates = await _db.TaxExtensionTasks
                .Where(t => t.AccountSetId == accountSetId
                            && t.UserId == userId
                            && (t.Status == TaxExtensionTaskStatus.Pending
                                || t.Status == TaxExtensionTaskStatus.WaitingEnvironment))
                .OrderBy(t => t.CreatedAt)
                .Take(Math.Clamp(maxTasks, 1, 20))
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
            {
                return Array.Empty<TaxExtensionTask>();
            }

            foreach (var task in candidates)
            {
                task.MarkRunning(now);
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // 另一插件抢先领取：放弃本批次，下次 poll 自然拿到剩下的。
                return Array.Empty<TaxExtensionTask>();
            }

            return candidates;
        }

        /// <summary>按「账套 + 用户」查最近任务，供插件弹窗展示历史与结果。</summary>
        public async Task<IReadOnlyList<TaxExtensionTask>> ListForUserAsync(
            Guid accountSetId,
            string userId,
            int take,
            CancellationToken cancellationToken = default)
            => await _db.TaxExtensionTasks
                .Where(t => t.AccountSetId == accountSetId && t.UserId == userId)
                .OrderByDescending(t => t.CreatedAt)
                .Take(Math.Clamp(take, 1, 50))
                .ToListAsync(cancellationToken);

        /// <summary>按幂等键找任务，用于回传时校验归属与去重。</summary>
        public Task<TaxExtensionTask?> FindByIdempotencyKeyAsync(
            string idempotencyKey,
            CancellationToken cancellationToken = default)
            => _db.TaxExtensionTasks.FirstOrDefaultAsync(
                t => t.IdempotencyKey == idempotencyKey, cancellationToken);

        /// <summary>网页按「账套 + 用户 + 任务 ID」查状态，越权返回 null。</summary>
        public Task<TaxExtensionTask?> FindForUserAsync(
            Guid taskId,
            Guid accountSetId,
            string userId,
            CancellationToken cancellationToken = default)
            => _db.TaxExtensionTasks.FirstOrDefaultAsync(
                t => t.Id == taskId && t.AccountSetId == accountSetId && t.UserId == userId,
                cancellationToken);

        /// <summary>落一条进度或失败提示（不把任务推到终态）。</summary>
        public async Task UpdateSuggestionAsync(
            TaxExtensionTask task,
            string? suggestion,
            CancellationToken cancellationToken = default)
        {
            task.ReportProgress(suggestion);
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 把任务置为 waiting_environment：环境没准备好（没有税局页面、用户还没登录完），
        /// 不算失败、不进终态，等环境就绪后插件可以重新领走续跑。
        /// </summary>
        public async Task MarkWaitingEnvironmentAsync(
            TaxExtensionTask task,
            string? suggestion,
            CancellationToken cancellationToken = default)
        {
            task.MarkWaitingEnvironment(suggestion);
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 回传结果。幂等：任务已是终态时不覆盖，直接返回 false 让插件知道这是重复回传。
        /// </summary>
        public async Task<bool> CompleteAsync(
            TaxExtensionTask task,
            TaxExtensionResultRequest result,
            CancellationToken cancellationToken = default)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(task.Status))
            {
                return false;
            }

            var now = DateTimeOffset.UtcNow;
            if (result.Success)
            {
                task.CompleteSuccess(result.ResultJson, now);
            }
            else
            {
                task.CompleteFailure(result.NeedsHuman, result.Suggestion, now, result.ResultJson);
            }

            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
