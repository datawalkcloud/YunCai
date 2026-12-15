import { useEffect, useState } from "react";

import {
    TicketSenderType,
    fetchTicketAttachmentUrl,
    type TicketAdminDto,
    type TicketAttachmentDto,
    type TicketDto,
    type TicketMessageDto,
} from "@/api/tickets";

const fmt = (v: string) => new Date(v).toLocaleString("zh-CN");

/** 消息图片：按 Bearer 拉 blob 生成对象 URL，卸载时释放。 */
function TicketImage({
    token,
    isAdmin,
    ticketId,
    attachment,
}: {
    token: string;
    isAdmin: boolean;
    ticketId: string;
    attachment: TicketAttachmentDto;
}) {
    const [url, setUrl] = useState("");
    const [failed, setFailed] = useState(false);
    useEffect(() => {
        let revoked = false;
        let objUrl = "";
        fetchTicketAttachmentUrl(token, isAdmin, ticketId, attachment.id)
            .then((u) => {
                if (revoked) {
                    URL.revokeObjectURL(u);
                    return;
                }
                objUrl = u;
                setUrl(u);
            })
            .catch(() => setFailed(true));
        return () => {
            revoked = true;
            if (objUrl) URL.revokeObjectURL(objUrl);
        };
    }, [token, isAdmin, ticketId, attachment.id]);

    if (failed) return <div className="text-xs text-gray-400">图片加载失败：{attachment.fileName}</div>;
    if (!url) return <div className="text-xs text-gray-400">图片加载中…</div>;
    return (
        <a href={url} target="_blank" rel="noreferrer" className="block">
            <img src={url} alt={attachment.fileName} className="max-h-64 max-w-full rounded border border-gray-200" />
        </a>
    );
}

/**
 * 工单对话线程：开帖描述（视为提交人首条）+ 后续消息（含图片附件）。
 * `me` 决定气泡左右：自己靠左（灰），对方靠右（绿）。列表页与详情页共用。
 */
export function Thread({
    record,
    me,
    token,
    isAdmin,
}: {
    record: TicketDto | TicketAdminDto;
    me: TicketSenderType;
    token: string;
    isAdmin: boolean;
}) {
    const items: { sender: TicketSenderType; content: string; time: string; attachments: TicketAttachmentDto[] }[] = [
        { sender: TicketSenderType.User, content: record.description, time: record.createdAt, attachments: [] },
        ...(record.messages ?? []).map((m: TicketMessageDto) => ({
            sender: m.sender,
            content: m.content,
            time: m.createdAt,
            attachments: m.attachments ?? [],
        })),
    ];
    return (
        <div className="space-y-3 py-1">
            {items.map((it, i) => {
                const isMe = it.sender === me;
                const label = it.sender === TicketSenderType.Admin ? "管理员" : isMe ? "我" : "提交人";
                return (
                    <div key={i} className={`flex ${isMe ? "justify-start" : "justify-end"}`}>
                        <div className="max-w-[80%]">
                            <div className={`text-xs text-gray-400 mb-0.5 ${isMe ? "" : "text-right"}`}>
                                {label} · {fmt(it.time)}
                            </div>
                            <div
                                className={`whitespace-pre-wrap rounded-md px-3 py-2 text-sm ${
                                    isMe ? "bg-gray-100" : "bg-green-50"
                                }`}
                            >
                                {it.content}
                                {it.attachments.length > 0 && (
                                    <div className={`mt-2 flex flex-wrap gap-2 ${isMe ? "" : "justify-end"}`}>
                                        {it.attachments.map((a) => (
                                            <TicketImage
                                                key={a.id}
                                                token={token}
                                                isAdmin={isAdmin}
                                                ticketId={record.id}
                                                attachment={a}
                                            />
                                        ))}
                                    </div>
                                )}
                            </div>
                        </div>
                    </div>
                );
            })}
        </div>
    );
}
