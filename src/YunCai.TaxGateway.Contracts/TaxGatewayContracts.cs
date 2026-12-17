namespace YunCai.TaxGateway.Contracts
{
    /// <summary>
    /// 纳税人类型，取值与主库 AccountSets.Domain.TaxpayerType 一致。
    /// 跨进程只按数字传递，两边各自转换，避免税局服务为了一个枚举引用主站程序集。
    /// </summary>
    public enum TaxGatewayTaxpayerType
    {
        /// <summary>一般纳税人。</summary>
        General = 1,

        /// <summary>小规模纳税人。</summary>
        SmallScale = 2,
    }

    /// <summary>
    /// 会计准则，取值与主库 AccountSets.Domain.AccountingStandard 一致（决定税费种映射到哪套编码体系）。
    /// </summary>
    public enum TaxGatewayAccountingStandard
    {
        /// <summary>企业会计准则（本系统预置沿用 2001 版《企业会计制度》编码体系）。</summary>
        Enterprise = 1,

        /// <summary>小企业会计准则。</summary>
        SmallBusiness = 2,

        /// <summary>民间非营利组织会计制度。</summary>
        NonProfit = 3,

        /// <summary>新会计准则（2006 年颁）。</summary>
        NewEnterprise2006 = 4,

        /// <summary>企业会计准则（现行，2019 报表格式）。</summary>
        EnterpriseCurrent = 5,

        /// <summary>民间非营利组织会计制度（财会〔2024〕25 号，2026-01-01 施行）。</summary>
        NonProfit2024 = 6,
    }

    /// <summary>
    /// 税费种映射所需的两项账套属性，取值与主库 Tax.Domain.TaxKindProfile 一致。
    /// 由主 API 从账套读出后随取数请求下发，税局服务不查库。
    /// </summary>
    public sealed record TaxKindProfileDto(
        TaxGatewayTaxpayerType TaxpayerType,
        TaxGatewayAccountingStandard Standard);

    /// <summary>
    /// 税局登录态在线上传输的形态：Playwright storage state 原文 + 登录落地页 + 生效时间。
    /// 加解密与落库都在主 API 侧完成，税局服务只在内存里短暂持有明文。
    /// </summary>
    public sealed record TaxPortalPersistedStateDto(
        string StorageState,
        string HomeUrl,
        DateTimeOffset SavedAt);

    /// <summary>税局服务向主 API 读取某个「账套 + 用户 + 通道」的登录态。</summary>
    public sealed class TaxPortalStateLoadRequest
    {
        public Guid AccountSetId { get; init; }

        public string UserId { get; init; } = string.Empty;

        public TaxPortalKind Kind { get; init; }
    }

    /// <summary>读不到登录态时 State 为 null，税局服务按「未登录」处理。</summary>
    public sealed class TaxPortalStateLoadResponse
    {
        public TaxPortalPersistedStateDto? State { get; init; }
    }

    /// <summary>
    /// 税局服务把最新登录态交回主 API 落库。
    /// 后台流程（登录推进、闲置回收）也会在请求之外调用，所以这是一条独立的回写通道。
    /// </summary>
    public sealed class TaxPortalStateSaveRequest
    {
        public Guid AccountSetId { get; init; }

        public string UserId { get; init; } = string.Empty;

        public TaxPortalKind Kind { get; init; }

        public string StorageState { get; init; } = string.Empty;

        public string HomeUrl { get; init; } = string.Empty;
    }

    /// <summary>税局服务通知主 API 作废某个登录态存档（退出登录、会话被清理）。</summary>
    public sealed class TaxPortalStateDeleteRequest
    {
        public Guid AccountSetId { get; init; }

        public string UserId { get; init; } = string.Empty;

        public TaxPortalKind Kind { get; init; }
    }

    /// <summary>
    /// 主 API 调税局服务的统一身份字段：会话按「账套 + 用户 + 通道」隔离。
    /// 身份由主 API 校验过 JWT 与账套权限后填入，税局服务不再认证用户。
    /// </summary>
    public abstract class TaxGatewayRequestBase
    {
        public Guid AccountSetId { get; init; }

        public string UserId { get; init; } = string.Empty;

        public TaxPortalKind Kind { get; init; }
    }

    /// <summary>发起企业门户登录：账号、密码、手机号由主 API 透传，只在内存中流转。</summary>
    public sealed class StartLoginRequest : TaxGatewayRequestBase
    {
        private static readonly TaxPortalCredentials Blank =
            new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

        public TaxPortalCredentials Credentials { get; init; } = Blank;
    }

    /// <summary>查询登录流程的当前状态（网页每 2 秒轮询一次）。</summary>
    public sealed class SessionKeyRequest : TaxGatewayRequestBase
    {
    }

    /// <summary>回填短信验证码。</summary>
    public sealed class VerifyRequest : TaxGatewayRequestBase
    {
        public string Code { get; init; } = string.Empty;
    }

    /// <summary>提交「点选式」图形验证码的坐标序列。</summary>
    public sealed class SubmitCaptchaRequest : TaxGatewayRequestBase
    {
        public IReadOnlyList<TaxPortalCaptchaClick>? Clicks { get; init; }
    }

    /// <summary>导出登录态给本机税务助手。</summary>
    public sealed class CreateBrowserHandoffRequest : TaxGatewayRequestBase
    {
        public string LandingUrl { get; init; } = string.Empty;
    }

    /// <summary>税费种取数：账套的纳税人类型与准则决定税费种映射。</summary>
    public sealed class FetchTaxKindsRequest : TaxGatewayRequestBase
    {
        public TaxKindProfileDto Profile { get; init; } =
            new(TaxGatewayTaxpayerType.General, TaxGatewayAccountingStandard.Enterprise);
    }

    /// <summary>申报记录取数（按属期年月）。</summary>
    public sealed class FetchDeclarationsRequest : TaxGatewayRequestBase
    {
        public int Year { get; init; }

        public int Month { get; init; }
    }

    /// <summary>申报表查询（按申报日期区间）。</summary>
    public sealed class FetchDeclarationReportsRequest : TaxGatewayRequestBase
    {
        public DateOnly DeclareFrom { get; init; }

        public DateOnly DeclareTo { get; init; }
    }

    /// <summary>缴款信息取数（按缴款日期区间）。</summary>
    public sealed class FetchPaymentsRequest : TaxGatewayRequestBase
    {
        public DateOnly From { get; init; }

        public DateOnly To { get; init; }
    }

    /// <summary>应缴税款取数（按属期年月）。</summary>
    public sealed class FetchPayablesRequest : TaxGatewayRequestBase
    {
        public int Year { get; init; }

        public int Month { get; init; }
    }

    /// <summary>已开具完税证明取数（按开具日期区间）。</summary>
    public sealed class FetchIssuedCertificatesRequest : TaxGatewayRequestBase
    {
        public DateOnly From { get; init; }

        public DateOnly To { get; init; }
    }

    /// <summary>发起个税（自然人电子税务局）登录。</summary>
    public sealed class StartIitLoginRequest : TaxGatewayRequestBase
    {
        public string Mode { get; init; } = string.Empty;

        public string Account { get; init; } = string.Empty;

        public string Password { get; init; } = string.Empty;
    }

    /// <summary>个税人员报送取数。</summary>
    public sealed class FetchIitPersonnelRequest : TaxGatewayRequestBase
    {
        public string CompanyName { get; init; } = string.Empty;
    }

    /// <summary>个税专项扣除取数。</summary>
    public sealed class FetchIitDeductionsRequest : TaxGatewayRequestBase
    {
        public string CompanyName { get; init; } = string.Empty;
    }

    /// <summary>个税报表填写与申报记录取数（按税款所属期或申报日期区间）。</summary>
    public sealed class FetchIitFilingsRequest : TaxGatewayRequestBase
    {
        public string CompanyName { get; init; } = string.Empty;

        public string? Start { get; init; }

        public string? End { get; init; }
    }

    /// <summary>个税缴税记录取数；dateField 决定按缴税日期还是税款所属期过滤。</summary>
    public sealed class FetchIitPaymentsRequest : TaxGatewayRequestBase
    {
        public string CompanyName { get; init; } = string.Empty;

        public string? DateField { get; init; }

        public string? Start { get; init; }

        public string? End { get; init; }
    }

    /// <summary>取票：按销方/购方税号与开票日期区间查全量发票。</summary>
    public sealed class FetchInvoicesRequest : TaxGatewayRequestBase
    {
        public string OwnTaxpayerNumber { get; init; } = string.Empty;

        public DateOnly Start { get; init; }

        public DateOnly End { get; init; }
    }

    /// <summary>诊断用：个税页面加解密路径探查。</summary>
    public sealed class DebugIitPlainRequest : TaxGatewayRequestBase
    {
        public string CompanyName { get; init; } = string.Empty;

        public string? Menu { get; init; }
    }

    /// <summary>诊断用：任意税局页面路径探查。</summary>
    public sealed class ExploreGatewayRequest : TaxGatewayRequestBase
    {
        public ExploreRequest? Request { get; init; }
    }

    /// <summary>诊断用：取票接口报文抓取。</summary>
    public sealed class DebugInvoiceQueryRequest : TaxGatewayRequestBase
    {
        public DateOnly Start { get; init; }

        public DateOnly End { get; init; }

        public bool ResetFilters { get; init; }
    }

    /// <summary>本机助手兑换浏览器会话票据的请求（票据由税局服务签发、一次性）。</summary>
    public sealed class RedeemBrowserHandoffRequest
    {
        public string? Ticket { get; init; }
    }
}
