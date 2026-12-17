import { apiRequest } from "./request";

// 用 `as const` 对象 + 派生类型替代 enum（项目 tsconfig 开了 erasableSyntaxOnly，enum 属不可擦除语法）。
// 数值与后端同名枚举严格对齐。

/** 工单分类（与后端 TicketCategory 对齐）。 */
export const TicketCategory = {
    Feature: 0,
    Bug: 1,
    Question: 2,
    Other: 3,
} as const;
export type TicketCategory = (typeof TicketCategory)[keyof typeof TicketCategory];

/** 工单状态。 */
export const TicketStatus = {
    Pending: 0,
    InProgress: 1,
    Replied: 2,
    Closed: 3,
} as const;
export type TicketStatus = (typeof TicketStatus)[keyof typeof TicketStatus];

export const CATEGORY_LABELS: Record<TicketCategory, string> = {
    [TicketCategory.Feature]: "功能需求",
    [TicketCategory.Bug]: "问题反馈",
    [TicketCategory.Question]: "使用咨询",
    [TicketCategory.Other]: "其他",
};

export const STATUS_LABELS: Record<TicketStatus, string> = {
    [TicketStatus.Pending]: "待处理",
    [TicketStatus.InProgress]: "处理中",
    [TicketStatus.Replied]: "已回复",
    [TicketStatus.Closed]: "已关闭",
};

/** 对话消息发送方（与后端 TicketSenderType 对齐）。 */
export const TicketSenderType = {
    User: 0,
    Admin: 1,
} as const;
export type TicketSenderType = (typeof TicketSenderType)[keyof typeof TicketSenderType];

export interface TicketAttachmentDto {
    id: string;
    fileName: string;
    contentType: string;
    sizeBytes: number;
}

export interface TicketMessageDto {
    sender: TicketSenderType;
    content: string;
    createdAt: string;
    attachments: TicketAttachmentDto[];
}

export interface TicketDto {
    id: string;
    title: string;
    description: string;
    category: TicketCategory;
    status: TicketStatus;
    messages: TicketMessageDto[];
    createdAt: string;
    updatedAt: string;
}

export interface TicketAdminDto extends TicketDto {
    userId: string;
    userDisplayName: string | null;
}

/** 管理端列表项：轻量投影，不含完整对话。 */
export interface TicketAdminListItemDto {
    id: string;
    title: string;
    category: TicketCategory;
    status: TicketStatus;
    userId: string;
    userDisplayName: string | null;
    messageCount: number;
    createdAt: string;
    updatedAt: string;
    /** 最近一条尚未回复的用户消息时间；用于估算等待时长。 */
    waitSince: string | null;
}

/** 管理端状态统计卡片。 */
export interface TicketAdminSummaryDto {
    pending: number;
    inProgress: number;
    replied: number;
    closed: number;
    total: number;
}

/** 管理端提交人资料（手机号脱敏；完整号码走单独接口）。 */
export interface TicketRequesterDto {
    userId: string;
    displayName: string;
    maskedPhone: string | null;
    isActive: boolean;
    isSystemAdmin: boolean;
    createdAt: string;
    lastLoginAt: string | null;
    totalTicketCount: number;
    openTicketCount: number;
}

/** 提交人历史工单条目。 */
export interface TicketHistoryItemDto {
    id: string;
    title: string;
    status: TicketStatus;
    createdAt: string;
    updatedAt: string;
}

/** 通用分页结果。 */
export interface PagedResult<T> {
    items: T[];
    total: number;
    page: number;
    pageSize: number;
}

export interface CreateTicketRequest {
    title: string;
    description: string;
    category: TicketCategory;
}

/** 提交工单，可随帖附带图片（粘贴/上传）。走 multipart。 */
export function createTicket(
    token: string,
    data: CreateTicketRequest,
    files: File[] = [],
): Promise<TicketDto> {
    return apiUpload<TicketDto>("/tickets", token, "POST", [
        ["title", data.title],
        ["description", data.description],
        ["category", String(data.category)],
    ], files);
}

export function listMyTickets(token: string): Promise<TicketDto[]> {
    return apiRequest("/tickets", token);
}

export function getTicket(token: string, id: string): Promise<TicketDto> {
    return apiRequest(`/tickets/${id}`, token);
}

export function adminListTickets(token: string, status?: TicketStatus): Promise<TicketAdminDto[]> {
    const query = status !== undefined ? `?status=${status}` : "";
    return apiRequest(`/admin/tickets${query}`, token);
}

export function adminGetTicket(token: string, id: string): Promise<TicketAdminDto> {
    return apiRequest(`/admin/tickets/${id}`, token);
}

/** 管理员回复工单，可随回复附带图片（粘贴/上传）。走 multipart：content 字段 + files。 */
export function adminReplyTicket(
    token: string,
    id: string,
    content: string,
    files: File[] = [],
): Promise<TicketAdminDto> {
    return apiUpload<TicketAdminDto>(`/admin/tickets/${id}/reply`, token, "PUT", [["content", content]], files);
}

/** 用户在工单里追问 / 补充，可随消息附带图片（multipart）。 */
export function sendTicketMessage(
    token: string,
    id: string,
    content: string,
    files: File[] = [],
): Promise<TicketDto> {
    return apiUpload<TicketDto>(`/tickets/${id}/messages`, token, "POST", [["content", content]], files);
}

/**
 * 拉取工单消息里的图片字节（带 Bearer），返回对象 URL；调用方负责 revoke。
 * `kind` 决定走用户端还是管理端接口——用户端始终按本人归属校验，管理端按 SystemAdmin 策略放行。
 */
export async function fetchTicketAttachmentUrl(
    token: string,
    kind: "user" | "admin",
    ticketId: string,
    attachmentId: string,
): Promise<string> {
    const base = kind === "admin"
        ? `/admin/tickets/${ticketId}/attachments/${attachmentId}`
        : `/tickets/${ticketId}/attachments/${attachmentId}`;
    const res = await fetch(`/api${base}`, { headers: { Authorization: `Bearer ${token}` } });
    if (!res.ok) throw new Error("图片加载失败");
    return URL.createObjectURL(await res.blob());
}

/** 供共享对话组件使用的附件加载器：绑定 token / 工单 / 端身份，组件无需感知 isSystemAdmin。 */
export function makeAttachmentLoader(
    token: string,
    kind: "user" | "admin",
    ticketId: string,
): (attachmentId: string) => Promise<string> {
    return (attachmentId) => fetchTicketAttachmentUrl(token, kind, ticketId, attachmentId);
}

/** multipart 上传封装：字段 + files；不设 Content-Type（交给浏览器带 boundary），错误体沿用 { message }。 */
async function apiUpload<T>(
    path: string,
    token: string,
    method: string,
    fields: [string, string][],
    files: File[],
): Promise<T> {
    const form = new FormData();
    for (const [k, v] of fields) form.append(k, v);
    for (const f of files) form.append("files", f, f.name);

    const res = await fetch(`/api${path}`, {
        method,
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
        body: form,
    });
    if (!res.ok) {
        let message = `请求失败（${res.status}）`;
        try {
            const body = await res.json();
            if (body?.message) message = body.message;
        } catch {
            /* 非 JSON 响应，保留状态码提示 */
        }
        const error = new Error(message) as Error & { status?: number };
        error.status = res.status;
        throw error;
    }
    return (await res.json()) as T;
}

/** 红点汇总：未读回复数 +（管理员）待处理数。 */
export interface TicketSummaryDto {
    userUnread: number;
    adminPending: number | null;
}

export function getTicketSummary(token: string): Promise<TicketSummaryDto> {
    return apiRequest("/tickets/summary", token);
}

export function adminStartTicket(token: string, id: string): Promise<TicketAdminDto> {
    return apiRequest(`/admin/tickets/${id}/start`, token, { method: "PUT" });
}

export function adminCloseTicket(token: string, id: string): Promise<TicketAdminDto> {
    return apiRequest(`/admin/tickets/${id}/close`, token, { method: "PUT" });
}

/** 管理端分页列表：服务端筛选 / 排序 / 分页。 */
export function adminListTicketsPage(
    token: string,
    params: { status?: TicketStatus; category?: TicketCategory; keyword?: string; page?: number; pageSize?: number },
): Promise<PagedResult<TicketAdminListItemDto>> {
    const q = new URLSearchParams();
    if (params.status !== undefined) q.set("status", String(params.status));
    if (params.category !== undefined) q.set("category", String(params.category));
    if (params.keyword?.trim()) q.set("keyword", params.keyword.trim());
    q.set("page", String(params.page ?? 1));
    q.set("pageSize", String(params.pageSize ?? 20));
    return apiRequest(`/admin/tickets/page?${q.toString()}`, token);
}

/** 管理端状态统计（可叠加分类 / 关键词，口径与列表一致）。 */
export function adminTicketSummary(
    token: string,
    params?: { category?: TicketCategory; keyword?: string },
): Promise<TicketAdminSummaryDto> {
    const q = new URLSearchParams();
    if (params?.category !== undefined) q.set("category", String(params.category));
    if (params?.keyword?.trim()) q.set("keyword", params.keyword.trim());
    const qs = q.toString();
    return apiRequest(`/admin/tickets/summary${qs ? `?${qs}` : ""}`, token);
}

/** 按工单反查提交人资料（手机号脱敏）。 */
export function adminGetRequester(token: string, ticketId: string): Promise<TicketRequesterDto> {
    return apiRequest(`/admin/tickets/${ticketId}/requester`, token);
}

/** 授权查看提交人完整手机号。 */
export function adminGetRequesterPhone(token: string, ticketId: string): Promise<{ phone: string }> {
    return apiRequest(`/admin/tickets/${ticketId}/requester/phone`, token);
}

/** 提交人历史工单（排除当前工单）。 */
export function adminGetRequesterHistory(token: string, ticketId: string, limit = 5): Promise<TicketHistoryItemDto[]> {
    return apiRequest(`/admin/tickets/${ticketId}/requester/history?limit=${limit}`, token);
}
