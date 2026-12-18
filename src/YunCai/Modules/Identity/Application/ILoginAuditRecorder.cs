namespace YunCai.Modules.Identity.Application
{
    /// <summary>
    /// 登录审计写入器：把成功登录追加为一条 <c>login_logs</c> 事件。
    /// 只入栈不提交——与调用方（登录处理器）共享同一工作单元，由其 SaveChanges 一并落库，
    /// 写失败随业务事务一起回滚，不会出现「记了登录却没登录成功」的脏数据。
    /// </summary>
    public interface ILoginAuditRecorder
    {
        /// <summary>追加一条登录事件（未提交）。</summary>
        void Record(string userId);
    }
}
