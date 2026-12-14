using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Options;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Tickets.Domain;

namespace YunCai.Modules.Tickets.Application;

public sealed class TicketService
{
    private readonly ITicketRepository _tickets;
    private readonly IUserRepository _users;
    private readonly HttpClient _httpClient;
    private readonly TicketOptions _options;
    private readonly ILogger<TicketService> _logger;

    public TicketService(
        ITicketRepository tickets,
        IUserRepository users,
        IHttpClientFactory httpClientFactory,
        IOptions<TicketOptions> options,
        ILogger<TicketService> logger)
    {
        _tickets = tickets;
        _users = users;
        _httpClient = httpClientFactory.CreateClient();
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>用户提交工单。</summary>
    public TicketDto Create(string userId, CreateTicketRequest request)
    {
        var ticket = Ticket.Create(userId, request.Title, request.Description, request.Category);
        _tickets.Add(ticket);
        _tickets.SaveChanges();

        // 同步取好提交人名再异步推送：TicketService 是 Scoped，请求结束 scope 即释放，
        // 不能在 fire-and-forget 的续体里再访问 DbContext。HttpClient（工厂产出）不被 DI 回收，可安全延后使用。
        var displayName = _users.FindById(userId)?.DisplayName ?? userId;
        var sb = new StringBuilder();
        sb.AppendLine("## 新工单");
        sb.AppendLine($"**标题**：{Escape(ticket.Title)}");
        sb.AppendLine($"**分类**：{CategoryName(ticket.Category)}");
        sb.AppendLine($"**提交人**：{Escape(displayName)}");
        sb.AppendLine($"**内容**：{Escape(ticket.Description)}");
        _ = PushAsync(sb.ToString());

        return ToDto(ticket);
    }

    /// <summary>查看自己的工单列表。</summary>
    public IReadOnlyList<TicketDto> GetMyTickets(string userId)
        => _tickets.GetByUser(userId).Select(ToDto).ToList();

    /// <summary>查看单个工单详情（校验归属）；提交人打开即标记已读。</summary>
    public TicketDto? GetTicket(Guid id, string userId)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null || ticket.UserId != userId) return null;

        ticket.MarkRead();
        _tickets.SaveChanges();
        return ToDto(ticket);
    }

    /// <summary>用户在工单里追问 / 补充。</summary>
    public TicketDto? AddUserMessage(Guid id, string userId, string content)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null || ticket.UserId != userId) return null;

        ticket.UserFollowUp(content);
        _tickets.SaveChanges();
        return ToDto(ticket);
    }

    /// <summary>管理员查看所有工单。</summary>
    public IReadOnlyList<TicketAdminDto> GetAll(TicketStatus? status = null)
    {
        var list = _tickets.GetAll(status);
        return list.Select(t =>
        {
            var user = _users.FindById(t.UserId);
            return ToAdminDto(t, user?.DisplayName);
        }).ToList();
    }

    /// <summary>管理员查看单个工单详情（不限归属）。</summary>
    public TicketAdminDto? GetTicketAdmin(Guid id)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null) return null;
        var user = _users.FindById(ticket.UserId);
        return ToAdminDto(ticket, user?.DisplayName);
    }

    /// <summary>管理员回复工单（追加一条管理员消息）。</summary>
    public TicketAdminDto? Reply(Guid id, string content)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null) return null;

        ticket.AdminReply(content);
        _tickets.SaveChanges();

        var user = _users.FindById(ticket.UserId);
        var displayName = user?.DisplayName ?? ticket.UserId;
        var sb = new StringBuilder();
        sb.AppendLine("## 工单已回复");
        sb.AppendLine($"**标题**：{Escape(ticket.Title)}");
        sb.AppendLine($"**提交人**：{Escape(displayName)}");
        sb.AppendLine($"**回复**：{Escape(content)}");
        _ = PushAsync(sb.ToString());

        return ToAdminDto(ticket, user?.DisplayName);
    }

    /// <summary>管理员标记处理中。</summary>
    public TicketAdminDto? StartProgress(Guid id)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null) return null;

        ticket.StartProgress();
        _tickets.SaveChanges();

        var user = _users.FindById(ticket.UserId);
        return ToAdminDto(ticket, user?.DisplayName);
    }

    /// <summary>管理员关闭工单。</summary>
    public TicketAdminDto? Close(Guid id)
    {
        var ticket = _tickets.FindById(id);
        if (ticket == null) return null;

        ticket.Close();
        _tickets.SaveChanges();

        var user = _users.FindById(ticket.UserId);
        return ToAdminDto(ticket, user?.DisplayName);
    }

    private static TicketDto ToDto(Ticket t) => new(
        t.Id, t.Title, t.Description, t.Category, t.Status,
        ToMessages(t), t.CreatedAt, t.UpdatedAt);

    private static TicketAdminDto ToAdminDto(Ticket t, string? displayName) => new(
        t.Id, t.UserId, displayName, t.Title, t.Description, t.Category, t.Status,
        ToMessages(t), t.CreatedAt, t.UpdatedAt);

    private static IReadOnlyList<TicketMessageDto> ToMessages(Ticket t)
        => t.Messages
            .OrderBy(m => m.CreatedAt)
            .Select(m => new TicketMessageDto(m.Sender, m.Content, m.CreatedAt))
            .ToList();

    /// <summary>红点汇总：用户未读回复数；管理员另带回待处理工单数。</summary>
    public TicketSummaryDto GetSummary(string userId, bool isAdmin)
        => new(_tickets.CountUserUnread(userId), isAdmin ? _tickets.CountPending() : null);

    /// <summary>推送 markdown 消息到企业微信群机器人（webhook 未配置则静默跳过）。</summary>
    private async Task PushAsync(string markdownContent)
    {
        if (string.IsNullOrWhiteSpace(_options.Webhook)) return;

        try
        {
            var payload = new { msgtype = "markdown", markdown = new { content = markdownContent + $"\n> {DateTime.Now:yyyy-MM-dd HH:mm:ss}" } };
            using var response = await _httpClient.PostAsJsonAsync(_options.Webhook, payload);
            var body = await response.Content.ReadAsStringAsync();
            // 企业微信成功：{"errcode":0,"errmsg":"ok"}；失败仅记日志，不影响主流程。
            if (!response.IsSuccessStatusCode || !body.Contains("\"errcode\":0", StringComparison.Ordinal))
                _logger.LogWarning("工单通知推送失败：HTTP {Status}，响应 {Body}", (int)response.StatusCode, body);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "工单通知推送异常（不影响主流程）。");
        }
    }

    private static string CategoryName(TicketCategory c) => c switch
    {
        TicketCategory.Feature => "功能需求",
        TicketCategory.Bug => "问题反馈",
        TicketCategory.Question => "使用咨询",
        _ => "其他",
    };

    private static string Escape(string value)
        => value.Replace("*", "＊").Replace("_", "＿").Replace("`", "'").Replace("<", "‹").Replace(">", "›");
}
