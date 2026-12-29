import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useCallback, useEffect, useRef, useState } from "react";
import { Card, App, Button, Modal, Table, Tooltip } from "antd";
import type { TableColumnsType } from "antd";
import { HelpCircleIcon } from "tdesign-icons-react";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";
import { describeTaxKinds } from "@/lib/tax-kind-display";
import { queryTaxKinds } from "@/lib/tax-browser-queries";
import type { TaxKindRow as ApiTaxKindRow } from "@/lib/tax-portal";

interface TaxItem {
    key: string;
    /** 征收品目，如销售货物 */
    name: string;
    /** 税率 / 征收率，如 3% */
    rate: string;
    validFrom: string;
    validTo: string;
    source: string;
}

interface TaxKindRow {
    key: string;
    /** 征收项目，如增值税 */
    project: string;
    /** 征收品目：仅税局已核定的项目可下钻 */
    items?: TaxItem[];
    /** 申报种类，如增值税及附加税费申报（小规模纳税人） */
    declareKind: string;
    /** 申报期限：月 / 季 / 年 / 次 */
    period: string;
    /** 申报选项：申报 / 代扣代缴 / 代收代缴 */
    option: string;
    validFrom: string;
    validTo: string;
    /** 数据来源：税局获取 / 手动新增 */
    source: string;
}

/** 接口行转表格行：补上 antd 需要的 key，品目明细也各自带 key。 */
function toLocalRows(apiRows: ApiTaxKindRow[]): TaxKindRow[] {
    return apiRows.map((row, index) => ({
        key: row.key || `tax-${index}`,
        project: row.project,
        declareKind: row.declareKind,
        period: row.period,
        option: row.option,
        validFrom: row.validFrom,
        validTo: row.validTo,
        source: row.source || "税局获取",
        items: row.items?.map((item, itemIndex) => ({
            key: `${row.key || index}-${itemIndex}`,
            name: item.name,
            rate: item.rate,
            validFrom: item.validFrom,
            validTo: item.validTo,
            source: item.source || "税局获取",
        })),
    }));
}

const itemColumns: TableColumnsType<TaxItem> = [
    { title: "征收品目", dataIndex: "name", key: "name" },
    { title: "税率/征收率", dataIndex: "rate", key: "rate", width: 130 },
    { title: "认定有效期起", dataIndex: "validFrom", key: "validFrom", width: 150 },
    { title: "认定有效期止", dataIndex: "validTo", key: "validTo", width: 150 },
    { title: "数据来源", dataIndex: "source", key: "source", width: 120 },
];

export function TaxKindsPage() {
    const { message } = App.useApp();
    const gate = useTaxAssistantGate({ requiredCapability: "taxKindsQuery" });
    const accountSetId = useCurrentAccountSetId();
    const account = useCurrentAccountSet();
    const { token } = useAuth();
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(account);
    const [hint, setHint] = useState<string>();
    const [rows, setRows] = useState<TaxKindRow[]>([]);
    const [levyType, setLevyType] = useState("");
    const [refreshing, setRefreshing] = useState(false);
    const [detail, setDetail] = useState<TaxKindRow | null>(null);
    const [syncedAt, setSyncedAt] = useState<string>();
    const requestId = useRef(0);

    const refreshTaxKinds = useCallback(async (sync = false) => {
        if (!accountSetId) return;
        const id = ++requestId.current;
        setRefreshing(true);
        try {
            const result = await queryTaxKinds(accountSetId, token, account, sync);
            if (id !== requestId.current) return;

            const next = toLocalRows(describeTaxKinds(result.rows, account));
            setRows(next);
            setSyncedAt(result.fetchedAt);
            setHint(result.message ?? undefined);
            setDetail(null);
            setLevyType(result.levyType?.trim() ?? "");
            if (sync && next.length > 0) {
                message.success(result.sourceRowCount === undefined
                    ? `已同步税费种认定信息，共 ${next.length} 条。`
                    : `税局返回 ${result.sourceRowCount} 条认定明细，展示 ${next.length} 项（含推算）。`);
            }
        } catch (err) {
            if (id !== requestId.current) return;
            if (sync && handleLoginError(err, () => void refreshTaxKinds(true))) return;
            const text = err instanceof Error && err.message ? err.message : "获取税费种认定信息失败，请稍后重试。";
            setHint(text);
            if (sync) message.error(text);
        } finally {
            if (id === requestId.current) setRefreshing(false);
        }
    }, [account, accountSetId, handleLoginError, message, token]);

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        void refreshTaxKinds();
    }, [activeTab, refreshTaxKinds]);

    /** 「同步税费种认定」是走浏览器插件的实时取数：未连接时先弹安装引导，不直接抛错。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await refreshTaxKinds(true);
    };

    const columns: TableColumnsType<TaxKindRow> = [
        {
            title: "征收项目",
            dataIndex: "project",
            key: "project",
            width: 180,
            render: (project: string, row) => (
                <span className="inline-flex items-center gap-2">
                    <span>{project}</span>
                    {!!row.items?.length && (
                        <Button type="link" onClick={() => setDetail(row)}>
                            征收品目
                        </Button>
                    )}
                </span>
            ),
        },
        { title: "申报种类", dataIndex: "declareKind", key: "declareKind", width: 340, render: (value: string) => value || "—" },
        { title: "申报期限", dataIndex: "period", key: "period", width: 120 },
        {
            title: (
                <span className="inline-flex items-center gap-1">
                    申报选项
                    <Tooltip title="申报选项用于区分自行申报、代扣代缴等申报方式，随税费种认定信息由税局下发。">
                        <HelpCircleIcon className="text-[12px] text-(--muted-foreground)" />
                    </Tooltip>
                </span>
            ),
            dataIndex: "option",
            key: "option",
            width: 140,
        },
        { title: "认定有效期起", dataIndex: "validFrom", key: "validFrom", width: 150 },
        { title: "认定有效期止", dataIndex: "validTo", key: "validTo", width: 150 },
        { title: "数据来源", dataIndex: "source", key: "source", width: 120 },
    ];

    return (
        <>
            <Card>
                <div className="flex flex-wrap items-start gap-3 pb-3">
                    <TaxTip>
                        1、若税费种认定信息有变更，请点击右侧「同步税费种认定」从电子税务局更新。
                        <br />
                        2、税局未返回的项目按账套资格与申报周期推算补充，仅供核对，请以税局核定为准。
                    </TaxTip>
                    <div className="flex shrink-0 flex-wrap items-center gap-2">
                        {levyType && (
                            <Tooltip title="征收类型由电子税务局按户认定（服务型 / 货物型等），决定税局给企业推送哪套申报表与征收品目；随税费种认定信息一并取回，税局没回时不显示。">
                                <span className="inline-flex h-8 cursor-help items-center gap-1 rounded-md border border-(--border) bg-(--card) px-3 text-[13px] text-(--muted-foreground)">
                                    征收类型：
                                    <span className="font-medium text-(--foreground)">{levyType}</span>
                                </span>
                            </Tooltip>
                        )}
                        <Button type="primary" loading={refreshing} onClick={() => void handleSync()}>
                            同步税费种认定
                        </Button>
                    </div>
                </div>

                <TaxSyncStatus savedAt={syncedAt} message={hint} />
                <div className="min-h-0 flex-1">
                    <Table<TaxKindRow>
                        columns={columns}
                        dataSource={rows}
                        rowKey="key"
                        tableLayout="fixed"
                        loading={refreshing}
                        pagination={false}
                        scroll={{ x: 1500 }}
                        locale={{ emptyText: <span className="block py-10 text-[13px] text-(--muted-foreground)">暂无税费种认定信息</span> }}
                    />
                </div>

                <p className="pb-5 pt-3 text-[12.5px] leading-5 text-(--muted-foreground)">
                    缺失的申报表名称按账套资格和申报周期补充。标为“账套推算”的项目供核对，未取得税局认定有效期。
                </p>
            </Card>

            <Modal
                open={detail !== null}
                title={detail ? `${detail.project} · 征收品目` : ""}
                width={780}
                onCancel={() => setDetail(null)}
                footer={<Button onClick={() => setDetail(null)}>关闭</Button>}
            >
                {detail?.items && detail.items.length > 0 ? (
                    <>
                        <Table<TaxItem>
                            columns={itemColumns}
                            dataSource={detail.items}
                            rowKey="key"
                            tableLayout="fixed"
                            pagination={false}
                            scroll={{ x: 720 }}
                        />
                        <p className="mt-3 text-[12.5px] leading-5 text-(--muted-foreground)">
                            征收品目随税费种认定信息一并从税局获取。
                        </p>
                    </>
                ) : (
                    <div className="py-8 text-center text-[13px] text-(--muted-foreground)">该征收项目没有可查看的征收品目。</div>
                )}
            </Modal>

            {gate.installModal}
            {loginModal}
        </>
    );
}
