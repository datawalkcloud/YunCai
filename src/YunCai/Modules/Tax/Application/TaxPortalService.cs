using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.TaxGateway.Contracts;

namespace YunCai.Modules.Tax.Application
{
    /// <summary>
    /// 税局通道的转发入口：无头浏览器已经拆到独立的 YunCai.TaxGateway 服务
    /// （Chromium 是镜像体积的大头，而这块代码基本不随主站变更），主站这边只保留同名入口，
    /// 让控制器与任务运行器的调用方式保持不变。
    ///
    /// 数据库仍在主站：登录态、任务台账都由主站读写，税局服务反过来经内部接口取用；
    /// 账套与用户身份也在这里校验完再随请求下发，税局服务不做用户认证。
    /// </summary>
    public sealed class TaxPortalService
    {
        /// <summary>取数会在税局页面里翻页，比一般接口慢得多；真正的长任务由后台运行器提交后立即返回。</summary>
        private static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(10);

        /// <summary>与税局服务约定的 HttpClient 名称。</summary>
        public const string HttpClientName = "tax-gateway";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IHttpClientFactory _factories;
        private readonly IConfiguration _config;
        private readonly ILogger<TaxPortalService> _logger;

        public TaxPortalService(
            IHttpClientFactory factories,
            IConfiguration config,
            ILogger<TaxPortalService> logger)
        {
            _factories = factories;
            _config = config;
            _logger = logger;
        }

        /// <summary>是否配置了税局服务；私有化部署可以完全不起它（compose 里 tax 是可选 profile）。</summary>
        public bool IsConfigured => !string.IsNullOrWhiteSpace(_config["YunCai:TaxGateway:BaseUrl"]);

        /// <summary>未启用税局服务时给用户的统一文案（控制器的前置闸门也复用它）。</summary>
        public const string NotConfiguredMessage =
            "当前部署未启用智能报税服务（税局浏览器通道），请先在部署里启动 tax-gateway 容器。";

        private HttpClient CreateClient()
        {
            if (!IsConfigured)
            {
                throw new InvalidOperationException(NotConfiguredMessage);
            }

            var client = _factories.CreateClient(HttpClientName);
            client.Timeout = CallTimeout;
            return client;
        }

        /// <summary>发起企业门户登录：立即返回会话状态，登录过程在税局服务里推进。</summary>
        public async Task<TaxPortalLoginStatusDto> StartLogin(
            TaxPortalSessionKey key,
            TaxPortalCredentials credentials,
            CancellationToken cancellationToken = default)
        {
            var request = new StartLoginRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Credentials = credentials,
            };
            return await PostAsync<TaxPortalLoginStatusDto>("internal/tax/login", request, cancellationToken);
        }

        /// <summary>查询登录流程进展（网页每 2 秒轮询）。</summary>
        public async Task<TaxPortalLoginStatusDto> GetStatus(
            TaxPortalSessionKey key,
            CancellationToken cancellationToken = default)
        {
            return await PostAsync<TaxPortalLoginStatusDto>(
                "internal/tax/login/status", KeyRequest(key), cancellationToken);
        }

        /// <summary>确认登录态是否还能用（税局服务会按主站回传的存档恢复浏览器上下文）。</summary>
        public async Task<TaxPortalLoginStatusDto> ResumeAsync(
            TaxPortalSessionKey key,
            CancellationToken cancellationToken)
        {
            return await PostAsync<TaxPortalLoginStatusDto>(
                "internal/tax/login/resume", KeyRequest(key), cancellationToken);
        }

        /// <summary>回填短信验证码。</summary>
        public async Task<TaxPortalLoginStatusDto> VerifyAsync(
            TaxPortalSessionKey key,
            string code,
            CancellationToken cancellationToken)
        {
            var request = new VerifyRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Code = code,
            };
            return await PostAsync<TaxPortalLoginStatusDto>("internal/tax/login/verify", request, cancellationToken);
        }

        /// <summary>提交「点选式」图形验证码坐标。</summary>
        public async Task<TaxPortalLoginStatusDto> SubmitCaptcha(
            TaxPortalSessionKey key,
            IReadOnlyList<TaxPortalCaptchaClick>? clicks,
            CancellationToken cancellationToken = default)
        {
            var request = new SubmitCaptchaRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Clicks = clicks,
            };
            return await PostAsync<TaxPortalLoginStatusDto>("internal/tax/login/captcha", request, cancellationToken);
        }

        /// <summary>退出登录：税局服务销毁浏览器上下文，并通知主站作废登录态存档。</summary>
        public async Task LogoutAsync(TaxPortalSessionKey key, CancellationToken cancellationToken = default)
        {
            await PostAsync<object>("internal/tax/logout", KeyRequest(key), cancellationToken);
        }

        /// <summary>
        /// 换取给本机税务助手的一次性票据。票据由税局服务签发也只能由它兑换，
        /// 主站不碰票据内容，只把结果转给网页。
        /// </summary>
        public async Task<TaxPortalBrowserTicketDto?> CreateBrowserSessionTicket(
            TaxPortalSessionKey key,
            string landingUrl,
            CancellationToken cancellationToken)
        {
            var request = new CreateBrowserHandoffRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                LandingUrl = landingUrl,
            };
            using var client = CreateClient();
            using var response = await client.PostAsJsonAsync(
                "internal/tax/browser-session-ticket", request, JsonOptions, cancellationToken);
            // 409 = 服务器上没有可用的税局登录态，交给网页提示「请先重新登录」。
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return null;
            }

            return await ReadAsync<TaxPortalBrowserTicketDto>(response, "internal/tax/browser-session-ticket", cancellationToken);
        }

        /// <summary>本机助手匿名兑换浏览器登录态：主站不暴露税局服务，由这里转一手。</summary>
        public async Task<TaxPortalBrowserHandoffDto?> RedeemBrowserHandoff(
            string? ticket,
            CancellationToken cancellationToken = default)
        {
            using var client = CreateClient();
            using var response = await client.PostAsJsonAsync(
                "internal/tax/handoff/redeem", new RedeemBrowserHandoffRequest { Ticket = ticket }, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.BadRequest)
            {
                return null;
            }

            return await ReadAsync<TaxPortalBrowserHandoffDto>(response, "internal/tax/handoff/redeem", cancellationToken);
        }

        /// <summary>税费种认定取数。</summary>
        public async Task<TaxKindsResultDto> FetchTaxKindsAsync(
            TaxPortalSessionKey key,
            TaxKindProfileDto profile,
            CancellationToken cancellationToken)
        {
            var request = new FetchTaxKindsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Profile = profile,
            };
            return await PostAsync<TaxKindsResultDto>("internal/tax/tax-kinds", request, cancellationToken);
        }

        /// <summary>申报记录取数（按属期年月）。</summary>
        public async Task<TaxDeclarationsResultDto> FetchDeclarationsAsync(
            TaxPortalSessionKey key,
            int year,
            int month,
            CancellationToken cancellationToken)
        {
            var request = new FetchDeclarationsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Year = year,
                Month = month,
            };
            return await PostAsync<TaxDeclarationsResultDto>("internal/tax/declarations", request, cancellationToken);
        }

        /// <summary>申报表查询取数（按申报日期区间）。</summary>
        public async Task<TaxDeclarationsResultDto> FetchDeclarationReportsAsync(
            TaxPortalSessionKey key,
            DateOnly declareFrom,
            DateOnly declareTo,
            CancellationToken cancellationToken)
        {
            var request = new FetchDeclarationReportsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                DeclareFrom = declareFrom,
                DeclareTo = declareTo,
            };
            return await PostAsync<TaxDeclarationsResultDto>(
                "internal/tax/declaration-reports", request, cancellationToken);
        }

        /// <summary>未申报情况探查。</summary>
        public async Task<TaxDeclarationsResultDto> ProbeUndeclaredAsync(
            TaxPortalSessionKey key,
            CancellationToken cancellationToken)
        {
            return await PostAsync<TaxDeclarationsResultDto>(
                "internal/tax/probe-undeclared", KeyRequest(key), cancellationToken);
        }

        /// <summary>缴款信息取数。</summary>
        public async Task<TaxPaymentsResultDto> FetchPaymentsAsync(
            TaxPortalSessionKey key,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken)
        {
            var request = new FetchPaymentsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                From = from,
                To = to,
            };
            return await PostAsync<TaxPaymentsResultDto>("internal/tax/payments", request, cancellationToken);
        }

        /// <summary>应缴税款取数。</summary>
        public async Task<TaxPayablesResultDto> FetchPayablesAsync(
            TaxPortalSessionKey key,
            int year,
            int month,
            CancellationToken cancellationToken)
        {
            var request = new FetchPayablesRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Year = year,
                Month = month,
            };
            return await PostAsync<TaxPayablesResultDto>("internal/tax/payables", request, cancellationToken);
        }

        /// <summary>已开具完税证明取数。</summary>
        public async Task<TaxCertificatesResultDto> FetchIssuedCertificatesAsync(
            TaxPortalSessionKey key,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken)
        {
            var request = new FetchIssuedCertificatesRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                From = from,
                To = to,
            };
            return await PostAsync<TaxCertificatesResultDto>("internal/tax/certificates", request, cancellationToken);
        }

        /// <summary>发起个税（自然人电子税务局）登录。</summary>
        public async Task<TaxPortalLoginStatusDto> StartIitLogin(
            TaxPortalSessionKey key,
            string mode,
            string account,
            string password,
            CancellationToken cancellationToken = default)
        {
            var request = new StartIitLoginRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Mode = mode,
                Account = account,
                Password = password,
            };
            return await PostAsync<TaxPortalLoginStatusDto>("internal/tax/iit/login", request, cancellationToken);
        }

        /// <summary>回填个税登录的短信验证码。</summary>
        public async Task<TaxPortalLoginStatusDto> VerifyIitAsync(
            TaxPortalSessionKey key,
            string code,
            CancellationToken cancellationToken)
        {
            var request = new VerifyRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Code = code,
            };
            return await PostAsync<TaxPortalLoginStatusDto>("internal/tax/iit/login/verify", request, cancellationToken);
        }

        /// <summary>个税人员报送取数。</summary>
        public async Task<TaxIitPersonnelResultDto> FetchIitPersonnelAsync(
            TaxPortalSessionKey key,
            string companyName,
            CancellationToken cancellationToken)
        {
            var request = new FetchIitPersonnelRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                CompanyName = companyName,
            };
            return await PostAsync<TaxIitPersonnelResultDto>("internal/tax/iit/personnel", request, cancellationToken);
        }

        /// <summary>个税专项附加扣除取数。</summary>
        public async Task<TaxIitDeductionResultDto> FetchIitDeductionsAsync(
            TaxPortalSessionKey key,
            string companyName,
            CancellationToken cancellationToken)
        {
            var request = new FetchIitDeductionsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                CompanyName = companyName,
            };
            return await PostAsync<TaxIitDeductionResultDto>("internal/tax/iit/deductions", request, cancellationToken);
        }

        /// <summary>个税申报记录取数。</summary>
        public async Task<TaxIitFilingResultDto> FetchIitFilingsAsync(
            TaxPortalSessionKey key,
            string companyName,
            string? start,
            string? end,
            CancellationToken cancellationToken)
        {
            var request = new FetchIitFilingsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                CompanyName = companyName,
                Start = start,
                End = end,
            };
            return await PostAsync<TaxIitFilingResultDto>("internal/tax/iit/filings", request, cancellationToken);
        }

        /// <summary>个税缴税记录取数。</summary>
        public async Task<TaxIitPaymentResultDto> FetchIitPaymentsAsync(
            TaxPortalSessionKey key,
            string companyName,
            string? dateField,
            string? start,
            string? end,
            CancellationToken cancellationToken)
        {
            var request = new FetchIitPaymentsRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                CompanyName = companyName,
                DateField = dateField,
                Start = start,
                End = end,
            };
            return await PostAsync<TaxIitPaymentResultDto>("internal/tax/iit/payments", request, cancellationToken);
        }

        /// <summary>一键取票：只负责把票取回来，落库仍由主站的 Invoices 模块完成。</summary>
        public async Task<TaxInvoiceFetchResultDto> FetchInvoicesAsync(
            TaxPortalSessionKey key,
            string ownTaxpayerNumber,
            DateOnly start,
            DateOnly end,
            CancellationToken cancellationToken)
        {
            var request = new FetchInvoicesRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                OwnTaxpayerNumber = ownTaxpayerNumber,
                Start = start,
                End = end,
            };
            return await PostAsync<TaxInvoiceFetchResultDto>("internal/tax/invoices", request, cancellationToken);
        }

        /// <summary>诊断：个税页面加解密路径探查。</summary>
        public async Task<object> DebugIitPlainAsync(
            TaxPortalSessionKey key,
            string companyName,
            string? menu,
            CancellationToken cancellationToken)
        {
            var request = new DebugIitPlainRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                CompanyName = companyName,
                Menu = menu,
            };
            return await PostAsync<object>("internal/tax/debug/iit-plain", request, cancellationToken);
        }

        /// <summary>诊断：按菜单文字逐步点击税局页面。</summary>
        public async Task<object> ExploreAsync(
            TaxPortalSessionKey key,
            ExploreRequest? request,
            CancellationToken cancellationToken)
        {
            var envelope = new ExploreGatewayRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Request = request,
            };
            return await PostAsync<object>("internal/tax/debug/explore", envelope, cancellationToken);
        }

        /// <summary>诊断：抓取取票接口报文。</summary>
        public async Task<object> DebugInvoiceQueryAsync(
            TaxPortalSessionKey key,
            DateOnly start,
            DateOnly end,
            CancellationToken cancellationToken,
            bool resetFilters = false)
        {
            var request = new DebugInvoiceQueryRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                Start = start,
                End = end,
                ResetFilters = resetFilters,
            };
            return await PostAsync<object>("internal/tax/debug/invoice-query", request, cancellationToken);
        }

        private static SessionKeyRequest KeyRequest(TaxPortalSessionKey key) => new()
        {
            AccountSetId = key.AccountSetId,
            UserId = key.UserId,
            Kind = key.Kind,
        };

        private async Task<T> PostAsync<T>(string path, object body, CancellationToken cancellationToken)
        {
            using var client = CreateClient();
            using var response = await client.PostAsJsonAsync(path, body, JsonOptions, cancellationToken);
            return await ReadAsync<T>(response, path, cancellationToken);
        }

        private async Task<T> ReadAsync<T>(HttpResponseMessage response, string path, CancellationToken cancellationToken)
        {
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadFailureDetail(response, cancellationToken);
                _logger.LogWarning("税局服务 {Path} 返回 {Status}：{Detail}", path, (int)response.StatusCode, detail);
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                    ? $"税局服务调用失败（HTTP {(int)response.StatusCode}）。"
                    : detail);
            }

            if (typeof(T) == typeof(object))
            {
                // 诊断类接口返回的是任意 JSON 结构，原样透出给页面。
                var node = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
                return (T)(object)node;
            }

            var payload = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
            if (payload is null)
            {
                throw new InvalidOperationException("税局服务返回了空响应。");
            }

            return payload;
        }

        /// <summary>
        /// 取失败响应里的中文提示。税局服务用 Problem Details 兜底，也可能是自定义的 { message }，
        /// 两种都试一遍，取不到就回空串由调用方给通用文案。
        /// </summary>
        private static async Task<string> ReadFailureDetail(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
            {
                return string.Empty;
            }

            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                foreach (var name in new[] { "message", "detail", "title" })
                {
                    if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                    {
                        return value.GetString() ?? string.Empty;
                    }
                }
            }
            catch (JsonException)
            {
                // 非 JSON（网关超时页等）不展开，交给通用文案。
            }

            return string.Empty;
        }
    }
}
