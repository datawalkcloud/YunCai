import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { readTaxSnapshots, syncTaxSnapshots, type BrowserTaxAccount } from "@/lib/tax-browser-snapshots";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useEffect, useRef, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Table, type TableColumnsType } from "antd";
import { fetchMyPermissions } from "@/api/security";
import { trackBrowserTaxQuery } from "@/lib/browser-tax-task";
import dayjs, { type Dayjs } from "dayjs";
import { useAccountSets } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { useAuth } from "@/auth/AuthContext";
import { isDeclarationCorrectionRow, requestDeclarationCorrection, type DeclarationCorrectionRow } from "@/lib/plugin-bridge";
import { authorizeBrowserTaxDeclaration } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";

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
    const gate = useTaxAssistantGate({ requiredCapability: "correctionMenu" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续刚才的同步或办理操作。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(account);
    const [savedAt, setSavedAt] = useState<string>();
    const [rows, setRows] = useState<DeclarationCorrectionRow[] | null>(null);
    const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(() => [dayjs().startOf("year"), dayjs()]);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const busy = useRef(false);
    const configured = /^[0-9A-Z]{18}$/.test(taxpayerNumber);

    const from = range?.[0]?.format("YYYY-MM-DD");
    const to = range?.[1]?.format("YYYY-MM-DD");
    const activeTab = useKeepAliveActive();
    const fullYear = from === dayjs().startOf("year").format("YYYY-MM-DD") && to === dayjs().format("YYYY-MM-DD");
    useEffect(() => {
        if (!activeTab || !configured) return;
        setRows(null);
        setSavedAt(undefined);
        setError(null);
        if (!fullYear) { setLoading(false); return; }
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
    }, [activeTab, accountSetId, token, configured, fullYear, from, to]);

    async function refresh() {
        if (!configured || busy.current) return;
        busy.current = true;
        setLoading(true);
        setError(null);
        try {
            if (!token) throw new Error("请先登录云财。");
            if (!from || !to) throw new Error("请选择申报日期。");
            // 部分区间只显示本次查询，避免覆盖年初至今的办理清单。
            if (!fullYear) {
                const access = await fetchMyPermissions(accountSetId, token);
                if (!access.isAdmin && !access.permissions.includes("tax.edit")) throw new Error("同步数据需要此账套的税务编辑权限。");
                const result = await trackBrowserTaxQuery(accountSetId, token, "corrections",
                    () => requestDeclarationCorrection(taxpayerNumber, { action: "list", from, to }));
                setRows(result);
                setSavedAt(new Date().toISOString());
                return;
            }
            const [snapshot] = await syncTaxSnapshots(accountSetId, token, account, "corrections", ["current"], isDeclarationCorrectionRow,
                async (taxpayer) => [{ rows: await requestDeclarationCorrection(taxpayer, { action: "list", from, to }) }]);
            setRows(snapshot.rows);
            setSavedAt(snapshot.savedAt);
        } catch (err) {
            if (handleLoginError(err, () => void refresh())) return;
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
            await requestDeclarationCorrection(taxpayerNumber, { action: "open", row, from, to });
        } catch (err) {
            if (handleLoginError(err, () => void open(row))) return;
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
    const displayed = rows?.filter((row) => (!from || row.declaredOn >= from) && (!to || row.declaredOn <= to)) ?? [];

    return (
        <Card>
            <div className="flex flex-wrap items-start gap-3 pb-3">
                <span id="correction-date-label" className="shrink-0 text-[13px] text-(--foreground)">
                    申报日期
                </span>
                <DatePicker.RangePicker
                    aria-labelledby="correction-date-label"
                    allowClear={false}
                    disabled={loading || opening}
                    disabledDate={(date) => date.isAfter(dayjs(), "day")}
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
                        打开申报更正与作废
                    </Button>
                </div>
            </div>
            {error && <Alert className="mb-3" type="error" showIcon title={error} />}
            <TaxSyncStatus savedAt={savedAt} message={fullYear ? undefined : "自选期间仅展示本次查询结果，不覆盖全年清单。"} />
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
                插件会核对当前纳税人，依次进入“我要办税 → 税费申报及缴纳 → 申报更正 → 申报更正与作废”。具体操作请在税局确认。
            </p>
            {gate.installModal}
            {loginModal}
        </Card>
    );
}
