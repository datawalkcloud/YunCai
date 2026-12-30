import { apiRequest } from "./request";

/** 管理后台「错误日志」：数据由后端 Serilog 入库管线写入，这里只读查询。 */

export interface ErrorLogListItem {
    id: string;
    /** UTC 时间（后端落库为 timestamptz）。 */
    loggedAt: string;
    /** Error / Fatal。 */
    level: string;
    /** 消息预览（截断）；完整内容看详情。 */
    messagePreview: string;
    hasException: boolean;
    sourceContext: string | null;
    requestMethod: string | null;
    requestPath: string | null;
    userId: string | null;
    traceId: string | null;
}

export interface ErrorLogDetail extends ErrorLogListItem {
    message: string;
    exception: string | null;
}

interface PagedStub<T> {
    items: T[];
    total: number;
    page: number;
    pageSize: number;
}

export interface ErrorLogPageQuery {
    from?: string;
    to?: string;
    level?: string;
    keyword?: string;
    path?: string;
    page: number;
    pageSize: number;
}

export function fetchErrorLogPage(token: string, query: ErrorLogPageQuery): Promise<PagedStub<ErrorLogListItem>> {
    const q = new URLSearchParams();
    if (query.from) q.set("from", query.from);
    if (query.to) q.set("to", query.to);
    if (query.level) q.set("level", query.level);
    if (query.keyword?.trim()) q.set("keyword", query.keyword.trim());
    if (query.path?.trim()) q.set("path", query.path.trim());
    q.set("page", String(query.page));
    q.set("pageSize", String(query.pageSize));
    return apiRequest(`/admin/error-logs/page?${q.toString()}`, token);
}

export function fetchErrorLogDetail(token: string, id: string): Promise<ErrorLogDetail> {
    return apiRequest(`/admin/error-logs/${id}`, token);
}
