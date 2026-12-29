import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useCallback, useEffect, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { Card, Button, DatePicker, InputNumber, Select, Table } from "antd";
import type { TableColumnsType } from "antd";
import {
    ChevronLeftIcon,
    RefreshIcon,
    ChevronRightIcon,
    PreviousIcon,
    NextIcon,
} from "tdesign-icons-react";
import dayjs, { type Dayjs } from "dayjs";
import { useNavigate } from "react-router";

import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import type { TaxCertificateRow } from "@/lib/tax-portal";
import { hasCertificateFormat } from "@/lib/tax-document-rows";
import { queryTaxCertificates } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";

import { setPath } from "@/accountSets/url-id";

type CertificateRow = TaxCertificateRow;

const fmtMoney = (value: number) =>
    value.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const columns: TableColumnsType<CertificateRow> = [
    { title: "票证号码", dataIndex: "voucherNo", key: "voucherNo", width: 192 },
    { title: "税款所属期起", dataIndex: "periodStart", width: 120, render: (date: string) => date || "—" },
    { title: "税款所属期止", dataIndex: "periodEnd", width: 120, render: (date: string) => date || "—" },
    { title: "入（退）库日期", dataIndex: "treasuryDate", width: 140, render: (date?: string) => date || "—" },
    {
        title: "开具金额",
        dataIndex: "amount",
        key: "amount",
        width: 132,
        align: "right",
        render: (value: number) => fmtMoney(value),
    },
    { title: "开具日期", dataIndex: "issuedOn", key: "issuedOn", width: 116 },
    { title: "开具格式", dataIndex: "format", key: "format", width: 206 },
    { title: "证明名称", dataIndex: "name", key: "name", width: 156 },
    { title: "开具税务机关", dataIndex: "authority", key: "authority", width: 260 },
];

export function TaxCertificateDownloadPage() {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const queryAccount = useCurrentAccountSet();
    const navigate = useNavigate();
    const { token } = useAuth();
    /** 同步完税证明依赖浏览器插件实时取数：未连接时先弹安装引导。 */
    const gate = useTaxAssistantGate({ requiredCapability: "enterpriseQuery" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(queryAccount);

    const [range, setRange] = useState<[Dayjs, Dayjs]>(() => [dayjs().startOf("year"), dayjs().startOf("day")]);
    const [rows, setRows] = useState<CertificateRow[]>([]);
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(20);
    const [querying, setQuerying] = useState(false);
    const [hint, setHint] = useState<string | null>(null);

    const [syncedAt, setSyncedAt] = useState<string>();
    const requestId = useRef(0);

    const load = useCallback(
        async (target: [Dayjs, Dayjs], sync = false) => {
            if (!accountSetId) return;
            const id = ++requestId.current;
            setQuerying(true);
            try {
                const result = await queryTaxCertificates(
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
                setHint(result.message ?? null);
                setPage(1);
            } catch (err) {
                if (id !== requestId.current) return;
                if (sync && handleLoginError(err, () => void load(target, true))) return;
                if (!sync) setRows([]);
                setHint(err instanceof Error && err.message ? err.message : "读取税局完税证明失败，请稍后重试。");
            } finally {
                if (id === requestId.current) setQuerying(false);
            }
        },
        [accountSetId, handleLoginError, queryAccount, token],
    );

    // 起止日期是两个独立选择器，改日期不立刻取数，等用户点「查询」再跑一次。
    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        void load(range);
    }, [activeTab, load, range]);

    /** 「同步完税证明」是插件实时动作：未连接时弹安装引导，不触发取数。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await load(range, true);
    };

    const [showAll, setShowAll] = useState(false);
    const visibleRows = showAll ? rows : rows.filter(hasCertificateFormat);
    const total = visibleRows.length;
    const totalPages = Math.max(1, Math.ceil(total / pageSize));
    const current = Math.min(page, totalPages);
    const paged = visibleRows.slice((current - 1) * pageSize, current * pageSize);
    const from = total === 0 ? 0 : (current - 1) * pageSize + 1;
    const to = Math.min(current * pageSize, total);

    return (
        <Card>
            <div className="flex flex-wrap items-start gap-3 pb-3">
                <div className="flex shrink-0 flex-wrap items-center gap-2 pt-1">
                    <span className="text-[13px] text-(--foreground)">开具日期：</span>
                    <DatePicker
                        allowClear={false}
                        value={range[0]}
                        format="YYYY-MM-DD"
                        className="w-[132px]"
                        onChange={(value) => {
                            if (value) setRange([value.startOf("day"), range[1]]);
                        }}
                    />
                    <span className="text-[13px] text-(--muted-foreground)">至</span>
                    <DatePicker
                        allowClear={false}
                        value={range[1]}
                        format="YYYY-MM-DD"
                        className="w-[132px]"
                        onChange={(value) => {
                            if (value) setRange([range[0], value.startOf("day")]);
                        }}
                    />
                </div>
                <TaxTip>如无数据，请点击「同步完税证明」从电子税务局更新；默认仅显示表格式及文书式证明。</TaxTip>
                <div className="flex shrink-0 flex-wrap items-center gap-2">
                    <Select aria-label="证明范围" value={showAll ? "all" : "formatted"} className="w-[180px]"
                        onChange={(value) => { setShowAll(value === "all"); setPage(1); }}
                        options={[{ value: "formatted", label: "表格式及文书式" }, { value: "all", label: "全部税局票证" }]} />
                    <Button
                        type="primary"
                        autoInsertSpace={false}
                        loading={querying}
                        onClick={() => void handleSync()}
                    >
                        同步完税证明
                    </Button>
                    <Button href="https://12366.chinatax.gov.cn/" target="_blank" rel="noopener noreferrer">前往电子税务局下载</Button>
                </div>
            </div>

            {!showAll && rows.length > total && <p className="text-sm">
                另有 {rows.length - total} 条税局票证未标明表格式或文书式。切换到“全部税局票证”可查看，能否下载以税局为准。
            </p>}
            <TaxSyncStatus savedAt={syncedAt} message={rows.length ? hint : undefined} />
            <div>
                <Table<CertificateRow>
                    columns={columns}
                    dataSource={paged}
                    rowKey="key"
                    tableLayout="fixed"
                    scroll={{ x: 1442 }}
                    loading={querying}
                    pagination={false}
                    locale={{
                        emptyText: (
                            <div className="flex min-h-[calc(100vh-300px)] flex-col items-center justify-center gap-1 text-[13px] leading-6 text-(--muted-foreground)">
                                <div>{hint ?? (showAll ? "所选期间内查无票证。" : "所选期间内未查到表格式或文书式证明。")}</div>
                                <div>
                                    如需开具完税证明，请前往{" "}
                                    <Button type="link" onClick={() => navigate(setPath(accountSetId, "/tax/certificate"))}>
                                        开具完税证明
                                    </Button>{" "}
                                    。
                                </div>
                            </div>
                        ),
                    }}
                />
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2 pb-2.5 text-[12.5px] text-(--muted-foreground)" style={{ marginTop: 16 }}>
                <span>{`显示 ${from} 到 ${to}, 共 ${total} 条记录`}</span>
                <div className="flex items-center gap-1">
                    <Select
                        value={pageSize}
                        className="w-[62px]"
                        options={[20, 50, 100].map((value) => ({ value, label: `${value}` }))}
                        onChange={(value) => {
                            setPageSize(value);
                            setPage(1);
                        }}
                    />
                    <Button
                        type="text"
                        icon={<PreviousIcon />}
                        aria-label="首页"
                        disabled={current <= 1}
                        onClick={() => setPage(1)}
                    />
                    <Button
                        type="text"
                        icon={<ChevronLeftIcon />}
                        aria-label="上一页"
                        disabled={current <= 1}
                        onClick={() => setPage(Math.max(1, current - 1))}
                    />
                    <span className="px-1">第</span>
                    <InputNumber
                        controls={false}
                        min={1}
                        max={totalPages}
                        value={current}
                        className="w-[40px]"
                        onChange={(value) => setPage(Math.min(Math.max(1, Number(value) || 1), totalPages))}
                    />
                    <span className="px-1">页</span>
                    <span className="px-1">共{totalPages}页</span>
                    <Button
                        type="text"
                        icon={<ChevronRightIcon />}
                        aria-label="下一页"
                        disabled={current >= totalPages}
                        onClick={() => setPage(Math.min(totalPages, current + 1))}
                    />
                    <Button
                        type="text"
                        icon={<NextIcon />}
                        aria-label="末页"
                        disabled={current >= totalPages}
                        onClick={() => setPage(totalPages)}
                    />
                    <Button
                        type="text"
                        icon={<RefreshIcon />}
                        aria-label="刷新"
                        loading={querying}
                        onClick={() => void load(range)}
                    />
                </div>
            </div>

            {gate.installModal}
            {loginModal}
        </Card>
    );
}
