namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>
    /// 账套复制模式。
    /// <list type="bullet">
    /// <item><description>基础资料：科目体系与各类配置、模板，不含期初与历史业务数据。</description></item>
    /// <item><description>带期初：在基础资料之上，一并复制科目期初与资金账户期初；沿用源账套启用期间，保证期初口径不变。</description></item>
    /// <item><description>完整：再带上历史凭证、资金流水、发票、资产、工资等全部业务数据与结转 / 结账进度。</description></item>
    /// </list>
    /// 三种模式都不复制成员、角色、税局登录凭据与操作日志。
    /// </summary>
    public enum AccountSetCopyMode
    {
        /// <summary>基础资料复制。</summary>
        Basic = 1,

        /// <summary>带期初复制。</summary>
        WithOpening = 2,

        /// <summary>完整复制。</summary>
        Full = 3,
    }
}
