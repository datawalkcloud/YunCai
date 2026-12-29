import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { readTaxSnapshots, syncTaxSnapshots, type BrowserTaxAccount } from "@/lib/tax-browser-snapshots";
import { TaxDeclarationTodos } from "./TaxDeclarationTodos";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useEffect, useRef, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Table, Tabs, type TableColumnsType } from "antd";
import { historyStart } from "@/lib/tax-format";
import dayjs, { type Dayjs } from "dayjs";
import { useAccountSets } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { useAuth } from "@/auth/AuthContext";
import { isDeclarationCorrectionRow, requestDeclarationCorrection, type DeclarationCorrectionRow } from "@/lib/plugin-bridge";
import { correctionHistory } from "@/lib/tax-report-rows";
import { authorizeBrowserTaxDeclaration, queryDeclarationHistory } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";

export function TaxCorrectionPage() {
    const account = useCurrentAccountSet();
    const { loading, error } = useAccountSets();
    if (!account) {
        return <Card><Alert type={error ? "error" : "info"} showIcon
            title={error ?? (loading ? "正在读取当前账套资料…" : "未找到当前账套，请切换到账套后重试。")} /></Card>;
    }

    const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
    return <CorrectionList
        key={`${account.id}:${taxpayerNumber}`}
        accountSetId={account.id}
        taxpayerNumber={taxpayerNumber}
        account={account}
    />;
}

function CorrectionList({ accountSetId, taxpayerNumber, account }: {
    accountSetId: string; taxpayerNumber: string; account: BrowserTaxAccount;
}) {
    const { token } = useAuth();
    const { message } = App.useApp();
    /** 打开税局办理页依赖插件：未连接时先弹安装引导，而不是直接报底层错误。 */
    const gate = useTaxAssistantGate({ requiredCapability: "sharedTaxPortal" });
    const [savedAt, setSavedAt] = useState<string>();
    const [rows, setRows] = useState<DeclarationCorrectionRow[] | null>(null);
    const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(() => [dayjs(historyStart()), dayjs()]);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const [error, setError] = useState<string | null>(null);
    /** 业务分成两个页签，每个页签只放一张表，不再把两张表上下堆在同一页。 */
    const [view, setView] = useState<"records" | "todos">("records");
    const busy = useRef(false);
    const configured = /^[0-9A-Z]{18}$/.test(taxpayerNumber);

    const from = range?.[0]?.format("YYYY-MM-DD");
    const to = range?.[1]?.format("YYYY-MM-DD");
    const [history, setHistory] = useState<Awaited<ReturnType<typeof queryDeclarationHistory>>>();
    const activeTab = useKeepAliveActive();
    useEffect(() => {
        let active = true;
        setHistory(undefined);
        if (!activeTab || !configured || !from || !to) return;
        void queryDeclarationHistory(accountSetId, token, from, to, account)
            .then((result) => { if (active) setHistory(result); })
            .catch((err: Error) => { if (active) setError(err.message); });
        return () => { active = false; };
    }, [activeTab, configured, from, to, accountSetId, token, account]);
    useEffect(() => {
        if (!activeTab || !configured) return;
        let active = true;
        setLoading(true);
        void readTaxSnapshots(accountSetId, token, "corrections", ["current"], isDeclarationCorrectionRow).then(([snapshot]) => {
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
        if (!configured || busy.current) return;
        busy.current = true;
        setLoading(true);
        setError(null);
        try {
            const [snapshot] = await syncTaxSnapshots(accountSetId, token, account, "corrections", ["current"], isDeclarationCorrectionRow,
                async (taxpayer) => [{ rows: await requestDeclarationCorrection(taxpayer, { action: "list" }) }]);
            setRows(snapshot.rows);
            setSavedAt(snapshot.savedAt);
            if (from && to) setHistory(await queryDeclarationHistory(accountSetId, token, from, to, account, true));
        } catch (err) {
            setError(err instanceof Error ? err.message : "同步税局清单失败，请重试。");
        } finally {
            busy.current = false;
            setLoading(false);
        }
    }

    async function open(row?: DeclarationCorrectionRow) {
        if (!configured || busy.current) return;
        // 「在税局办理」是插件实时动作：未连接时弹安装引导，不触发业务。
        if (!await gate.ensureConnected()) return;
        busy.current = true;
        setOpening(true);
        try {
            await authorizeBrowserTaxDeclaration(accountSetId, token);
            await requestDeclarationCorrection(taxpayerNumber, { action: "open", row });
        } catch (err) {
            message.error(err instanceof Error ? err.message : "无法打开税局办理页面。");
        } finally {
            busy.current = false;
            setOpening(false);
        }
    }

    const columns: TableColumnsType<DeclarationCorrectionRow> = [
        { title: "申报表单", dataIndex: "form" },
        { title: "所属期起", dataIndex: "periodStart", width: 120 },
        { title: "所属期止", dataIndex: "periodEnd", width: 120 },
        { title: "申报日期", dataIndex: "declaredOn", width: 120 },
        { title: "应补（退）税额", dataIndex: "amount", width: 140, align: "right" },
        {
            title: "操作", key: "action", width: 200,
            render: (_, row) => row.actions.length === 0 ? "—" : row.actions.map((action) => (
                <Button key={action} type="link" disabled={loading || opening} onClick={() => void open(row)}>
                    在税局{action}
                </Button>
            )),
        },
    ];
    const displayed = correctionHistory(rows ?? [], history?.rows ?? []).filter((row) => (!from || row.declaredOn >= from) && (!to || row.declaredOn <= to))
        .sort((a, b) => b.declaredOn.localeCompare(a.declaredOn));

    return (
        <Card>
            <Tabs
                activeKey={view}
                onChange={(key) => setView(key as "records" | "todos")}
                items={[
                    { key: "records", label: "作废与更正" },
                    { key: "todos", label: "可更正／作废事项" },
                ]}
                tabBarStyle={{ marginBottom: 12 }}
            />

            {view === "todos" ? (
                <TaxDeclarationTodos
                    accountSetId={accountSetId}
                    account={account}
                    taxpayerNumber={taxpayerNumber}
                    authorizeCorrection={() => authorizeBrowserTaxDeclaration(accountSetId, token)}
                    syncCorrectionList={refresh}
                />
            ) : (
                <>
                    <div className="flex flex-wrap items-start gap-3 pb-3">
                        <span id="correction-date-label" className="shrink-0 text-[13px] text-(--foreground)">
                            申报日期
                        </span>
                        <DatePicker.RangePicker
                            aria-labelledby="correction-date-label"
                            allowClear={false}
                            disabled={loading}
                            value={range}
                            onChange={setRange}
                        />
                        <TaxTip>
                            作废成功后请及时重新申报，避免逾期；办理完成后可点击「同步税局清单」刷新本页记录。
                        </TaxTip>
                        <div className="flex shrink-0 flex-wrap items-center gap-2">
                            <Button loading={loading} disabled={!configured || opening} onClick={() => void refresh()}>
                                同步税局清单
                            </Button>
                            <Button type="primary" loading={opening} disabled={!configured || loading} onClick={() => void open()}>
                                打开税局办理清单
                            </Button>
                        </div>
                    </div>
                    {error && <Alert className="mb-3" type="error" showIcon title={error} />}
                    <TaxSyncStatus savedAt={savedAt} message={history?.message} />
                    {displayed.some((row) => row.position < 0) && (
                        <p className="mb-3 text-[12.5px] text-(--muted-foreground)">
                            历史申报仅供核对，操作栏仅显示税局当前提供的办理入口。
                        </p>
                    )}
                    <Table<DeclarationCorrectionRow>
                        columns={columns}
                        dataSource={displayed}
                        rowKey="position"
                        loading={loading}
                        tableLayout="fixed"
                        scroll={{ x: 920 }}
                        pagination={{
                            defaultPageSize: 20,
                            showSizeChanger: true,
                            showTotal: (total) => `共 ${total} 条记录`,
                        }}
                        locale={{ emptyText: rows ? "没有符合条件的申报表" : "请同步税局清单" }}
                    />
                    <p className="mt-4 text-[12.5px] leading-5 text-(--muted-foreground)">
                        插件会核对电子税务局当前登录的纳税人。请在税局确认办理，办完后可重新同步清单。
                    </p>
                </>
            )}
            {gate.installModal}
        </Card>
    );
}
