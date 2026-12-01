using System.Net.Http.Json;
using YunCai.TaxGateway.Contracts;

namespace YunCai.TaxGateway.Infrastructure
{
    /// <summary>
    /// 登录态存储的远端实现：数据库只属于主 API，税局服务不连库，
    /// 取回 / 保存 / 作废都走内部接口回调主站，请求头带共享密钥。
    /// 这些调用可能发生在后台任务里（登录推进、闲置回收），所以用独立的 HttpClient，
    /// 不复用任何一个 HTTP 请求的作用域。
    /// </summary>
    public sealed class RemoteTaxPortalStateStore : ITaxPortalStateStore
    {
        /// <summary>回写登录态属于旁路操作，给它比页面取数更短的超时，避免拖住浏览器流程。</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

        private readonly HttpClient _http;
        private readonly ILogger<RemoteTaxPortalStateStore> _logger;

        public RemoteTaxPortalStateStore(HttpClient http, IConfiguration config, ILogger<RemoteTaxPortalStateStore> logger)
        {
            var baseUrl = config["TaxGateway:MainApiBaseUrl"];
            var key = config["TaxGateway:InternalKey"];
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("缺少 TaxGateway:MainApiBaseUrl：税局服务需要它把登录态回写给主站。");
            }

            if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
            {
                throw new InvalidOperationException("缺少 TaxGateway:InternalKey（至少 32 位）：内部接口的访问密钥。");
            }

            _http = http;
            _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            _http.Timeout = Timeout;
            _http.DefaultRequestHeaders.TryAddWithoutValidation(TaxGatewayAuth.HeaderName, key);
            _logger = logger;
        }

        public async Task<TaxPortalPersistedStateDto?> LoadAsync(
            TaxPortalSessionKey key,
            CancellationToken cancellationToken = default)
        {
            TaxPortalStateLoadResponse? body;
            try
            {
                var response = await _http.PostAsJsonAsync(
                    "Internal/TaxPortalState/load",
                    new TaxPortalStateLoadRequest { AccountSetId = key.AccountSetId, UserId = key.UserId, Kind = key.Kind },
                    cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("取回税局登录态失败：HTTP {Status}", (int)response.StatusCode);
                    return null;
                }

                body = await response.Content.ReadFromJsonAsync<TaxPortalStateLoadResponse>(cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException
                || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                // 主站没起来只是「没有登录态」，让调用方按未登录回提示，而不是把整个取数请求打成 500。
                _logger.LogWarning(ex, "取回税局登录态时无法连接主站，本次按未登录处理");
                return null;
            }

            return body?.State;
        }

        public async Task SaveAsync(
            TaxPortalSessionKey key,
            string storageState,
            string homeUrl,
            CancellationToken cancellationToken = default)
        {
            var request = new TaxPortalStateSaveRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
                StorageState = storageState,
                HomeUrl = homeUrl,
            };
            try
            {
                var response = await _http.PostAsJsonAsync("Internal/TaxPortalState/save", request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("回写税局登录态失败：HTTP {Status}", (int)response.StatusCode);
                }
            }
            catch (HttpRequestException ex)
            {
                // 回写失败不该让已经跑完的浏览器流程报错：下一次登录或取数会再存一遍。
                _logger.LogWarning(ex, "回写税局登录态时网络异常，本次存档丢弃");
            }
        }

        public async Task DeleteAsync(TaxPortalSessionKey key, CancellationToken cancellationToken = default)
        {
            var request = new TaxPortalStateDeleteRequest
            {
                AccountSetId = key.AccountSetId,
                UserId = key.UserId,
                Kind = key.Kind,
            };
            try
            {
                var response = await _http.PostAsJsonAsync("Internal/TaxPortalState/delete", request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("作废税局登录态失败：HTTP {Status}", (int)response.StatusCode);
                }
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "作废税局登录态时网络异常，主站那一行将由下次登录覆盖");
            }
        }
    }
}
