import { useCallback, useEffect, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Descriptions, Input, Modal, Select, Space, Table, Tag, Typography } from "antd";
import type { TableColumnsType } from "antd";
import { RefreshIcon, SearchIcon } from "tdesign-icons-react";
import dayjs from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { fetchErrorLogDetail, fetchErrorLogPage, type ErrorLogDetail, type ErrorLogListItem } from "@/api/error-logs";

const { RangePicker } = DatePicker;

const LEVEL_OPTIONS = [
    { value: "Error", label: "Error" },
    { value: "Fatal", label: "Fatal" },
];

/** 异常日志查询（管理后台）：时间窗 + 级别 + 关键词 + 路径前缀，行点开完整堆栈。 */
export default function AdminErrorLogsPage() {
    const { token } = useAuth();
    const { message } = App.useApp();

    const [range, setRange] = useState<[dayjs.Dayjs, dayjs.Dayjs]>(() => [dayjs().subtract(7, "day"), dayjs()]);
    const [level, setLevel] = useState<string | undefined>();
    const [keyword, setKeyword] = useState("");
    const [path, setPath] = useState("");

    const [rows, setRows] = useState<ErrorLogListItem[]>([]);
    const [total, setTotal] = useState(0);
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(20);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const [detail, setDetail] = useState<ErrorLogDetail | null>(null);
    const [detailLoading, setDetailLoading] = useState(false);

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        setError(null);
        try {
            const result = await fetchErrorLogPage(token, {
                // 后端按 UTC 比较，把本地选择的时间窗换算成 UTC ISO。
                from: range[0].toISOString(),
                to: range[1].toISOString(),
                level,
                keyword,
                path,
                page,
                pageSize,
            });
            setRows(result.items);
            setTotal(result.total);
        } catch (err) {
            setRows([]);
            setTotal(0);
            setError(err instanceof Error ? err.message : "加载错误日志失败，请重试。");
        } finally {
            setLoading(false);
        }
    }, [token, range, level, keyword, path, page, pageSize]);

    useEffect(() => {
        void load();
    }, [load]);

    async function openDetail(row: ErrorLogListItem) {
        if (!token) return;
        setDetailLoading(true);
        try {
            setDetail(await fetchErrorLogDetail(token, row.id));
        } catch (err) {
            void message.error(err instanceof Error ? err.message : "读取详情失败。");
        } finally {
            setDetailLoading(false);
        }
    }

    const columns: TableColumnsType<ErrorLogListItem> = [
        {
            title: "时间",
            width: 165,
            dataIndex: "loggedAt",
            render: (v: string) => <span className="whitespace-nowrap tabular-nums">{dayjs(v).format("MM-DD HH:mm:ss")}</span>,
        },
        {
            title: "级别",
            width: 80,
            dataIndex: "level",
            render: (v: string) => <Tag color={v === "Fatal" ? "error" : "warning"}>{v}</Tag>,
        },
        {
            title: "消息",
            dataIndex: "messagePreview",
            ellipsis: true,
            render: (_, row) => (
                <Typography.Link onClick={() => void openDetail(row)}>{row.messagePreview}</Typography.Link>
            ),
        },
        {
            title: "来源",
            width: 220,
            dataIndex: "sourceContext",
            ellipsis: true,
            render: (v: string | null) => v || "—",
        },
        {
            title: "请求",
            width: 240,
            render: (_, row) =>
                row.requestPath ? (
                    <span className="whitespace-nowrap">
                        <span className="mr-1 text-(--muted-foreground)">{row.requestMethod}</span>
                        <span className="font-mono text-[12px]">{row.requestPath}</span>
                    </span>
                ) : (
                    "—"
                ),
        },
        {
            title: "TraceId",
            width: 130,
            dataIndex: "traceId",
            ellipsis: true,
            render: (v: string | null) => v || "—",
        },
        {
            title: "堆栈",
            width: 64,
            dataIndex: "hasException",
            render: (v: boolean) => (v ? <Tag color="error">有</Tag> : <span className="text-(--muted-foreground)">—</span>),
        },
    ];

    return (
        <div className="flex flex-col gap-3">
            <Card size="small">
                <Space wrap size={8}>
                    <RangePicker
                        showTime
                        value={range}
                        allowClear={false}
                        onChange={(v) => {
                            if (v?.[0] && v?.[1]) {
                                setRange([v[0], v[1]]);
                                setPage(1);
                            }
                        }}
                    />
                    <Select
                        placeholder="级别"
                        allowClear
                        style={{ width: 110 }}
                        options={LEVEL_OPTIONS}
                        value={level}
                        onChange={(v) => {
                            setLevel(v);
                            setPage(1);
                        }}
                    />
                    <Input
                        placeholder="关键词（消息 / 异常全文）"
                        allowClear
                        style={{ width: 240 }}
                        prefix={<SearchIcon className="size-[14px]" />}
                        value={keyword}
                        onChange={(e) => setKeyword(e.target.value)}
                        onPressEnter={() => setPage(1)}
                    />
                    <Input
                        placeholder="请求路径前缀，如 /api/accountsets"
                        allowClear
                        style={{ width: 260 }}
                        value={path}
                        onChange={(e) => setPath(e.target.value)}
                        onPressEnter={() => setPage(1)}
                    />
                    <Button type="primary" onClick={() => setPage(1)} loading={loading}>
                        查询
                    </Button>
                    <Button icon={<RefreshIcon />} onClick={() => void load()} title="按当前条件刷新">
                        刷新
                    </Button>
                </Space>
            </Card>

            {error && <Alert type="error" showIcon message={error} />}

            <Card size="small">
                <Table
                    rowKey="id"
                    size="small"
                    columns={columns}
                    dataSource={rows}
                    loading={loading || detailLoading}
                    scroll={{ x: 1080 }}
                    pagination={{
                        current: page,
                        pageSize,
                        total,
                        showSizeChanger: true,
                        showTotal: (t) => `共 ${t} 条`,
                        onChange: (p, ps) => {
                            setPage(p);
                            setPageSize(ps);
                        },
                    }}
                />
            </Card>

            <Modal
                open={detail !== null}
                width={880}
                title={detail ? `${detail.level} · ${dayjs(detail.loggedAt).format("YYYY-MM-DD HH:mm:ss")}` : ""}
                footer={
                    <Button onClick={() => setDetail(null)}>关闭</Button>
                }
                onCancel={() => setDetail(null)}
            >
                {detail && (
                    <div className="flex flex-col gap-3 text-[13px]">
                        <Descriptions
                            size="small"
                            column={2}
                            items={[
                                { key: "source", label: "来源", children: detail.sourceContext || "—" },
                                {
                                    key: "request",
                                    label: "请求",
                                    children: detail.requestPath ? `${detail.requestMethod ?? ""} ${detail.requestPath}` : "—",
                                },
                                { key: "user", label: "用户", children: detail.userId || "—" },
                                { key: "trace", label: "TraceId", children: detail.traceId || "—" },
                            ]}
                        />
                        <div>
                            <div className="mb-1 font-medium">消息</div>
                            <pre className="max-h-[160px] overflow-auto whitespace-pre-wrap break-all rounded-md bg-(--pk-bg) p-3 text-[12.5px] leading-5">{detail.message}</pre>
                        </div>
                        {detail.exception && (
                            <div>
                                <div className="mb-1 font-medium">异常堆栈</div>
                                <pre className="max-h-[360px] overflow-auto whitespace-pre-wrap break-all rounded-md bg-(--pk-bg) p-3 font-mono text-[12px] leading-5">{detail.exception}</pre>
                            </div>
                        )}
                    </div>
                )}
            </Modal>
        </div>
    );
}
