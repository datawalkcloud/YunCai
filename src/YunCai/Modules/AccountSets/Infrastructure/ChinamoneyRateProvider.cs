using System.Text;
using System.Text.Json;
using YunCai.Modules.AccountSets.Application;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>
    /// 中国外汇交易中心中间价提供者：调用 CcprHisNew 接口拉取指定区间汇率，交给 <see cref="CcprParser"/> 归一。
    /// 用具名 HttpClient（Program.cs 注册），必带 Referer 与 User-Agent；裸域名无解析，URL 已含 www。
    /// </summary>
    public sealed class ChinamoneyRateProvider : IExchangeRateProvider
    {
        /// <summary>具名 HttpClient 名称。</summary>
        public const string HttpClientName = "chinamoney";

        private const string RequestUrl = "https://www.chinamoney.com.cn/ags/ms/cm-u-bk-ccpr/CcprHisNew";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<ChinamoneyRateProvider> _logger;

        public ChinamoneyRateProvider(IHttpClientFactory httpClientFactory, ILogger<ChinamoneyRateProvider> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<IReadOnlyList<ExchangeRateFixing>> GetFixingsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        {
            var http = _httpClientFactory.CreateClient(HttpClientName);

            var payload = JsonSerializer.Serialize(new
            {
                pageNum = 1,
                pageSize = 60,
                startDate = from.ToString("yyyy-MM-dd"),
                endDate = to.ToString("yyyy-MM-dd"),
            });

            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(RequestUrl, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("中间价接口返回非成功状态 {Status}", (int)response.StatusCode);
                throw new HttpRequestException($"中间价接口返回 {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return CcprParser.Parse(json);
        }
    }
}
