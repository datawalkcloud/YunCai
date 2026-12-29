import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { useAuth } from "@/auth/AuthContext";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";
import { readTaxSnapshots, syncTaxSnapshots, type BrowserTaxAccount } from "@/lib/tax-browser-snapshots";
import { resolveTaxPortalHomeUrl } from "@/lib/tax-regions";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { useEffect, useRef, useState } from "react";
import { Alert, Button, Table } from "antd";
import { isDeclarationTodoRow, readDeclarationTodosViaPlugin, requestDeclarationCorrection, type DeclarationTodoRow } from "@/lib/plugin-bridge";

const columns = [
    { title: "事项名称", dataIndex: "name" },
    { title: "办理期限", dataIndex: "dueDate", width: 150 },
    { title: "税局状态", dataIndex: "status", width: 130 },
];

export function TaxDeclarationTodos({ accountSetId, account, taxpayerNumber, authorizeCorrection }: {
    accountSetId: string;
    account?: BrowserTaxAccount;
    taxpayerNumber: string;
    authorizeCorrection?: () => Promise<void>;
}) {
    const { token } = useAuth();
    const gate = useTaxAssistantGate({ requiredCapability: "sharedTaxPortal" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(account);
    const [savedAt, setSavedAt] = useState<string>();
    const [rows, setRows] = useState<DeclarationTodoRow[] | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const inFlight = useRef(false);
    const configured = /^[0-9A-Z]{18}$/.test(taxpayerNumber);
    // 账套维护的报税省份对应的电子税务局后台入口，供「未登录税局」提示的超链接跳转。
    const portalUrl = resolveTaxPortalHomeUrl(account?.taxRegion);

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        if (!configured) return;
        let active = true;
        setLoading(true);
        void readTaxSnapshots(accountSetId, token, "todos", ["current"], isDeclarationTodoRow).then(([snapshot]) => {
            if (!active) return;
            setRows(snapshot?.rows ?? null);
            setSavedAt(snapshot?.savedAt);
        }).catch((err: Error) => {
            if (active) setError(err.message);
        }).finally(() => {
            if (active) setLoading(false);
        });
        return () => { active = false; };
    }, [activeTab, accountSetId, token, configured]);

    async function refresh() {
        if (!configured || inFlight.current) return;
        // 同步申报待办依赖浏览器插件实时读取：未连接时先弹安装引导。
        if (!await gate.ensureConnected()) return;
        inFlight.current = true;
        setLoading(true);
        setError(null);
        try {
            const [snapshot] = await syncTaxSnapshots(accountSetId, token, account, "todos", ["current"], isDeclarationTodoRow,
                async (taxpayer) => [{ rows: (await readDeclarationTodosViaPlugin(taxpayer)).rows }]);
            setRows(snapshot.rows);
            setSavedAt(snapshot.savedAt);
        } catch (err: unknown) {
            if (handleLoginError(err, () => void refresh())) return;
            setError(err instanceof Error ? err.message : "无法读取电子税务局申报待办，请重试。");
        } finally {
            inFlight.current = false;
            setLoading(false);
        }
    }

    async function openCorrection(todo: DeclarationTodoRow) {
        if (!authorizeCorrection || inFlight.current) return;
        inFlight.current = true;
        setOpening(true);
        setError(null);
        try {
            await authorizeCorrection();
            await requestDeclarationCorrection(taxpayerNumber, { action: "open", todo });
        } catch (err) {
            setError(err instanceof Error ? err.message : "无法打开税局更正与作废清单。");
        } finally {
            inFlight.current = false;
            setOpening(false);
        }
    }

    return (
        <section className="mb-5 rounded-lg border border-(--border) p-4" aria-label="电子税务局 · 本期应申报">
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h2 className="text-sm font-medium">电子税务局 · 本期应申报</h2>
                    <p className="mt-1 text-[13px] text-(--muted-foreground)">
                        待办所属征期由税局确定。请在当前浏览器登录税局后同步最新待办。
                    </p>
                </div>
                <Button loading={loading} disabled={!configured || opening} onClick={() => void refresh()}>
                    同步申报待办
                </Button>
            </div>
            {!configured && <Alert className="mt-3" type="warning" title="请先在当前账套资料中维护 18 位纳税人识别号。" />}
            {error && (
                <Alert
                    className="mt-3"
                    type="error"
                    showIcon
                    title={
                        <span>
                            {error}
                            {/* 提示要求「打开并登录电子税务局」时，直接给出账套维护省份的税局后台入口。 */}
                            {error.includes("登录") && error.includes("电子税务局") && (
                                <a className="ml-1 underline" href={portalUrl} target="_blank" rel="noopener noreferrer">
                                    前往电子税务局
                                </a>
                            )}
                        </span>
                    }
                />
            )}
            <TaxSyncStatus savedAt={savedAt} message={configured && !rows && !loading && !error ? "尚未保存申报待办。" : undefined} />
            {rows && (
                <Table<DeclarationTodoRow>
                    className="mt-3"
                    columns={authorizeCorrection ? [...columns, {
                        title: "操作", key: "correction", width: 150,
                        render: (_, row: DeclarationTodoRow) => row.canCorrect ? (
                            <Button type="link" disabled={opening} onClick={() => void openCorrection(row)}>更正／作废</Button>
                        ) : "—",
                    }] : columns}
                    dataSource={rows ?? []}
                    rowKey={(row) => `${row.name}|${row.dueDate}|${row.status}`}
                    size="small"
                    pagination={false}
                    locale={{ emptyText: "税局首页暂无本期应申报事项" }}
                />
            )}
            {gate.installModal}
            {loginModal}
        </section>
    );
}
