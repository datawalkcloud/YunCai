import { Tag } from "antd";

import { STATUS_LABELS, TicketStatus } from "@/api/tickets";

const STATUS_COLORS: Record<TicketStatus, string> = {
    [TicketStatus.Pending]: "orange",
    [TicketStatus.InProgress]: "blue",
    [TicketStatus.Replied]: "green",
    [TicketStatus.Closed]: "default",
};

/** 工单状态标签：用户端与管理端共用，避免各处重复维护颜色映射。 */
export function TicketStatusBadge({ status }: { status: TicketStatus }) {
    return <Tag color={STATUS_COLORS[status]}>{STATUS_LABELS[status]}</Tag>;
}

export { STATUS_COLORS };
