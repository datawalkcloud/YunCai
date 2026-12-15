import { useCallback, useEffect, useRef, useState } from "react";
import { Button, Card, Input, Space, Spin, Tag, message } from "antd";
import { ArrowLeftIcon } from "tdesign-icons-react";
import { useNavigate, useParams } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { useAuth } from "@/auth/AuthContext";
import { useTicketUnread } from "@/lib/ticket-unread";
import {
    adminCloseTicket,
    adminGetTicket,
    adminReplyTicket,
    adminStartTicket,
    CATEGORY_LABELS,
    getTicket,
    sendTicketMessage,
    STATUS_LABELS,
    TicketSenderType,
    TicketStatus,
    type TicketAdminDto,
    type TicketDto,
} from "@/api/tickets";
import { Thread } from "./thread";

const { TextArea } = Input;

const STATUS_COLORS: Record<TicketStatus, string> = {
    [TicketStatus.Pending]: "orange",
    [TicketStatus.InProgress]: "blue",
    [TicketStatus.Replied]: "green",
    [TicketStatus.Closed]: "default",
};

/** 独立的工单详情 / 处理页：从工单列表点击跳转进来，承载完整对话线程与处理操作。 */
export default function TicketDetailPage() {
    const { ticketId } = useParams();
    const accountSetId = useCurrentAccountSetId();
    const navigate = useNavigate();
    const { token, user } = useAuth();
    const isAdmin = !!user?.isSystemAdmin;
    const { refresh: refreshBadge } = useTicketUnread();

    const [loading, setLoading] = useState(true);
    const [detail, setDetail] = useState<TicketAdminDto | TicketDto | null>(null);
    const [draft, setDraft] = useState("");
    const [sending, setSending] = useState(false);
    const [images, setImages] = useState<File[]>([]);
    const fileInputRef = useRef<HTMLInputElement>(null);

    const load = useCallback(async () => {
        if (!token || !ticketId) return;
        setLoading(true);
        try {
            const d = isAdmin ? await adminGetTicket(token, ticketId) : await getTicket(token, ticketId);
            setDetail(d);
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "加载失败");
            setDetail(null);
        } finally {
            setLoading(false);
        }
    }, [token, ticketId, isAdmin]);

    useEffect(() => {
        load();
    }, [load]);

    // 打开即标记已读（用户视角），同步刷新全局红点。
    useEffect(() => {
        refreshBadge();
    }, [detail, refreshBadge]);

    const backToList = () => navigate(setPath(accountSetId, "/settings/tickets"));

    const MAX_IMAGES = 9;

    const addImages = (files: File[]) => {
        const imgs = files.filter((f) => f.type.startsWith("image/"));
        if (!imgs.length) return;
        setImages((prev) => {
            const next = [...prev, ...imgs];
            if (next.length > MAX_IMAGES) message.warning(`最多 ${MAX_IMAGES} 张图片`);
            return next.slice(0, MAX_IMAGES);
        });
    };

    const onPaste = (e: React.ClipboardEvent) => {
        const files = Array.from(e.clipboardData?.files ?? []);
        if (files.length) {
            e.preventDefault();
            addImages(files);
        }
    };

    const send = async () => {
        if (!token || !ticketId) return;
        const text = draft.trim();
        if (!text && images.length === 0) return message.warning("请输入内容或添加图片");
        setSending(true);
        try {
            if (isAdmin) await adminReplyTicket(token, ticketId, text, images);
            else await sendTicketMessage(token, ticketId, text, images);
            setDraft("");
            setImages([]);
            message.success("已发送");
            load();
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
            load();
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "操作失败");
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

    const adminDto = isAdmin ? (detail as TicketAdminDto) : null;
    const placeholder = isAdmin
        ? "输入回复内容，回车发送 / Shift+回车换行"
        : "补充说明或追问，回车发送 / Shift+回车换行";

    return (
        <div className="p-4">
            <Card
                title={
                    <Space>
                        <Button type="text" icon={<ArrowLeftIcon />} onClick={backToList} aria-label="返回" />
                        <span>{detail.title}</span>
                        <Tag color={STATUS_COLORS[detail.status]}>{STATUS_LABELS[detail.status]}</Tag>
                        <Tag>{CATEGORY_LABELS[detail.category]}</Tag>
                    </Space>
                }
                extra={
                    isAdmin &&
                    detail.status !== TicketStatus.Closed && (
                        <Space>
                            {detail.status === TicketStatus.Pending && (
                                <Button onClick={() => act(adminStartTicket, "已标记处理中")}>标记处理中</Button>
                            )}
                            <Button danger onClick={() => act(adminCloseTicket, "已关闭")}>
                                关闭工单
                            </Button>
                        </Space>
                    )
                }
            >
                <div className="mb-3 text-xs text-gray-400">
                    提交时间 {new Date(detail.createdAt).toLocaleString("zh-CN")}
                    {adminDto?.userDisplayName ? ` · 提交人 ${adminDto.userDisplayName}` : ""}
                </div>

                <div className="mx-auto max-w-3xl">
                    <Thread
                        record={detail}
                        me={isAdmin ? TicketSenderType.Admin : TicketSenderType.User}
                        token={token ?? ""}
                        isAdmin={isAdmin}
                    />
                </div>

                <div className="mx-auto mt-4 max-w-3xl">
                    {detail.status === TicketStatus.Closed && !isAdmin ? (
                        <div className="text-center text-sm text-gray-400">该工单已关闭</div>
                    ) : (
                        <div className="flex flex-col gap-2">
                            {images.length > 0 && (
                                <div className="flex flex-wrap gap-2">
                                    {images.map((f, i) => (
                                        <div key={i} className="relative">
                                            <img
                                                src={URL.createObjectURL(f)}
                                                alt={f.name}
                                                className="h-16 w-16 rounded border border-gray-200 object-cover"
                                            />
                                            <button
                                                type="button"
                                                aria-label="移除图片"
                                                onClick={() => setImages((prev) => prev.filter((_, idx) => idx !== i))}
                                                className="absolute -right-1.5 -top-1.5 flex h-5 w-5 items-center justify-center rounded-full bg-black/60 text-xs text-white"
                                            >
                                                ×
                                            </button>
                                        </div>
                                    ))}
                                </div>
                            )}
                            <div className="flex gap-2">
                                <TextArea
                                    autoSize={{ minRows: 2, maxRows: 6 }}
                                    value={draft}
                                    onChange={(e) => setDraft(e.target.value)}
                                    onPaste={onPaste}
                                    placeholder={`${placeholder}（可直接粘贴图片）`}
                                    maxLength={4000}
                                    onPressEnter={(e) => {
                                        if (!e.shiftKey) {
                                            e.preventDefault();
                                            send();
                                        }
                                    }}
                                />
                                <div className="flex flex-col gap-2">
                                    <Button type="primary" loading={sending} onClick={send}>
                                        {isAdmin ? "回复" : "发送"}
                                    </Button>
                                    <Button onClick={() => fileInputRef.current?.click()}>上传附件</Button>
                                </div>
                            </div>
                            <input
                                ref={fileInputRef}
                                type="file"
                                accept="image/*"
                                multiple
                                className="hidden"
                                onChange={(e) => {
                                    addImages(Array.from(e.target.files ?? []));
                                    e.target.value = "";
                                }}
                            />
                        </div>
                    )}
                </div>
            </Card>
        </div>
    );
}
