import { useCallback, useEffect, useState } from "react";
import { Badge, Button, Card, Empty, Input, Modal, Segmented, Select, Space, Table, Tag, message } from "antd";
import type { TableColumnsType } from "antd";
import { AddIcon, RefreshIcon } from "tdesign-icons-react";
import { useNavigate } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { useAuth } from "@/auth/AuthContext";
import {
    adminListTickets,
    CATEGORY_LABELS,
    createTicket,
    listMyTickets,
    STATUS_LABELS,
    TicketCategory,
    TicketStatus,
    type TicketAdminDto,
    type TicketDto,
} from "@/api/tickets";

const { TextArea } = Input;

const STATUS_COLORS: Record<TicketStatus, string> = {
    [TicketStatus.Pending]: "orange",
    [TicketStatus.InProgress]: "blue",
    [TicketStatus.Replied]: "green",
    [TicketStatus.Closed]: "default",
};

const fmt = (v: string) => new Date(v).toLocaleString("zh-CN");

export default function TicketsPage() {
    const { token, user } = useAuth();
    const isAdmin = !!user?.isSystemAdmin;
    const accountSetId = useCurrentAccountSetId();
    const navigate = useNavigate();

    const [view, setView] = useState<"mine" | "all">("mine");
    const [loading, setLoading] = useState(false);
    const [myTickets, setMyTickets] = useState<TicketDto[]>([]);
    const [allTickets, setAllTickets] = useState<TicketAdminDto[]>([]);
    const [statusFilter, setStatusFilter] = useState<TicketStatus | undefined>();

    // 新建工单
    const [createOpen, setCreateOpen] = useState(false);
    const [createTitle, setCreateTitle] = useState("");
    const [createDesc, setCreateDesc] = useState("");
    const [createCategory, setCreateCategory] = useState<TicketCategory>(TicketCategory.Feature);
    const [creating, setCreating] = useState(false);

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        try {
            if (view === "mine") {
                setMyTickets(await listMyTickets(token));
            } else {
                setAllTickets(await adminListTickets(token, statusFilter));
            }
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "加载失败");
        } finally {
            setLoading(false);
        }
    }, [token, view, statusFilter]);

    useEffect(() => {
        load();
    }, [load]);

    const openDetail = (id: string) => navigate(setPath(accountSetId, `/settings/tickets/${id}`));

    const handleCreate = async () => {
        if (!token) return;
        const title = createTitle.trim();
        const description = createDesc.trim();
        if (!title) return message.warning("请填写标题");
        if (!description) return message.warning("请填写描述");
        setCreating(true);
        try {
            const created = await createTicket(token, { title, description, category: createCategory });
            message.success("工单已提交");
            setCreateOpen(false);
            setCreateTitle("");
            setCreateDesc("");
            // 提交后直接进详情页，方便继续补充对话。
            openDetail(created.id);
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "提交失败");
        } finally {
            setCreating(false);
        }
    };

    const titleLink = (text: string, id: string) => (
        <a onClick={(e) => { e.stopPropagation(); openDetail(id); }}>{text}</a>
    );

    const myColumns: TableColumnsType<TicketDto> = [
        { title: "标题", dataIndex: "title", ellipsis: true, render: (v: string, r) => titleLink(v, r.id) },
        { title: "分类", dataIndex: "category", width: 100, render: (v: TicketCategory) => CATEGORY_LABELS[v] },
        {
            title: "状态",
            dataIndex: "status",
            width: 90,
            render: (v: TicketStatus) => <Tag color={STATUS_COLORS[v]}>{STATUS_LABELS[v]}</Tag>,
        },
        { title: "提交时间", dataIndex: "createdAt", width: 160, render: fmt },
    ];

    const adminColumns: TableColumnsType<TicketAdminDto> = [
        { title: "标题", dataIndex: "title", ellipsis: true, render: (v: string, r) => titleLink(v, r.id) },
        { title: "提交人", dataIndex: "userDisplayName", width: 100, render: (v: string | null) => v ?? "-" },
        { title: "分类", dataIndex: "category", width: 100, render: (v: TicketCategory) => CATEGORY_LABELS[v] },
        {
            title: "状态",
            dataIndex: "status",
            width: 90,
            render: (v: TicketStatus) => <Tag color={STATUS_COLORS[v]}>{STATUS_LABELS[v]}</Tag>,
        },
        { title: "时间", dataIndex: "createdAt", width: 160, render: fmt },
    ];

    return (
        <div className="p-4">
            <Card
                title="工单中心"
                extra={
                    <Space>
                        <Button icon={<AddIcon />} type="primary" onClick={() => setCreateOpen(true)}>
                            提交工单
                        </Button>
                        <Button icon={<RefreshIcon />} onClick={load}>
                            刷新
                        </Button>
                    </Space>
                }
            >
                {isAdmin && (
                    <div className="mb-4 flex items-center gap-4">
                        <Segmented
                            value={view}
                            onChange={(v) => setView(v as "mine" | "all")}
                            options={[
                                { label: "我的工单", value: "mine" },
                                {
                                    label: (
                                        <Badge
                                            count={allTickets.filter((t) => t.status === TicketStatus.Pending).length}
                                            size="small"
                                        >
                                            全部工单
                                        </Badge>
                                    ),
                                    value: "all",
                                },
                            ]}
                        />
                        {view === "all" && (
                            <Select
                                placeholder="状态筛选"
                                allowClear
                                style={{ width: 120 }}
                                value={statusFilter}
                                onChange={setStatusFilter}
                                options={Object.entries(STATUS_LABELS).map(([k, v]) => ({ value: Number(k), label: v }))}
                            />
                        )}
                    </div>
                )}

                {view === "mine" ? (
                    <Table<TicketDto>
                        rowKey="id"
                        columns={myColumns}
                        dataSource={myTickets}
                        loading={loading}
                        locale={{ emptyText: <Empty description="暂无工单，点击右上角提交" /> }}
                        onRow={(record) => ({ onClick: () => openDetail(record.id), style: { cursor: "pointer" } })}
                        pagination={{ pageSize: 20, showSizeChanger: false }}
                        size="middle"
                    />
                ) : (
                    <Table<TicketAdminDto>
                        rowKey="id"
                        columns={adminColumns}
                        dataSource={allTickets}
                        loading={loading}
                        locale={{ emptyText: <Empty description="暂无工单" /> }}
                        onRow={(record) => ({ onClick: () => openDetail(record.id), style: { cursor: "pointer" } })}
                        pagination={{ pageSize: 20, showSizeChanger: false }}
                        size="middle"
                        scroll={{ x: 760 }}
                    />
                )}
            </Card>

            <Modal
                title="提交工单"
                open={createOpen}
                onCancel={() => setCreateOpen(false)}
                onOk={handleCreate}
                confirmLoading={creating}
                okText="提交"
                destroyOnClose
            >
                <div className="space-y-4 pt-2">
                    <div>
                        <label className="block text-sm mb-1">标题 *</label>
                        <Input
                            value={createTitle}
                            onChange={(e) => setCreateTitle(e.target.value)}
                            placeholder="简要描述你的需求或问题"
                            maxLength={200}
                        />
                    </div>
                    <div>
                        <label className="block text-sm mb-1">分类</label>
                        <Select
                            value={createCategory}
                            onChange={setCreateCategory}
                            style={{ width: "100%" }}
                            options={Object.entries(CATEGORY_LABELS).map(([k, v]) => ({ value: Number(k), label: v }))}
                        />
                    </div>
                    <div>
                        <label className="block text-sm mb-1">详细描述 *</label>
                        <TextArea
                            value={createDesc}
                            onChange={(e) => setCreateDesc(e.target.value)}
                            rows={5}
                            placeholder="请详细描述你的需求、遇到的问题或使用疑问"
                            maxLength={4000}
                            showCount
                        />
                    </div>
                </div>
            </Modal>
        </div>
    );
}
