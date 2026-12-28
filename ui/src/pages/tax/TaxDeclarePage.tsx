import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { useCallback, useEffect, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { Card, App, Button, Table, Tag } from "antd";
import type { TableColumnsType } from "antd";
import { ComponentGridIcon } from "tdesign-icons-react";
import { useNavigate } from "react-router";

import { useTaxPeriod } from "./tax-period";
import { useAuth } from "@/auth/AuthContext";
import type { TaxDeclarationRow } from "@/lib/tax-portal";
import { authorizeBrowserTaxDeclaration, queryTaxDeclarations } from "@/lib/tax-browser-queries";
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
        render: (payable: number) => <span className="tabular-nums">{formatAmount(payable)}</span>,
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

    return (
        <Card>
            {queryAccount && (
                <TaxDeclarationTodos
                    key={`${accountSetId}:${taxpayerNumber}`}
                    accountSetId={accountSetId}
                    account={queryAccount}
                    taxpayerNumber={taxpayerNumber}
                    authorizeCorrection={() => authorizeBrowserTaxDeclaration(accountSetId, token)}
                />
            )}
            <div className="flex flex-wrap items-start justify-between gap-4" style={{ marginBottom: 16 }}>
                <div className="flex max-w-[860px] items-start gap-2 rounded-md border border-(--warn-border) bg-(--warn-bg) px-4 py-3 text-[13px] leading-6 text-(--warn-text)">
                    <ComponentGridIcon className="mt-1 shrink-0 text-[15px] text-(--warn-icon)" />
                    <div>
                        <div>
                            1、当前按顶部选择器的税款所属期（{period.year} 年 {period.month} 月）查询申报记录，
                            与账套记账期间独立。此页不推算申报期限或逾期状态，请以电子税务局的核定信息为准。
                        </div>
                        <div>
                            <Button
                                type="link"
                                onClick={() => navigate(setPath(accountSetId, "/tax/kinds"))}
                            >
                                【税费种管理】
                            </Button>{" "}
                            可同步查看税局核定范围。
                        </div>
                    </div>
                </div>

                <div className="flex shrink-0 flex-wrap items-center gap-3">
                    <Button loading={loading} onClick={() => void handleSync()}>
                        同步申报结果
                    </Button>
                    <Button
                        type="primary"
                        onClick={() => navigate(setPath(accountSetId, "/tax/login"))}
                    >
                        前往电子税务局办理
                    </Button>
                </div>
            </div>

            <TaxSyncStatus savedAt={syncedAt} message={rows.length ? emptyHint : undefined} />
            <Table<TaxDeclarationRow>
                columns={columns}
                dataSource={rows}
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

            {gate.installModal}
        </Card>
    );
}
