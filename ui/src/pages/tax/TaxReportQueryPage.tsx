import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { useCallback, useEffect, useRef, useState, type Key } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { Alert, Card, App, Button, DatePicker, Dropdown, Pagination, Table, Tooltip } from "antd";
import type { MenuProps, TableColumnsType } from "antd";
import {
    ChevronDownIcon,
    DownloadIcon,
    RefreshIcon,
    ChevronRightIcon,
} from "tdesign-icons-react";
import dayjs, { type Dayjs } from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { isFinancial, type ReportRow as TaxDeclarationRow } from "@/lib/tax-report-rows";
import { queryTaxReports } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";
import { cn } from "@/lib/utils";

const fmtMoney = (value: number) =>
    value.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export function TaxReportQueryPage() {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const queryAccount = useCurrentAccountSet();
    const { message } = App.useApp();
    /** 同步税局报表依赖浏览器插件实时取数：未连接时先弹安装引导。 */
    const gate = useTaxAssistantGate({ requiredCapability: "enterpriseQuery" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(queryAccount);
    const { token } = useAuth();

    const [range, setRange] = useState<[Dayjs, Dayjs]>(() => [dayjs().startOf("year"), dayjs().startOf("day")]);
    const [rows, setRows] = useState<TaxDeclarationRow[]>([]);
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(20);
    const [selectedKeys, setSelectedKeys] = useState<Key[]>([]);
    const [expandedKeys, setExpandedKeys] = useState<readonly Key[]>([]);
    const [loading, setLoading] = useState(false);
    /** 查询结果说明：没取到数据时直接显示在表格里，不拿「暂无数据」糊过去。 */
    const [hint, setHint] = useState<string | null>(null);
    const [fetchedAt, setFetchedAt] = useState<string | null>(null);

    /** 改区间会连着发几次请求，只认最后发起的那一次。 */
    const requestId = useRef(0);

    const load = useCallback(
        async (target: [Dayjs, Dayjs], sync = false) => {
            if (!accountSetId) return;
            const id = ++requestId.current;
            setLoading(true);
            try {
                const result = await queryTaxReports(
                    accountSetId,
                    token,
                    target[0].format("YYYY-MM-DD"),
                    target[1].format("YYYY-MM-DD"),
                    queryAccount,
                    sync,
                );
                if (id !== requestId.current) return;

                const list = result.rows ?? [];
                setRows(list);
                setHint(result.message ?? null);
                setFetchedAt(result.fetchedAt ? dayjs(result.fetchedAt).format("YYYY-MM-DD HH:mm") : null);
                setPage(1);
                setSelectedKeys([]);
                setExpandedKeys([]);
            } catch (err) {
                if (id !== requestId.current) return;
                if (sync && handleLoginError(err, () => void load(target, true))) return;
                if (!sync) setRows([]);
                setHint(err instanceof Error && err.message ? err.message : "读取税局申报表失败，请稍后重试。");
            } finally {
                if (id === requestId.current) setLoading(false);
            }
        },
        [accountSetId, handleLoginError, queryAccount, token],
    );

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        void load(range);
    }, [activeTab, load, range]);

    /** 「同步税局报表」是插件实时动作：未连接时弹安装引导，不触发取数。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await load(range, true);
    };

    const pageCount = Math.max(1, Math.ceil(rows.length / pageSize));
    const current = Math.min(page, pageCount);
    const paged = rows.slice((current - 1) * pageSize, current * pageSize);
    const from = rows.length === 0 ? 0 : (current - 1) * pageSize + 1;
    const to = Math.min(current * pageSize, rows.length);

    function exportCsv(onlySelected: boolean) {
        const target = onlySelected ? rows.filter((row) => selectedKeys.includes(row.key)) : rows;
        if (target.length === 0) {
            message.warning(onlySelected ? "请先勾选需要导出的申报表。" : "当前查询区间没有可导出的申报表。");
            return;
        }
        const header = ["申报表", "所属期", "申报状态", "申报日期", "缴款日期", "实缴金额", "应补（退）税额"];
        const body = target.map((row) => [
            row.declareKind,
            `${row.periodStart}至${row.periodEnd}`,
            row.status,
            row.declareDate,
            row.paidOn || "-",
            row.paidAmount === undefined ? "-" : fmtMoney(row.paidAmount),
            isFinancial(row.declareKind) ? "-" : fmtMoney(row.payable),
        ]);
        const csv = [header, ...body]
            .map((line) => line.map((cell) => `"${String(cell).replace(/"/g, '""')}"`).join(","))
            .join("\r\n");
        const blob = new Blob(["\ufeff", csv], { type: "text/csv;charset=utf-8" });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = `申报表_${range[0].format("YYYYMMDD")}-${range[1].format("YYYYMMDD")}.csv`;
        link.click();
        URL.revokeObjectURL(url);
        message.success(`已导出 ${target.length} 条申报表记录。`);
    }

    const exportItems: MenuProps["items"] = [
        { key: "all", label: "导出当前列表" },
        { key: "selected", label: "导出勾选记录", disabled: selectedKeys.length === 0 },
    ];

    const columns: TableColumnsType<TaxDeclarationRow> = [
        {
            title: "申报表",
            dataIndex: "declareKind",
            key: "declareKind",
            render: (name: string, row) => {
                const expanded = expandedKeys.includes(row.key);
                return (
                    <span className="flex items-center gap-1.5">
                        <Button
                            type="text"
                            aria-label={expanded ? "收起申报表" : "展开申报表"}
                            onClick={() =>
                                setExpandedKeys(
                                    expanded
                                        ? expandedKeys.filter((key) => key !== row.key)
                                        : [...expandedKeys, row.key],
                                )
                            }
                            icon={
                                <ChevronRightIcon
                                    className={cn(
                                        "text-[11px] transition-transform",
                                        expanded && "rotate-90",
                                    )}
                                />
                            }
                        />
                        <span className="truncate" title={name}>
                            《{name}》
                        </span>
                    </span>
                );
            },
        },
        {
            title: "所属期",
            key: "period",
            width: 190,
            render: (_, row) => `${row.periodStart}至${row.periodEnd}`,
        },
        { title: "申报状态", dataIndex: "status", key: "status", width: 120 },
        { title: "申报日期", dataIndex: "declareDate", key: "declareDate", width: 140 },
        { title: "缴款日期", key: "paidOn", width: 140, render: (_, row) => row.paidAmount !== undefined && row.paidAmount !== row.payable
            ? <Tooltip title={`实缴 ${fmtMoney(row.paidAmount)} 元，与申报额相差一分，请核对缴款明细。`}><span>{row.paidOn} *</span></Tooltip>
            : row.paidOn || "-" },
        {
            title: "应补（退）税额",
            dataIndex: "payable",
            key: "payable",
            width: 280,
            align: "right",
            render: (value: number, row) => isFinancial(row.declareKind) ? "-" : fmtMoney(value),
        },
    ];

    // min-h-full 而非 h-full：h-full 会把表格区锁在一屏内，长列表溢出后压住下方的分页栏。
    return (
        <Card>
            <Alert
                className="mb-4"
                type="warning"
                showIcon
                title="申报表数据不全或有变更，可以点击【同步税局报表】按钮进行更新。"
                description="同步完成后，未能获取到申报表，可能是税局数据存在延迟，请稍后重试。"
            />
            <div className="flex flex-wrap items-start gap-3" style={{ marginBottom: 16 }}>
                <span className="shrink-0">
                    <DatePicker.RangePicker
                        allowClear={false}
                        value={range}
                        format="YYYY-MM-DD"
                        separator="至"
                        suffixIcon={<ChevronDownIcon />}
                        onChange={(value) => {
                            if (!value?.[0] || !value[1]) return;
                            setRange([value[0].startOf("day"), value[1].startOf("day")]);
                        }}
                    />
                </span>

                <div className="ml-auto flex shrink-0 flex-wrap items-center gap-2">
                    <Button loading={loading} onClick={() => void handleSync()}>
                        同步税局报表
                    </Button>
                    <Dropdown menu={{ items: exportItems, onClick: ({ key }) => exportCsv(key === "selected") }}>
                        <Button type="primary" icon={<DownloadIcon />}>
                            批量导出 <ChevronDownIcon className="text-[9px]" />
                        </Button>
                    </Dropdown>
                </div>
            </div>

            <div className="min-h-0 flex-1">
                <Table<TaxDeclarationRow>
                    columns={columns}
                    dataSource={paged}
                    rowKey="key"
                    tableLayout="fixed"
                    loading={loading}
                    pagination={false}
                    scroll={{ x: 1180 }}
                    rowSelection={{ selectedRowKeys: selectedKeys, onChange: setSelectedKeys }}
                    expandable={{
                        showExpandColumn: false,
                        expandedRowKeys: expandedKeys,
                        onExpandedRowsChange: setExpandedKeys,
                        expandedRowRender: (row) => (
                            <div className="grid grid-cols-1 gap-x-10 gap-y-1 rounded-lg bg-(--brand-soft) px-4 py-2 text-[12.5px] text-(--foreground) md:grid-cols-2">
                                <span>申报表名称：《{row.declareKind}》</span>
                                <span>
                                    税款所属期：{row.periodStart} 至 {row.periodEnd}
                                </span>
                                <span>申报状态：{row.status}</span>
                                <span>申报日期：{row.declareDate}</span>
                                <span>应补（退）税额：{isFinancial(row.declareKind) ? "-" : fmtMoney(row.payable)}</span>
                                {row.paidAmount !== undefined && <span>实缴金额：{fmtMoney(row.paidAmount)}</span>}
                                {row.feedback && <span>反馈：{row.feedback}</span>}
                            </div>
                        ),
                    }}
                    locale={{
                        emptyText: (
                            <span className="block py-10 text-[13px] text-(--muted-foreground)">
                                {hint ?? "当前查询区间没有申报表"}
                            </span>
                        ),
                    }}
                />
            </div>

            <div className="flex flex-wrap items-center gap-2 pb-2.5 text-[12.5px] text-(--muted-foreground)" style={{ marginTop: 16 }}>
                <span>
                    显示 {from} 到 {to}，共 {rows.length} 条记录
                </span>
                <div className="ml-auto flex items-center gap-1.5">
                    <Pagination
                        current={current}
                        pageSize={pageSize}
                        total={rows.length}
                        pageSizeOptions={[20, 50, 100]}
                        showSizeChanger
                        showQuickJumper
                        onChange={(nextPage, nextPageSize) => {
                            setPageSize(nextPageSize);
                            setPage(nextPage);
                        }}
                    />
                    <Tooltip title="刷新">
                        <Button
                            type="text"
                            aria-label="刷新"
                            onClick={() => void load(range)}
                            icon={<RefreshIcon />}
                        />
                    </Tooltip>
                </div>
            </div>

            <div className="flex flex-wrap items-center gap-3 border-t border-(--border) py-2.5 text-[13px] text-(--muted-foreground)">
                <Button type="link" href="https://12366.chinatax.gov.cn/" target="_blank" rel="noopener noreferrer">前往电子税务局</Button>
            </div>

            {hint && rows.length > 0 && <p role="status" className="text-sm">{hint}</p>}
            <p className="pb-5 text-[12.5px] leading-5 text-(--muted-foreground)">
                申报表取自电子税务局「申报信息查询」，按申报日期区间过滤
                {fetchedAt ? `；最近更新 ${fetchedAt}` : ""}。财务报表由更正清单补充。仅关联区间内同税种、同所属期的一对一正税记录。* 表示同日印花税实缴与申报相差一分，请核对明细。
            </p>

            {gate.installModal}
            {loginModal}
        </Card>
    );
}
