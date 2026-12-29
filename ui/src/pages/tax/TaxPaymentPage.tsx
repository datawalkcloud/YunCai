import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { Card, App, Button, DatePicker, InputNumber, Select, Table } from "antd";
import type { TableColumnsType } from "antd";
import {
    ChevronDownIcon,
    ChevronLeftIcon,
    RefreshIcon,
    ChevronRightIcon,
    ChevronLeftDoubleIcon,
    ChevronRightDoubleIcon,
} from "tdesign-icons-react";
import { historyStart } from "@/lib/tax-format";
import dayjs, { type Dayjs } from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import type { TaxPaymentRow } from "@/lib/tax-portal";
import { queryTaxPayments } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";

type PaymentRow = TaxPaymentRow;

const fmtMoney = (value: number) =>
    value.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const PAGE_SIZES = [20, 50, 100];

export function TaxPaymentPage() {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const queryAccount = useCurrentAccountSet();
    const { message } = App.useApp();
    /** 同步缴款信息依赖浏览器插件实时取数：未连接时先弹安装引导。 */
    const gate = useTaxAssistantGate({ requiredCapability: "enterpriseQuery" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(queryAccount);
    const { token } = useAuth();

    const [range, setRange] = useState<[Dayjs, Dayjs]>(() => [dayjs(historyStart()), dayjs().startOf("day")]);
    const [rows, setRows] = useState<PaymentRow[]>([]);
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(20);
    const [loading, setLoading] = useState(false);
    const [hint, setHint] = useState<string | null>(null);

    /** 改区间会连着发几次请求，只认最后发起的那一次。 */
    const [syncedAt, setSyncedAt] = useState<string>();
    const requestId = useRef(0);

    const load = useCallback(
        async (target: [Dayjs, Dayjs], sync = false) => {
            if (!accountSetId) return;
            const id = ++requestId.current;
            setLoading(true);
            try {
                const result = await queryTaxPayments(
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
                setSyncedAt(result.fetchedAt);
                setHint(list.length === 0 ? result.message ?? "所选缴款日期区间没有缴款记录。" : result.message ?? null);
                setPage(1);
            } catch (err) {
                if (id !== requestId.current) return;
                if (sync && handleLoginError(err, () => void load(target, true))) return;
                if (!sync) setRows([]);
                setHint(err instanceof Error && err.message ? err.message : "读取税局缴款信息失败，请稍后重试。");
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

    const pageCount = Math.max(1, Math.ceil(rows.length / pageSize));
    const from = rows.length === 0 ? 0 : (page - 1) * pageSize + 1;
    const to = Math.min(page * pageSize, rows.length);

    async function refreshPayments() {
        // 同步是插件实时动作：未连接时弹安装引导，不触发取数。
        if (!await gate.ensureConnected()) return;
        await load(range, true);
        setPage(1);
    }

    function exportCsv() {
        if (rows.length === 0) {
            message.warning("当前查询区间没有可导出的缴款记录。");
            return;
        }
        const header = [
            "序号",
            "征收项目",
            "征收品目",
            "税款所属期起",
            "税款所属期止",
            "实缴金额",
            "税款种类",
            "缴款日期",
            "税费缴纳方式",
            "票证种类",
            "票证号码",
            "电子税票号码",
        ];
        const body = rows.map((row, index) => [
            index + 1,
            row.project,
            row.item,
            row.periodStart,
            row.periodEnd,
            fmtMoney(row.amount),
            row.taxKind,
            row.paidOn,
            row.method,
            row.voucherKind,
            row.voucherNo,
            row.eTicketNo,
        ]);
        const csv = [header, ...body]
            .map((line) => line.map((cell) => `"${String(cell).replace(/"/g, '""')}"`).join(","))
            .join("\r\n");
        const blob = new Blob(["\ufeff", csv], { type: "text/csv;charset=utf-8" });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = `缴款信息_${range[0].format("YYYYMMDD")}-${range[1].format("YYYYMMDD")}.csv`;
        link.click();
        URL.revokeObjectURL(url);
    }

    const columns = useMemo<TableColumnsType<PaymentRow>>(() => {
        const serial: TableColumnsType<PaymentRow>[number] = {
            title: "序号",
            key: "serial",
            width: 56,
            align: "center",
            render: (_, __, index) => (page - 1) * pageSize + index + 1,
        };
        return [
            serial,
            { title: "征收项目", dataIndex: "project", key: "project", width: 110 },
            { title: "征收品目", dataIndex: "item", key: "item", width: 170 },
            { title: "税款所属期起", dataIndex: "periodStart", key: "periodStart", width: 112 },
            { title: "税款所属期止", dataIndex: "periodEnd", key: "periodEnd", width: 112 },
            {
                title: "实缴金额",
                dataIndex: "amount",
                key: "amount",
                width: 108,
                align: "right",
                render: (value: number) => fmtMoney(value),
            },
            { title: "税款种类", dataIndex: "taxKind", key: "taxKind", width: 80 },
            { title: "缴款日期", dataIndex: "paidOn", key: "paidOn", width: 112 },
            { title: "税费缴纳方式", dataIndex: "method", key: "method", width: 118 },
            { title: "票证种类", dataIndex: "voucherKind", key: "voucherKind", width: 108 },
            { title: "票证号码", dataIndex: "voucherNo", key: "voucherNo", width: 150 },
            { title: "电子税票号码", dataIndex: "eTicketNo", key: "eTicketNo", width: 164 },
        ];
    }, [page, pageSize]);

    return (
        <Card>
            <div className="flex flex-wrap items-start gap-3 pb-3">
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
                            setPage(1);
                        }}
                    />
                </span>
                <TaxTip>如无数据，请点击【同步缴款信息】按钮进行更新；缴款记录按缴款日期区间过滤。</TaxTip>
                <div className="flex shrink-0 items-center gap-2">
                    <Button loading={loading} onClick={() => void refreshPayments()}>
                        同步缴款信息
                    </Button>
                    <Button type="primary" onClick={exportCsv}>
                        导出列表
                    </Button>
                </div>
            </div>

            <TaxSyncStatus savedAt={syncedAt} message={rows.length ? hint : undefined} />
            <div>
                <Table<PaymentRow>
                    columns={columns}
                    dataSource={rows.slice((page - 1) * pageSize, page * pageSize)}
                    rowKey="key"
                    tableLayout="fixed"
                    scroll={{ x: 1400 }}
                    loading={loading}
                    locale={{
                        emptyText: (
                            <span className="block py-10 text-[13px] text-(--muted-foreground)">{hint ?? "暂无数据"}</span>
                        ),
                    }}
                    pagination={false}
                />
            </div>

            <div className="mt-auto flex flex-wrap items-center justify-between gap-2 py-3 text-[12.5px] text-(--muted-foreground)">
                <span>
                    显示 {from} 到 {to}，共 {rows.length} 条记录
                </span>
                <div className="flex items-center gap-1.5">
                    <Select
                        value={pageSize}
                        options={PAGE_SIZES.map((size) => ({ value: size, label: String(size) }))}
                        onChange={(value) => {
                            setPageSize(value);
                            setPage(1);
                        }}
                        className="w-[72px]"
                    />
                    <Button
                        title="首页"
                        aria-label="首页"
                        disabled={page <= 1}
                        onClick={() => setPage(1)}
                        icon={<ChevronRightDoubleIcon />}
                    />
                    <Button
                        title="上一页"
                        aria-label="上一页"
                        disabled={page <= 1}
                        onClick={() => setPage(page - 1)}
                        icon={<ChevronLeftIcon />}
                    />
                    <span className="pl-1">第</span>
                    <InputNumber
                        min={1}
                        max={Math.max(pageCount, 1)}
                        controls={false}
                        value={page}
                        onChange={(value) => {
                            if (typeof value === "number") setPage(Math.min(Math.max(1, value), Math.max(pageCount, 1)));
                        }}
                        className="w-[44px] [&_input]:text-center"
                    />
                    <span>共 {pageCount} 页</span>
                    <Button
                        title="下一页"
                        aria-label="下一页"
                        disabled={page >= pageCount}
                        onClick={() => setPage(page + 1)}
                        icon={<ChevronRightIcon />}
                    />
                    <Button
                        title="末页"
                        aria-label="末页"
                        disabled={page >= pageCount}
                        onClick={() => setPage(pageCount)}
                        icon={<ChevronLeftDoubleIcon />}
                    />
                    <Button
                        type="text"
                        icon={<RefreshIcon />}
                        aria-label="刷新"
                        title="刷新"
                        loading={loading}
                        onClick={() => void refreshPayments()}
                    />
                </div>
            </div>

            <div className="flex flex-wrap items-center gap-2 py-3 text-[13px] text-(--muted-foreground)">
                快捷入口：
                <Button
                    type="link"
                    href="https://12366.chinatax.gov.cn/"
                    target="_blank"
                    rel="noopener noreferrer"
                >
                    缴款信息查询
                </Button>
            </div>
            <p className="pb-5 text-[12.5px] leading-5 text-(--muted-foreground)">
                缴款记录取自电子税务局「缴款信息查询」，按缴款日期区间过滤。
            </p>

            {gate.installModal}
            {loginModal}
        </Card>
    );
}
