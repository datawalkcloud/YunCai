import { useCallback, useEffect, useState } from "react";
import { Button, Card, Empty, Space, Spin, Tag, message } from "antd";
import { ArrowLeftIcon } from "tdesign-icons-react";
import { useNavigate, useParams } from "react-router";

import { useAuth } from "@/auth/AuthContext";
import { useTicketUnread } from "@/lib/ticket-unread";
import { TicketComposer } from "@/components/tickets/composer";
import { TicketStatusBadge } from "@/components/tickets/status-badge";
import { Thread } from "@/components/tickets/thread";
import {
    adminCloseTicket,
    adminGetRequesterHistory,
    adminGetTicket,
    adminReplyTicket,
    adminStartTicket,
    CATEGORY_LABELS,
    makeAttachmentLoader,
    STATUS_LABELS,
    TicketSenderType,
    TicketStatus,
    type TicketAdminDto,
    type TicketHistoryItemDto,
} from "@/api/tickets";
import { RequesterPanel } from "./components/requester-panel";

const fmt = (v: string) => new Date(v).toLocaleDateString("zh-CN");

/**
 * 管理端工单详情：左侧对话处理，右侧提交人资料 + 历史工单。
 * 打开详情不会标记提交人已读（不调用用户端接口），管理员以管理端身份回复与流转状态。
 */
export default function AdminTicketDetailPage() {
    const { ticketId } = useParams();
    const navigate = useNavigate();
    const { token, user } = useAuth();
    const { refresh: refreshBadge } = useTicketUnread();

    const [loading, setLoading] = useState(true);
    const [detail, setDetail] = useState<TicketAdminDto | null>(null);
    const [history, setHistory] = useState<TicketHistoryItemDto[]>([]);
    const [sending, setSending] = useState(false);

    const loadAttachment = useCallback(
        (attachmentId: string) =>
            token && ticketId ? makeAttachmentLoader(token, "admin", ticketId)(attachmentId) : Promise.reject(new Error("未登录")),
        [token, ticketId],
    );

    const load = useCallback(async () => {
        if (!token || !ticketId) return;
        setLoading(true);
        try {
            const d = await adminGetTicket(token, ticketId);
            setDetail(d);
            setHistory(await adminGetRequesterHistory(token, ticketId, 5));
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "加载失败");
            setDetail(null);
        } finally {
            setLoading(false);
        }
    }, [token, ticketId]);

    useEffect(() => {
        void load();
    }, [load]);

    const backToList = () => navigate("/admin/tickets");

    const handleSend = async (content: string, images: File[]) => {
        if (!token || !ticketId) return;
        setSending(true);
        try {
            await adminReplyTicket(token, ticketId, content, images);
            message.success("已回复");
            await load();
            refreshBadge();
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "发送失败");
        } finally {
            setSending(false);
        }
    };

    const act = async (fn: (t: string, id: string) => Promise<unknown>, tip: string) => {
        if (!token || !ticketId) return;
        try {
            await fn(token, ticketId);
            message.success(tip);
            await load();
            refreshBadge();
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "操作失败");
        }
    };

    if (!user?.isSystemAdmin) {
        return (
            <div className="p-4">
                <Empty description="仅系统管理员可以处理工单" />
            </div>
        );
    }

    if (loading) {
        return (
            <div className="flex min-h-[40vh] items-center justify-center">
                <Spin />
            </div>
        );
    }

    if (!detail) {
        return (
            <div className="p-4">
                <Button icon={<ArrowLeftIcon />} onClick={backToList}>
                    返回工单列表
                </Button>
                <div className="mt-6 text-center text-gray-500">工单不存在或无权查看</div>
            </div>
        );
    }

    const openable = detail.status !== TicketStatus.Closed;

    return (
        <div className="flex flex-col gap-4 lg:flex-row lg:items-start">
            {/* 左：对话与处理 */}
            <div className="min-w-0 flex-1">
                <Card
                    title={
                        <Space>
                            <Button type="text" icon={<ArrowLeftIcon />} onClick={backToList} aria-label="返回" />
                            <span>{detail.title}</span>
                            <TicketStatusBadge status={detail.status} />
                            <span className="text-xs font-normal text-gray-400">{CATEGORY_LABELS[detail.category]}</span>
                        </Space>
                    }
                    extra={
                        openable && (
                            <Space>
                                {detail.status === TicketStatus.Pending && (
                                    <Button onClick={() => void act(adminStartTicket, "已标记处理中")}>标记处理中</Button>
                                )}
                                <Button danger onClick={() => void act(adminCloseTicket, "已关闭")}>
                                    关闭工单
                                </Button>
                            </Space>
                        )
                    }
                >
                    <div className="mb-3 text-xs text-gray-400">
                        工单 #{detail.id.slice(0, 8)} · 提交时间 {new Date(detail.createdAt).toLocaleString("zh-CN")}
                        {detail.userDisplayName ? ` · 提交人 ${detail.userDisplayName}` : ""}
                    </div>

                    <Thread record={detail} me={TicketSenderType.Admin} loadAttachment={loadAttachment} />

                    <div className="mt-4 border-t border-gray-100 pt-4">
                        {openable ? (
                            <TicketComposer
                                placeholder="输入回复内容，回车发送 / Shift+回车换行"
                                submitLabel="回复"
                                sending={sending}
                                onSend={handleSend}
                            />
                        ) : (
                            <div className="text-center text-sm text-gray-400">该工单已关闭</div>
                        )}
                    </div>
                </Card>
            </div>

            {/* 右：提交人资料 + 历史工单，合为一张卡片、中间分隔线衔接，不留空隙 */}
            <div className="w-full shrink-0 lg:w-[340px]">
                <Card size="small" styles={{ body: { padding: 0 } }}>
                    <div className="border-b border-gray-100 px-4 py-3 text-sm font-medium">提交人信息</div>
                    <div className="px-4 py-3">
                        <RequesterPanel ticketId={detail.id} />
                    </div>

                    <div className="flex items-center justify-between border-t border-gray-100 px-4 py-3">
                        <span className="text-sm font-medium">历史工单</span>
                        <span className="text-xs text-(--muted-foreground)">最近 5 条（不含当前）</span>
                    </div>
                    <div className="px-4 pb-2">
                        {history.length === 0 ? (
                            <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="无其它工单" />
                        ) : (
                            <div className="divide-y divide-gray-100">
                                {history.map((h) => (
                                    <div
                                        key={h.id}
                                        className="flex cursor-pointer items-center justify-between gap-2 py-2 hover:bg-gray-50"
                                        onClick={() => navigate(`/admin/tickets/${h.id}`)}
                                    >
                                        <span className="min-w-0 flex-1 truncate text-sm">{h.title}</span>
                                        <Space size={6}>
                                            <span className="text-xs text-gray-400">{fmt(h.createdAt)}</span>
                                            <Tag>{STATUS_LABELS[h.status]}</Tag>
                                        </Space>
                                    </div>
                                ))}
                            </div>
                        )}
                    </div>
                </Card>
            </div>
        </div>
    );
}
