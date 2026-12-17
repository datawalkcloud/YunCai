import { useCallback, useEffect, useState } from "react";
import { Button, Card, Space, Spin, message } from "antd";
import { ArrowLeftIcon } from "tdesign-icons-react";
import { useNavigate, useParams } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { useAuth } from "@/auth/AuthContext";
import { useTicketUnread } from "@/lib/ticket-unread";
import { TicketComposer } from "@/components/tickets/composer";
import { TicketStatusBadge } from "@/components/tickets/status-badge";
import { Thread } from "@/components/tickets/thread";
import {
    CATEGORY_LABELS,
    getTicket,
    makeAttachmentLoader,
    sendTicketMessage,
    TicketSenderType,
    TicketStatus,
    type TicketDto,
} from "@/api/tickets";

/**
 * 用户端工单详情（我的工单）。始终以「提交人」身份查看与追问——
 * 即便当前登录用户是系统管理员，在本页也使用普通用户视角，不调用管理端接口。
 */
export default function TicketDetailPage() {
    const { ticketId } = useParams();
    const accountSetId = useCurrentAccountSetId();
    const navigate = useNavigate();
    const { token } = useAuth();
    const { refresh: refreshBadge } = useTicketUnread();

    const [loading, setLoading] = useState(true);
    const [detail, setDetail] = useState<TicketDto | null>(null);
    const [sending, setSending] = useState(false);

    // 附件加载器绑定用户端（kind:"user"），后端按本人归属校验。
    const loadAttachment = useCallback(
        (attachmentId: string) => (token && ticketId ? makeAttachmentLoader(token, "user", ticketId)(attachmentId) : Promise.reject(new Error("未登录"))),
        [token, ticketId],
    );

    const load = useCallback(async () => {
        if (!token || !ticketId) return;
        setLoading(true);
        try {
            setDetail(await getTicket(token, ticketId));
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

    // 打开即标记已读（用户视角），同步刷新全局红点。
    useEffect(() => {
        refreshBadge();
    }, [detail, refreshBadge]);

    const backToList = () => navigate(setPath(accountSetId, "/settings/tickets"));

    const handleSend = async (content: string, images: File[]) => {
        if (!token || !ticketId) return;
        setSending(true);
        try {
            await sendTicketMessage(token, ticketId, content, images);
            message.success("已发送");
            await load();
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "发送失败");
        } finally {
            setSending(false);
        }
    };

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
                    返回列表
                </Button>
                <div className="mt-6 text-center text-gray-500">工单不存在或无权查看</div>
            </div>
        );
    }

    return (
        <div className="p-4">
            <Card
                title={
                    <Space>
                        <Button type="text" icon={<ArrowLeftIcon />} onClick={backToList} aria-label="返回" />
                        <span>{detail.title}</span>
                        <TicketStatusBadge status={detail.status} />
                        <span className="text-xs font-normal text-gray-400">{CATEGORY_LABELS[detail.category]}</span>
                    </Space>
                }
            >
                <div className="mb-3 text-xs text-gray-400">
                    提交时间 {new Date(detail.createdAt).toLocaleString("zh-CN")}
                </div>

                <div className="mx-auto max-w-3xl">
                    <Thread record={detail} me={TicketSenderType.User} loadAttachment={loadAttachment} />
                </div>

                <div className="mx-auto mt-4 max-w-3xl">
                    {detail.status === TicketStatus.Closed ? (
                        <div className="text-center text-sm text-gray-400">该工单已关闭</div>
                    ) : (
                        <TicketComposer
                            placeholder="补充说明或追问，回车发送 / Shift+回车换行"
                            submitLabel="发送"
                            sending={sending}
                            onSend={handleSend}
                        />
                    )}
                </div>
            </Card>
        </div>
    );
}
