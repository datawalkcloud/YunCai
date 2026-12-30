namespace YunCai.Modules.Diagnostics.Domain
{
    /// <summary>
    /// 异常日志：Serilog Error/Fatal 级日志经批量 sink 落库，平台级、不挂账套。
    /// 只增不改不删（清理走运维 SQL），管理后台按时间 / 级别 / 关键词查询。
    /// 写入方是日志管线而非业务代码，故主键由 sink 生成，这里仅承载读取模型。
    /// </summary>
    public class ErrorLog
    {
        public ErrorLog(Guid id, DateTime loggedAt, string level, string message,
            string? exception = null, string? sourceContext = null, string? requestMethod = null,
            string? requestPath = null, string? userId = null, string? traceId = null)
        {
            Id = id;
            LoggedAt = loggedAt;
            Level = level;
            Message = message;
            Exception = exception;
            SourceContext = sourceContext;
            RequestMethod = requestMethod;
            RequestPath = requestPath;
            UserId = userId;
            TraceId = traceId;
        }

        /// <summary>日志标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>记录时间（UTC）。</summary>
        public DateTime LoggedAt { get; private set; }

        /// <summary>级别文本（Error / Fatal）。</summary>
        public string Level { get; private set; } = null!;

        /// <summary>渲染后的日志消息。</summary>
        public string Message { get; private set; } = null!;

        /// <summary>异常全文（含堆栈）；无异常时为 null。</summary>
        public string? Exception { get; private set; }

        /// <summary>产生日志的类别名（ILogger 的 SourceContext），用于按模块筛选。</summary>
        public string? SourceContext { get; private set; }

        /// <summary>请求方法（GET / POST …）；非请求上下文产生的日志为 null。</summary>
        public string? RequestMethod { get; private set; }

        /// <summary>请求路径；非请求上下文产生的日志为 null。</summary>
        public string? RequestPath { get; private set; }

        /// <summary>触发请求的用户标识（JWT sub）；未认证或后台任务为 null。</summary>
        public string? UserId { get; private set; }

        /// <summary>ASP.NET Core 请求追踪标识，用于与网关 / 前端排障串联。</summary>
        public string? TraceId { get; private set; }
    }
}
