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

export interface TicketMessageDto {
    sender: TicketSenderType;
    content: string;
    createdAt: string;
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

export interface CreateTicketRequest {
    title: string;
    description: string;
    category: TicketCategory;
}

export function createTicket(token: string, data: CreateTicketRequest): Promise<TicketDto> {
    return apiRequest("/tickets", token, {
        method: "POST",
        body: JSON.stringify(data),
    });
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

export function adminReplyTicket(token: string, id: string, content: string): Promise<TicketAdminDto> {
    return apiRequest(`/admin/tickets/${id}/reply`, token, {
        method: "PUT",
        body: JSON.stringify({ content }),
    });
}

/** 用户在工单里追问 / 补充。 */
export function sendTicketMessage(token: string, id: string, content: string): Promise<TicketDto> {
    return apiRequest(`/tickets/${id}/messages`, token, {
        method: "POST",
        body: JSON.stringify({ content }),
    });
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
