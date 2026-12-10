using YunCai.TaxGateway.Contracts;

namespace YunCai.Modules.Tax.Domain
{
    /// <summary>
    /// 插件通道的任务状态。以文本落库（不存整数），方便增加中间态而不必像 TaxTaskRecord
    /// 那样担心历史行串位；取值与 docs/设计-浏览器插件报税通道.md 5.1 一致。
    /// </summary>
    public static class TaxExtensionTaskStatus
    {
        public const string Pending = "pending";
        public const string WaitingEnvironment = "waiting_environment";
        public const string WaitingConfirmation = "waiting_confirmation";
        public const string Running = "running";
        public const string Succeeded = "succeeded";
        public const string Failed = "failed";
        public const string NeedsHuman = "needs_human";

        /// <summary>终态集合：终态任务不再派发。</summary>
        public static readonly HashSet<string> Terminal = new(StringComparer.Ordinal)
        {
            Succeeded, Failed, NeedsHuman,
        };
    }

    /// <summary>
    /// 浏览器插件通道的一条任务：网页创建、插件领取、原始报文回填。
    /// 这是可追溯的任务记录而非审计日志；写操作的逐步审计另走 tax_operation_audits（P3/P4）。
    /// 不同账户/账套之间靠 AccountSetId + UserId 隔离，插件领取时按 token 归属校验。
    /// </summary>
    public class TaxExtensionTask
    {
        private TaxExtensionTask()
        {
        }

        public TaxExtensionTask(
            Guid accountSetId,
            string userId,
            TaxExtensionTaskKind kind,
            string payload,
            DateTimeOffset createdAt,
            Guid? id = null)
        {
            Id = id ?? Guid.NewGuid();
            AccountSetId = accountSetId;
            UserId = userId?.Trim() ?? string.Empty;
            Kind = kind;
            Payload = payload ?? string.Empty;
            Status = TaxExtensionTaskStatus.Pending;
            // 幂等键对外暴露：插件回传必须带回，服务端据此去重，重复回传不覆盖结果。
            IdempotencyKey = Guid.NewGuid().ToString("N");
            CreatedAt = createdAt;
            Attempts = 0;
        }

        public Guid Id { get; private set; }

        public Guid AccountSetId { get; private set; }

        public string UserId { get; private set; } = null!;

        public TaxExtensionTaskKind Kind { get; private set; }

        /// <summary>动作参数 JSON 原文，原样透传给插件。</summary>
        public string Payload { get; private set; } = null!;

        public string Status { get; private set; } = null!;

        public string IdempotencyKey { get; private set; } = null!;

        /// <summary>插件通道标记：extension / playwright，便于日后对比两通道成功率。</summary>
        public string Channel { get; private set; } = "extension";

        /// <summary>原始报文（解析前）JSON 原文。</summary>
        public string? ResultJson { get; private set; }

        /// <summary>失败或需人工介入时的中文提示；也承载阶段性进度说明。</summary>
        public string? Suggestion { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset? StartedAt { get; private set; }

        public DateTimeOffset? FinishedAt { get; private set; }

        /// <summary>领取次数，配合并发领取控制，防止同一任务被派给多个插件。</summary>
        public int Attempts { get; private set; }

        /// <summary>插件领取成功：从 pending 转为 running，记录开始时间与领取次数。</summary>
        public void MarkRunning(DateTimeOffset startedAt)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(Status))
            {
                return;
            }

            Status = TaxExtensionTaskStatus.Running;
            StartedAt ??= startedAt;
            Attempts += 1;
        }

        /// <summary>标记等待环境（没有税局页面），不视为失败，插件可自动开页面后续跑。</summary>
        public void MarkWaitingEnvironment(string? suggestion)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(Status))
            {
                return;
            }

            Status = TaxExtensionTaskStatus.WaitingEnvironment;
            Suggestion = Trim(suggestion);
        }

        /// <summary>
        /// 把领取后超时未回传的任务退回待办，供插件崩溃/网络中断后重新领取。
        /// attempts 由实体自增控制，重领次数达上限后保持 running，不再无限重试。
        /// </summary>
        public void Requeue(int maxAttempts)
        {
            if (Status != TaxExtensionTaskStatus.Running || Attempts >= maxAttempts)
            {
                return;
            }

            Status = TaxExtensionTaskStatus.Pending;
            Suggestion = "上次执行未回传，已自动重新排队。";
        }

        /// <summary>上报进度，只更新提示文案，不改终态。</summary>
        public void ReportProgress(string? message)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(Status))
            {
                return;
            }

            Suggestion = Trim(message);
        }

        /// <summary>回传成功结果；幂等由 Store 层按 IdempotencyKey + 终态保证。</summary>
        public void CompleteSuccess(string? resultJson, DateTimeOffset finishedAt)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(Status))
            {
                return;
            }

            Status = TaxExtensionTaskStatus.Succeeded;
            ResultJson = resultJson;
            Suggestion = null;
            FinishedAt = finishedAt;
        }

        /// <summary>
        /// 回传失败；needsHuman 时不算失败，留给人工接管。
        /// <paramref name="resultJson"/> 一并保留：插件失败时也会带回明文快照，
        /// 用来区分「页面还没就绪」和「已抓到明文但选择器没命中」。
        /// </summary>
        public void CompleteFailure(bool needsHuman, string? suggestion, DateTimeOffset finishedAt, string? resultJson = null)
        {
            if (TaxExtensionTaskStatus.Terminal.Contains(Status))
            {
                return;
            }

            Status = needsHuman ? TaxExtensionTaskStatus.NeedsHuman : TaxExtensionTaskStatus.Failed;
            Suggestion = Trim(suggestion);
            if (!string.IsNullOrWhiteSpace(resultJson))
            {
                ResultJson = resultJson;
            }

            FinishedAt = finishedAt;
        }

        private static string? Trim(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var text = value.Trim();
            return text.Length <= 500 ? text : text[..500];
        }
    }
}
