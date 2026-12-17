import { useState } from "react";
import { NotificationIcon } from "tdesign-icons-react";
import { Badge, Button, Modal, Popover } from "antd";

import { useAnnouncements } from "@/lib/announcements";
import type { ActiveAnnouncementDto } from "@/api/announcements";
import { cn } from "@/lib/utils";

/** 公告发布时间：只到日，够用且紧凑。 */
function formatDate(iso?: string | null): string {
    if (!iso) return "";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "";
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/**
 * 右上角公告栏：铃铛带未读红点，下拉列出当前生效的公告，未读加粗带圆点，点开查看正文并标记已读。
 */
export function AnnouncementBell() {
    const { bell, bellUnread, markRead } = useAnnouncements();
    const [detail, setDetail] = useState<ActiveAnnouncementDto | null>(null);

    const openDetail = (item: ActiveAnnouncementDto) => {
        setDetail(item);
        if (!item.isRead) markRead(item.id);
    };

    const panel = (
        <div className="flex w-[320px] flex-col">
            <div className="flex items-center justify-between border-b border-(--pk-border) px-3 py-2">
                <span className="text-[13px] font-medium text-(--pk-text)">公告</span>
                {bellUnread > 0 && <span className="text-[12px] text-(--pk-brand-text)">{bellUnread} 条未读</span>}
            </div>
            <div className="menu-slim-scrollbar max-h-[360px] overflow-y-auto">
                {bell.length === 0 ? (
                    <div className="px-3 py-8 text-center text-[13px] text-(--pk-text-2)">暂无公告</div>
                ) : (
                    bell.map((item) => (
                        <button
                            key={item.id}
                            type="button"
                            onClick={() => openDetail(item)}
                            className="flex w-full cursor-pointer items-start gap-2 border-b border-(--pk-border) px-3 py-2.5 text-left last:border-b-0 hover:bg-(--pk-gray-bg)"
                        >
                            <span
                                className={cn(
                                    "mt-1.5 size-2 shrink-0 rounded-full",
                                    item.isRead ? "bg-transparent" : "bg-(--pk-red)",
                                )}
                            />
                            <span className="min-w-0 flex-1">
                                <span
                                    className={cn(
                                        "block truncate text-[13px]",
                                        item.isRead ? "text-(--pk-text-2)" : "font-medium text-(--pk-text)",
                                    )}
                                >
                                    {item.title}
                                </span>
                                <span className="mt-0.5 block text-[11px] text-(--pk-text-2)">{formatDate(item.createdAt)}</span>
                            </span>
                        </button>
                    ))
                )}
            </div>
        </div>
    );

    return (
        <>
            <Popover
                trigger="click"
                placement="bottomRight"
                arrow={false}
                content={panel}
                styles={{ content: { padding: 0 } }}
                getPopupContainer={(node) => (node.closest(".parking-shell") as HTMLElement) ?? document.body}
            >
                <span>
                    <Badge count={bellUnread} size="small" offset={[2, 2]}>
                        <Button type="text" icon={<NotificationIcon />}>
                            公告
                        </Button>
                    </Badge>
                </span>
            </Popover>
            <Modal
                open={detail !== null}
                title={detail?.title}
                onCancel={() => setDetail(null)}
                footer={
                    <Button type="primary" onClick={() => setDetail(null)}>
                        关闭
                    </Button>
                }
                centered
                width={520}
            >
                <div className="max-h-[55vh] overflow-y-auto whitespace-pre-wrap text-[14px] leading-7 text-(--pk-text)">
                    {detail?.content}
                </div>
            </Modal>
        </>
    );
}
