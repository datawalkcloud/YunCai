using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YunCai.SharedKernel.Infrastructure.Data;
using YunCai.SharedKernel.Infrastructure.Runtime;

namespace YunCai.Modules.Diagnostics.Application
{
    /// <summary>
    /// 异常日志保留期清理：每小时删除超过保留天数的 error_logs 行。
    /// 旁路任务：单轮失败只记警告，下一轮再试；保留期设为 0 或负数则不启用。
    /// </summary>
    public sealed class ErrorLogRetentionService(
        IServiceScopeFactory scopeFactory,
        IOptions<RuntimeOptions> runtime,
        ILogger<ErrorLogRetentionService> logger) : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var retentionDays = runtime.Value.Diagnostics.ErrorLogRetentionDays;
            if (retentionDays <= 0) return;

            // 启动先错峰 5 分钟，避开进程冷启动期的迁移与首波请求。
            try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); } catch (OperationCanceledException) { return; }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
                    var removed = await db.ErrorLogs.Where(e => e.LoggedAt < cutoff)
                        .ExecuteDeleteAsync(stoppingToken);
                    if (removed > 0)
                    {
                        logger.LogInformation("[错误日志] 清理超过 {Days} 天的记录 {Count} 条", retentionDays, removed);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "[错误日志] 保留期清理失败，下一轮重试");
                }

                try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }
}
