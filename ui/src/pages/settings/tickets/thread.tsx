import { TicketSenderType, type TicketAdminDto, type TicketDto, type TicketMessageDto } from "@/api/tickets";

const fmt = (v: string) => new Date(v).toLocaleString("zh-CN");

/**
 * 工单对话线程：开帖描述（视为提交人首条）+ 后续消息。
 * `me` 决定气泡左右：自己靠左（灰），对方靠右（绿）。列表页与详情页共用。
 */
export function Thread({ record, me }: { record: TicketDto | TicketAdminDto; me: TicketSenderType }) {
    const items: { sender: TicketSenderType; content: string; time: string }[] = [
        { sender: TicketSenderType.User, content: record.description, time: record.createdAt },
        ...(record.messages ?? []).map((m: TicketMessageDto) => ({
            sender: m.sender,
            content: m.content,
            time: m.createdAt,
        })),
    ];
    return (
        <div className="space-y-3 py-1">
            {items.map((it, i) => {
                const isMe = it.sender === me;
                const label =
                    it.sender === TicketSenderType.Admin ? "管理员" : isMe ? "我" : "提交人";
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
                            </div>
                        </div>
                    </div>
                );
            })}
        </div>
    );
}
