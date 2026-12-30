/**
 * 管理后台 chunk：仅系统管理员可见的平台级页面。
 * 仅供 router 动态 import，禁止静态引入。
 */
export { default as Users } from "@/pages/settings/users";
export { default as Announcements } from "@/pages/admin/announcements";
export { default as AdminTickets } from "@/pages/admin/tickets";
export { default as AdminTicketDetail } from "@/pages/admin/tickets/detail";
export { default as AdminErrorLogs } from "@/pages/admin/error-logs";
export { default as Insights } from "@/pages/admin/insights";
