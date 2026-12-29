import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { useCallback, useEffect, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { Card, App, Button, Table, Tabs, Tag } from "antd";
import type { TableColumnsType } from "antd";
import { useNavigate } from "react-router";
import { TaxTip } from "./TaxTip";

import { useTaxPeriod } from "./tax-period";
import { useAuth } from "@/auth/AuthContext";
import type { TaxDeclarationRow } from "@/lib/tax-portal";
import { fetchIitFilings } from "@/lib/tax-iit";
import { comprehensiveFilings, isFinancial } from "@/lib/tax-report-rows";
import { IitLoginModal } from "./IitLoginModal";
import { authorizeBrowserTaxQuery, authorizeBrowserTaxDeclaration, queryTaxDeclarations } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { formatAmount, pad } from "@/lib/tax-format";

import { TaxDeclarationTodos } from "./TaxDeclarationTodos";
import { setPath } from "@/accountSets/url-id";

const STATUS_COLORS: Record<string, string> = {
    已申报: "green",
    已更正: "gold",
    已作废: "default",
};

/** 税局直达专区的入口；当前只能经税务助手打开电子税务局，无法直达具体业务页。 */
const columns: TableColumnsType<TaxDeclarationRow> = [
    { title: "序号", key: "index", width: 56, render: (_, __, index) => index + 1 },
    { title: "申报种类", dataIndex: "declareKind", key: "declareKind", width: 320 },
    { title: "所属期起", dataIndex: "periodStart", key: "periodStart", width: 110 },
    { title: "所属期止", dataIndex: "periodEnd", key: "periodEnd", width: 110 },
    {
        title: "申报状态",
        dataIndex: "status",
        key: "status",
        width: 110,
        render: (status: string) => <Tag color={STATUS_COLORS[status] ?? "blue"}>{status}</Tag>,
    },
    {
        title: "应补(退)税额",
        dataIndex: "payable",
        key: "payable",
        width: 140,
        align: "right",
        render: (payable: number, row) => isFinancial(row.declareKind) ? "—" : <span className="tabular-nums">{formatAmount(payable)}</span>,
    },
    {
        title: "申报日期",
        dataIndex: "declareDate",
        key: "declareDate",
        width: 110,
        render: (declareDate: string) => declareDate || "-",
    },
    {
        title: "反馈",
        dataIndex: "feedback",
        key: "feedback",
        render: (feedback: string) => feedback || "-",
    },
];

export function TaxDeclarePage() {
    const period = useTaxPeriod();
    const account = useCurrentAccountSet();
    return <DeclarationList key={`${account?.id}:${account?.taxpayerNumber}:${period.period}`} />;
}

function DeclarationList() {
    const period = useTaxPeriod();
    const [iitRows, setIitRows] = useState<TaxDeclarationRow[]>([]);
    const [iitLoading, setIitLoading] = useState(false);
    const [login, setLogin] = useState(false);
    /** 业务分成两个页签，每个页签只放一张表，避免「待办表 + 申报记录表」上下叠放。 */
    const [view, setView] = useState<"records" | "todos">("records");
    const accountSetId = useCurrentAccountSetId() ?? "";
    const queryAccount = useCurrentAccountSet();
    const taxpayerNumber = queryAccount?.taxpayerNumber?.trim().toUpperCase() ?? "";
    const navigate = useNavigate();
    const { message } = App.useApp();
    const { token } = useAuth();
    /** 同步申报结果依赖浏览器插件实时取数：未连接时先弹安装引导。 */
    const gate = useTaxAssistantGate({ requiredCapability: "enterpriseQuery" });

    const [rows, setRows] = useState<TaxDeclarationRow[]>([]);
    const [loading, setLoading] = useState(false);
    const [emptyHint, setEmptyHint] = useState<string | null>(null);
    const [syncedAt, setSyncedAt] = useState<string>();
    const requestId = useRef(0);

    const periodKey = `${period.year}${pad(period.month)}`;

    const refresh = useCallback(
        async (opts: { silent?: boolean; sync?: boolean } = {}) => {
            if (!accountSetId) return;
            const id = ++requestId.current;
            setLoading(true);
            try {
                const result = await queryTaxDeclarations(accountSetId, token, periodKey, queryAccount, opts.sync);
                if (id !== requestId.current) return;

                setRows(result.rows ?? []);
                setSyncedAt(result.fetchedAt);
                setEmptyHint(result.message ?? null);
            } catch (err) {
                if (id !== requestId.current) return;
                const text = err instanceof Error && err.message ? err.message : "读取税局申报记录失败，请稍后重试。";
                if (opts.silent) {
                    message.warning(text);
                } else {
                    setEmptyHint(text);
                    message.error(text);
                }
            } finally {
                if (id === requestId.current) setLoading(false);
            }
        },
        [accountSetId, message, periodKey, queryAccount, token],
    );

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        void refresh({ silent: true });
    }, [activeTab, refresh]);

    /** 「同步申报结果」是插件实时动作：未连接时弹安装引导，不直接抛错。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await refresh({ sync: true });
    };

    async function loadIit() {
        setIitLoading(true);
        setIitRows([]);
        try {
            await authorizeBrowserTaxQuery(accountSetId, token);
            const result = await fetchIitFilings(accountSetId, token, periodKey, periodKey);
            if (result.needLogin) {
                setLogin(true);
                return;
            }
            const filings = comprehensiveFilings(result.rows, periodKey);
            setIitRows(filings);
            if (!filings.length) message.info(result.message || "未取得本月完整的综合所得申报记录。");
        } catch (err) {
            message.error(err instanceof Error ? err.message : "查询个税申报记录失败。");
        } finally {
            setIitLoading(false);
        }
    }

    const displayed = [...rows];
    if (!rows.some((row) => row.declareKind.includes("个人所得税") || row.declareKind.includes("综合所得"))) {
        const index = rows.findIndex((row) => row.declareKind.includes("印花税") || isFinancial(row.declareKind));
        displayed.splice(index < 0 ? rows.length : index, 0, ...iitRows);
    }
    return (
        <Card>
            {login && <IitLoginModal open accountSetId={accountSetId} onClose={() => setLogin(false)}
                onSuccess={() => { setLogin(false); void loadIit(); }} />}
            <Tabs
                activeKey={view}
                onChange={(key) => setView(key as "records" | "todos")}
                items={[
                    { key: "records", label: "申报记录" },
                    { key: "todos", label: "本期应申报" },
                ]}
                tabBarStyle={{ marginBottom: 12 }}
            />

            {view === "todos" ? (
                queryAccount && (
                    <TaxDeclarationTodos
                        key={`${accountSetId}:${taxpayerNumber}`}
                        accountSetId={accountSetId}
                        account={queryAccount}
                        taxpayerNumber={taxpayerNumber}
                        authorizeCorrection={() => authorizeBrowserTaxDeclaration(accountSetId, token)}
                    />
                )
            ) : (
                <>
                    <div className="flex flex-wrap items-start gap-3 pb-3">
                        <TaxTip>
                            1、当前按顶部选择器的税款所属期（{period.year} 年 {period.month} 月）查询所属期在该月结束的申报记录，
                            与账套记账期间独立；申报期限与逾期状态请以电子税务局核定信息为准。
                            <br />
                            2、<Button
                                type="link"
                                className="!h-auto !p-0 align-baseline"
                                onClick={() => navigate(setPath(accountSetId, "/tax/kinds"))}
                            >
                                税费种管理
                            </Button>{" "}
                            可同步查看税局核定范围；综合所得请单独查询自然人电子税务局。
                        </TaxTip>

                        <div className="flex shrink-0 flex-wrap items-center gap-2">
                            <Button loading={iitLoading} disabled={loading} onClick={() => void loadIit()}>
                                查询本月个税申报
                            </Button>
                            <Button disabled={iitLoading} loading={loading} onClick={() => void handleSync()}>
                                同步申报结果
                            </Button>
                            <Button
                                type="primary"
                                href="https://12366.chinatax.gov.cn/"
                                target="_blank"
                                rel="noopener noreferrer"
                            >
                                前往电子税务局办理
                            </Button>
                        </div>
                    </div>

                    <TaxSyncStatus savedAt={syncedAt} message={rows.length ? emptyHint : undefined} />
                    <Table<TaxDeclarationRow>
                        columns={columns}
                        dataSource={displayed}
                        rowKey="key"
                        loading={loading}
                        pagination={false}
                        tableLayout="fixed"
                        scroll={{ x: 1200 }}
                        locale={{
                            emptyText: (
                                <div className="py-16 text-center text-[13px] text-(--muted-foreground)">
                                    {emptyHint || "所选税款所属期暂无申报记录"}
                                </div>
                            ),
                        }}
                    />
                </>
            )}

            {gate.installModal}
        </Card>
    );
}
