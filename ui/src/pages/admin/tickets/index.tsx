import { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Button, Card, Col, Drawer, Input, Row, Select, Space, Table, Tooltip } from "antd";
import type { TableColumnsType } from "antd";
import { RefreshIcon, SearchIcon } from "tdesign-icons-react";
import { useNavigate } from "react-router";

import { useAuth } from "@/auth/AuthContext";
import { TicketStatusBadge } from "@/components/tickets/status-badge";
import {
    adminListTicketsPage,
    adminTicketSummary,
    CATEGORY_LABELS,
    STATUS_LABELS,
    TicketCategory,
    TicketStatus,
    type TicketAdminListItemDto,
    type TicketAdminSummaryDto,
} from "@/api/tickets";
import { RequesterPanel } from "./components/requester-panel";

const FILTER_KEY = "yuncai.adminTickets.filters";

type Filters = { status?: TicketStatus; category?: TicketCategory; keyword: string; page: number };

const emptyFilters: Filters = { status: undefined, category: undefined, keyword: "", page: 1 };

function readFilters(): Filters {
    try {
        const raw = sessionStorage.getItem(FILTER_KEY);
        if (raw) return { ...emptyFilters, ...(JSON.parse(raw) as Partial<Filters>) };
    } catch {
        /* 忽略解析错误，回落默认 */
    }
    return emptyFilters;
}

/** 从 waitSince 估算等待时长（自最近一条未答复的用户消息起）。 */
function waitLabel(waitSince: string | null, status: TicketStatus): string {
    if (!waitSince || status === TicketStatus.Closed || status === TicketStatus.Replied) return "—";
    const ms = Date.now() - new Date(waitSince).getTime();
    if (ms < 0) return "—";
    const mins = Math.floor(ms / 60000);
    if (mins < 60) return `${mins} 分钟`;
    const hours = Math.floor(mins / 60);
    if (hours < 24) return `${hours} 小时`;
    return `${Math.floor(hours / 24)} 天`;
}

/** 管理端工单列表：统计卡 + 筛选 + 服务端分页，点击提交人右侧抽屉查看资料无需离开列表。 */
export default function AdminTicketsPage() {
    const { token, user } = useAuth();
    const navigate = useNavigate();
    const [initial] = useState(readFilters);

    const [status, setStatus] = useState<TicketStatus | undefined>(initial.status);
    const [category, setCategory] = useState<TicketCategory | undefined>(initial.category);
    const [keyword, setKeyword] = useState(initial.keyword);
    const [page, setPage] = useState(initial.page);
    const pageSize = 20;

    const [rows, setRows] = useState<TicketAdminListItemDto[]>([]);
    const [total, setTotal] = useState(0);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [summary, setSummary] = useState<TicketAdminSummaryDto | null>(null);

    const [drawerTicketId, setDrawerTicketId] = useState<string | null>(null);

    // 输入关键词防抖，避免逐字符打接口。
    const debounceRef = useRef<ReturnType<typeof setTimeout> | null>(null);
    const [debouncedKeyword, setDebouncedKeyword] = useState(initial.keyword);

    useEffect(() => {
        if (debounceRef.current) clearTimeout(debounceRef.current);
        debounceRef.current = setTimeout(() => {
            setDebouncedKeyword(keyword);
            setPage(1);
        }, 350);
        return () => {
            if (debounceRef.current) clearTimeout(debounceRef.current);
        };
    }, [keyword]);

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        setError(null);
        try {
            const params = { status, category, keyword: debouncedKeyword, page, pageSize };
            const [paged, sum] = await Promise.all([
                adminListTicketsPage(token, params),
                adminTicketSummary(token, { category, keyword: debouncedKeyword }),
            ]);
            setRows(paged.items);
            setTotal(paged.total);
            setSummary(sum);
        } catch (err) {
            setRows([]);
            setTotal(0);
            setError(err instanceof Error ? err.message : "加载工单失败，请重试。");
        } finally {
            setLoading(false);
        }
    }, [token, status, category, debouncedKeyword, page]);

    useEffect(() => {
        void load();
    }, [load]);

    // 持久化筛选与页码，返回详情后可恢复。
    useEffect(() => {
        try {
            sessionStorage.setItem(FILTER_KEY, JSON.stringify({ status, category, keyword: debouncedKeyword, page }));
        } catch {
            /* 存储不可用时忽略 */
        }
    }, [status, category, debouncedKeyword, page]);

    if (!user?.isSystemAdmin) {
        return (
            <Card>
                <Alert type="warning" showIcon message="仅系统管理员可以管理工单。" />
            </Card>
        );
    }

    const openDetail = (id: string) => navigate(`/admin/tickets/${id}`);

    const cards: { label: string; value: number; status: TicketStatus }[] = [
        { label: "待处理", value: summary?.pending ?? 0, status: TicketStatus.Pending },
        { label: "处理中", value: summary?.inProgress ?? 0, status: TicketStatus.InProgress },
        { label: "已回复", value: summary?.replied ?? 0, status: TicketStatus.Replied },
        { label: "已关闭", value: summary?.closed ?? 0, status: TicketStatus.Closed },
    ];

    const columns: TableColumnsType<TicketAdminListItemDto> = [
        {
            title: "工单编号",
            dataIndex: "id",
            width: 120,
            render: (v: string) => <span className="tabular-nums text-(--muted-foreground)">#{v.slice(0, 8)}</span>,
        },
        {
            title: "工单标题",
            dataIndex: "title",
            ellipsis: true,
            render: (v: string, r) => (
                <Button type="link" size="small" className="!h-auto !p-0" onClick={() => openDetail(r.id)}>
                    {v}
                </Button>
            ),
        },
        {
            title: "提交人",
            dataIndex: "userDisplayName",
            width: 130,
            render: (v: string | null, r) => (
                <Button type="link" size="small" className="!h-auto !p-0" onClick={() => setDrawerTicketId(r.id)}>
                    {v || "（已注销）"}
                </Button>
            ),
        },
        { title: "分类", dataIndex: "category", width: 100, render: (v: TicketCategory) => CATEGORY_LABELS[v] },
        { title: "状态", dataIndex: "status", width: 90, render: (v: TicketStatus) => <TicketStatusBadge status={v} /> },
        {
            title: (
                <Tooltip title="自最近一条尚未答复的用户消息起累计等待">
                    <span>等待时长</span>
                </Tooltip>
            ),
            dataIndex: "waitSince",
            width: 100,
            render: (v: string | null, r) => waitLabel(v, r.status),
        },
        {
            title: "操作", fixed: "right",
            key: "actions",
            width: 90,
            render: (_, r) => (
                <Button type="link" size="small" onClick={() => openDetail(r.id)}>
                    {r.status === TicketStatus.Pending ? "处理" : "查看"}
                </Button>
            ),
        },
    ];

    const resetFilters = () => {
        setStatus(undefined);
        setCategory(undefined);
        setKeyword("");
        setDebouncedKeyword("");
        setPage(1);
    };

    return (
        <div className="flex w-full flex-col gap-4">
            <Row gutter={[12, 12]}>
                {cards.map((c) => {
                    const active = status === c.status;
                    return (
                        <Col key={c.status} xs={12} sm={6}>
                            <Card
                                hoverable
                                size="small"
                                onClick={() => {
                                    setStatus(active ? undefined : c.status);
                                    setPage(1);
                                }}
                                style={active ? { borderColor: "var(--primary)" } : undefined}
                            >
                                <div className="text-[13px] text-(--muted-foreground)">{c.label}</div>
                                <div className="mt-1 text-2xl font-semibold tabular-nums">{c.value}</div>
                            </Card>
                        </Col>
                    );
                })}
            </Row>

            <Card>
                <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
                    <Space wrap>
                        <Input
                            allowClear
                            style={{ width: 260 }}
                            prefix={<SearchIcon style={{ color: "var(--icon-muted)" }} />}
                            placeholder="搜索工单标题、提交人、手机号"
                            value={keyword}
                            onChange={(e) => setKeyword(e.target.value)}
                        />
                        <Select
                            placeholder="分类"
                            allowClear
                            style={{ width: 130 }}
                            value={category}
                            onChange={(v) => {
                                setCategory(v);
                                setPage(1);
                            }}
                            options={Object.entries(CATEGORY_LABELS).map(([k, v]) => ({ value: Number(k), label: v }))}
                        />
                        <Select
                            placeholder="状态"
                            allowClear
                            style={{ width: 130 }}
                            value={status}
                            onChange={(v) => {
                                setStatus(v);
                                setPage(1);
                            }}
                            options={Object.entries(STATUS_LABELS).map(([k, v]) => ({ value: Number(k), label: v }))}
                        />
                        <Button onClick={resetFilters}>重置</Button>
                    </Space>
                    <Button icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />} onClick={() => void load()}>
                        刷新
                    </Button>
                </div>

                {error && <Alert className="mb-3" type="error" showIcon message={error} closable onClose={() => setError(null)} />}

                <Table<TicketAdminListItemDto>
                    rowKey="id"
                    size="middle"
                    columns={columns}
                    dataSource={rows}
                    loading={loading}
                    scroll={{ x: 900 }}
                    pagination={{
                        current: page,
                        pageSize,
                        total,
                        showSizeChanger: false,
                        showTotal: (t) => `共 ${t} 条`,
                        onChange: setPage,
                    }}
                />
            </Card>

            <Drawer
                title="提交人资料"
                placement="right"
                width={380}
                open={drawerTicketId !== null}
                onClose={() => setDrawerTicketId(null)}
                destroyOnHidden
            >
                {drawerTicketId && <RequesterPanel ticketId={drawerTicketId} />}
            </Drawer>
        </div>
    );
}
