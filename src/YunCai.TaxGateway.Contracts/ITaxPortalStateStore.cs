namespace YunCai.TaxGateway.Contracts
{
    /// <summary>
    /// 税局登录态的读写出口。数据库只属于主 API，税局服务不连库：
    /// 浏览器流程里的取回 / 保存 / 作废都经这个接口走内部 HTTP 回调主站，
    /// 其中保存与作废可能发生在登录推进、闲置回收等后台任务里，不在任何请求作用域内。
    /// </summary>
    public interface ITaxPortalStateStore
    {
        Task<TaxPortalPersistedStateDto?> LoadAsync(TaxPortalSessionKey key, CancellationToken cancellationToken = default);

        Task SaveAsync(
            TaxPortalSessionKey key,
            string storageState,
            string homeUrl,
            CancellationToken cancellationToken = default);

        Task DeleteAsync(TaxPortalSessionKey key, CancellationToken cancellationToken = default);
    }
}
