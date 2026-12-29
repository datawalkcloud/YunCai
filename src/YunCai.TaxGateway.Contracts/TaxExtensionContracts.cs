namespace YunCai.TaxGateway.Contracts
{
    /// <summary>
    /// 浏览器插件通道的请求与响应契约。与税局服务内部契约分开存放，
    /// 避免生成前端客户端时把插件专用的票据、token 也带进去（见设计文档 2.2）。
    ///
    /// 身份模型：网页持云财 JWT 换取一次性票据 → 插件用票据换短期 token →
    /// 插件后续只凭 token 领任务、回传结果。共享密钥 TaxGateway:InternalKey 绝不下发浏览器。
    /// </summary>

    /// <summary>插件通道的任务种类；取值稳定，新增只能往后追加，不做重排。</summary>
    public enum TaxExtensionTaskKind
    {
        /// <summary>探测税局页面（P0 自检沿用，读一段 DOM 文本）。</summary>
        Probe = 1,

        /// <summary>取税费种。</summary>
        TaxKinds = 2,

        /// <summary>取申报记录。</summary>
        Declarations = 3,

        /// <summary>取缴款信息。</summary>
        Payments = 4,

        /// <summary>取已开具完税证明。</summary>
        TaxCertificates = 5,

        /// <summary>取发票。</summary>
        Invoices = 6,

        /// <summary>
        /// 取个税「人员信息采集」名单，用于同步员工档案。
        /// 插件在已登录并加载了人员采集页的个税标签页里，读取页面解密后回流的 queryRyxxcjList 明文报文，
        /// 解析成人员行回传（个税 web/dkdj/* 网络层是整包密文，插件不直连接口、不点界面，只读已解密的明文缓冲）。
        /// </summary>
        IitPersonnel = 7,
    }

    /// <summary>网页换取一次性票据：证明当前用户在某个账套下确实已登录。</summary>
    public sealed class TaxExtensionTicketRequest
    {
        public Guid AccountSetId { get; init; }

        /// <summary>插件扩展 ID，票据会绑定到它，换 token 时必须一致。</summary>
        public string ExtensionId { get; init; } = string.Empty;
    }

    /// <summary>签发给网页、再转交插件的一次性票据响应。</summary>
    public sealed record TaxExtensionTicketDto(
        string Ticket,
        DateTimeOffset ExpiresAt);

    /// <summary>插件用一次性票据换短期 token；无云财登录态，靠票据 + 扩展 ID 证明身份。</summary>
    public sealed class TaxExtensionExchangeRequest
    {
        public string Ticket { get; init; } = string.Empty;

        /// <summary>必须与签发票据时网页传入的扩展 ID 一致。</summary>
        public string ExtensionId { get; init; } = string.Empty;
    }

    /// <summary>兑换出的短期 token 及其归属信息。</summary>
    public sealed record TaxExtensionTokenDto(
        string Token,
        Guid AccountSetId,
        string UserId,
        DateTimeOffset ExpiresAt);

    /// <summary>插件上报在线状态，供网页判断走哪条通道。</summary>
    public sealed class TaxExtensionHeartbeatRequest
    {
        public string ExtensionId { get; init; } = string.Empty;

        public string Version { get; init; } = string.Empty;

        /// <summary>
        /// 可选：带上短期 token 才能定位到具体账套与用户，网页才能按账套判断插件是否在线。
        /// 不带时只记扩展级别的在线状态。
        /// </summary>
        public string Token { get; init; } = string.Empty;
    }

    public sealed record TaxExtensionHeartbeatDto(
        DateTimeOffset SeenAt,
        string Version);

    /// <summary>插件在线状态：网页据此决定走插件通道还是回落到 Playwright 通道。</summary>
    public sealed record TaxExtensionPresenceDto(
        bool Online,
        DateTimeOffset? LastSeenAt,
        string Version);

    /// <summary>税局首页地址：插件没有税局页面时按它自动开一个标签页。</summary>
    public sealed record TaxExtensionPortalUrlDto(
        string Url,
        string? Region);

    /// <summary>插件从税局首页读到的纳税信用等级，凭插件 token 静默回传。</summary>
    public sealed class TaxExtensionCreditGradeRequest
    {
        public string Token { get; init; } = string.Empty;

        /// <summary>税局首页显示的纳税人识别号，用于与服务端账套核对。</summary>
        public string TaxpayerNumber { get; init; } = string.Empty;

        /// <summary>纳税信用等级：A / B / M / C / D。</summary>
        public string TaxCreditGrade { get; init; } = string.Empty;
    }

    /// <summary>插件回传纳税信用等级的结果；Saved=false 表示税号与账套不匹配未写入。</summary>
    public sealed record TaxExtensionCreditGradeAckDto(bool Saved, string? TaxCreditGrade);

    /// <summary>插件问税局首页地址；带 token 才知道是哪个账套、哪个省的税务局。</summary>
    public sealed class TaxExtensionPortalUrlRequest
    {
        public string Token { get; init; } = string.Empty;

        /// <summary>
        /// 取数种类（与 <see cref="TaxExtensionTaskKind"/> 对齐）。
        /// 0 / Probe 等通用值回企业门户 etax 首页；Invoices 回数电发票平台 dppt 的「全量发票查询」页——
        /// 发票与企业门户是不同子域、不同登录态，插件按这个 kind 决定该开哪个站点。
        /// </summary>
        public int Kind { get; init; }
    }

    /// <summary>
    /// 插件上报「环境未就绪」：没有税局页面、或页面还没登录完。
    /// 任务转入 waiting_environment，不算失败，等环境准备好再续跑。
    /// </summary>
    public sealed class TaxExtensionWaitingEnvironmentRequest
    {
        public string Token { get; init; } = string.Empty;

        /// <summary>给用户看的中文说明，写进任务表 suggestion。</summary>
        public string Message { get; init; } = string.Empty;
    }

    /// <summary>插件领任务：带短期 token，一次可领多条。</summary>
    public sealed class TaxExtensionPollRequest
    {
        public string Token { get; init; } = string.Empty;

        public int MaxTasks { get; init; } = 1;
    }

    /// <summary>派发给插件的一条任务。payload 是动作参数（属期、区间、DOM 选择器等）的 JSON。</summary>
    public sealed record TaxExtensionTaskDto(
        Guid TaskId,
        Guid AccountSetId,
        TaxExtensionTaskKind Kind,
        string Payload,
        string IdempotencyKey,
        DateTimeOffset CreatedAt);

    /// <summary>插件上报阶段性进度，如「页面已打开」「等待人工确认」。</summary>
    public sealed class TaxExtensionProgressRequest
    {
        public string Token { get; init; } = string.Empty;

        /// <summary>可读的进度说明，写进任务表 suggestion 供网页展示。</summary>
        public string Message { get; init; } = string.Empty;
    }

    /// <summary>插件回传结果：成功带原始报文，失败带原因。按 taskId + 幂等键去重。</summary>
    public sealed class TaxExtensionResultRequest
    {
        public string Token { get; init; } = string.Empty;

        public string IdempotencyKey { get; init; } = string.Empty;

        public bool Success { get; init; }

        /// <summary>成功时的原始报文（解析前），JSON 原文。</summary>
        public string? ResultJson { get; init; }

        /// <summary>失败或需人工介入时的中文提示。</summary>
        public string? Suggestion { get; init; }

        /// <summary>是否进入 needs_human（UKey / 短信 / 风控），此时不算失败。</summary>
        public bool NeedsHuman { get; init; }
    }

    public sealed record TaxExtensionAckDto(Guid TaskId, bool Accepted);

    /// <summary>插件查询自己会话归属下的任务历史；凭短期 token，范围由 token 决定。</summary>
    public sealed class TaxExtensionTaskListRequest
    {
        public string Token { get; init; } = string.Empty;

        /// <summary>返回最近多少条，服务端收敛到 1..50。</summary>
        public int Take { get; init; } = 20;
    }

    /// <summary>网页查询任务状态与结果；由 [Authorize] 保护，按账套 + 用户隔离。</summary>
    public sealed record TaxExtensionTaskStatusDto(
        Guid TaskId,
        TaxExtensionTaskKind Kind,
        string Status,
        bool? Success,
        string? ResultJson,
        string? Suggestion,
        DateTimeOffset CreatedAt,
        DateTimeOffset? FinishedAt);

    /// <summary>网页创建一条取数任务；后端落库后等插件来领。</summary>
    public sealed class TaxExtensionCreateTaskRequest
    {
        public Guid AccountSetId { get; init; }

        public TaxExtensionTaskKind Kind { get; init; }

        /// <summary>动作参数 JSON，原样透传给插件。</summary>
        public string Payload { get; init; } = string.Empty;
    }
}
