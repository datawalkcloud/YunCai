import { useEffect, useMemo, useState } from "react";

import {
    TicketSenderType,
    type TicketAdminDto,
    type TicketAttachmentDto,
    type TicketDto,
    type TicketMessageDto,
} from "@/api/tickets";
import { Lightbox } from "./lightbox";

const fmt = (v: string) => new Date(v).toLocaleString("zh-CN");

/** 缩略图尺寸与加载态样式（灯箱内展示原图）。 */
const thumbCls = "max-h-64 max-w-full rounded border border-gray-200 cursor-zoom-in";

/**
 * 工单对话线程：开帖描述（视为提交人首条）+ 后续消息（含图片附件）。
 * 用户端与管理端共用：
 * - `me` 决定气泡左右：自己靠右（绿），对方靠左（灰）；
 * - `loadAttachment` 由调用方注入（已绑定 token / 工单 / 端身份），组件不感知 isSystemAdmin，
 *   也不自行决定调用哪套接口——彻底避免身份混用。
 * 图片点击后在当前窗口的灯箱内放大查看，可滚轮/方向键翻阅、Esc 关闭。
 */
export function Thread({
    record,
    me,
    loadAttachment,
}: {
    record: TicketDto | TicketAdminDto;
    me: TicketSenderType;
    loadAttachment: (attachmentId: string) => Promise<string>;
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

    // 按对话顺序展平全部图片附件，供灯箱跨消息统一翻阅
    const ordered = useMemo(() => (record.messages ?? []).flatMap((m) => m.attachments ?? []), [record]);

    // 集中拉取各附件的对象 URL（按注入的加载器换 blob），卸载时统一释放
    const [urls, setUrls] = useState<Record<string, string>>({});
    const [failedIds, setFailedIds] = useState<Record<string, boolean>>({});
    useEffect(() => {
        let cancelled = false;
        const created: string[] = [];
        setUrls({});
        setFailedIds({});
        ordered.forEach(async (a) => {
            try {
                const u = await loadAttachment(a.id);
                if (cancelled) {
                    URL.revokeObjectURL(u);
                    return;
                }
                created.push(u);
                setUrls((prev) => ({ ...prev, [a.id]: u }));
            } catch {
                if (!cancelled) setFailedIds((prev) => ({ ...prev, [a.id]: true }));
            }
        });
        return () => {
            cancelled = true;
            created.forEach((u) => URL.revokeObjectURL(u));
        };
    }, [ordered, loadAttachment]);

    // 灯箱：快照当前已加载的图片列表 + 起始索引
    const [lightbox, setLightbox] = useState<{ images: { src: string; alt: string }[]; index: number } | null>(null);
    const openLightbox = (id: string) => {
        const loaded = ordered.filter((x) => urls[x.id]).map((x) => ({ id: x.id, src: urls[x.id], alt: x.fileName }));
        const index = loaded.findIndex((x) => x.id === id);
        if (index >= 0) setLightbox({ images: loaded.map(({ src, alt }) => ({ src, alt })), index });
    };

    return (
        <div className="space-y-3 py-1">
            {items.map((it, i) => {
                const isMe = it.sender === me;
                const label = it.sender === TicketSenderType.Admin ? "管理员" : isMe ? "我" : "提交人";
                return (
                    <div key={i} className={`flex ${isMe ? "justify-end" : "justify-start"}`}>
                        <div className="max-w-[80%]">
                            <div className={`text-xs text-gray-400 mb-0.5 ${isMe ? "text-right" : ""}`}>
                                {label} · {fmt(it.time)}
                            </div>
                            <div
                                className={`whitespace-pre-wrap rounded-md px-3 py-2 text-sm ${
                                    isMe ? "bg-green-50" : "bg-gray-100"
                                }`}
                            >
                                {it.content}
                                {it.attachments.length > 0 && (
                                    <div className={`mt-2 flex flex-wrap gap-2 ${isMe ? "justify-end" : ""}`}>
                                        {it.attachments.map((a) => {
                                            if (failedIds[a.id])
                                                return (
                                                    <div key={a.id} className="text-xs text-gray-400">
                                                        图片加载失败：{a.fileName}
                                                    </div>
                                                );
                                            const u = urls[a.id];
                                            if (!u)
                                                return (
                                                    <div key={a.id} className="text-xs text-gray-400">
                                                        图片加载中…
                                                    </div>
                                                );
                                            return (
                                                <img
                                                    key={a.id}
                                                    src={u}
                                                    alt={a.fileName}
                                                    className={thumbCls}
                                                    onClick={() => openLightbox(a.id)}
                                                />
                                            );
                                        })}
                                    </div>
                                )}
                            </div>
                        </div>
                    </div>
                );
            })}
            {lightbox && (
                <Lightbox
                    images={lightbox.images}
                    index={lightbox.index}
                    onNavigate={(next) => setLightbox((lb) => (lb ? { ...lb, index: next } : lb))}
                    onClose={() => setLightbox(null)}
                />
            )}
        </div>
    );
}
