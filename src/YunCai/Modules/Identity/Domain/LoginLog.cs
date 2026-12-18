namespace YunCai.Modules.Identity.Domain
{
    /// <summary>
    /// 登录审计事件：每次成功登录（密码 / 验证码 / 注册即登录）留一行，平台级、不挂账套。
    /// 只增不改不删；运营报表的「活跃 / 留存 / 粘性」以它为严格登录口径的数据源。
    /// </summary>
    public class LoginLog
    {
        public LoginLog(Guid id, string userId, DateTime time)
        {
            Id = id;
            UserId = userId;
            Time = time;
        }

        /// <summary>事件标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>登录用户标识。</summary>
        public string UserId { get; private set; } = null!;

        /// <summary>登录时间（UTC）。</summary>
        public DateTime Time { get; private set; }
    }
}
