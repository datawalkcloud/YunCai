import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { useCallback, useEffect, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { Card, Button, DatePicker, Table } from "antd";
import type { TableColumnsType } from "antd";
import {
    CalendarIcon,
    InfoCircleIcon,
} from "tdesign-icons-react";
import dayjs, { type Dayjs } from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import type { TaxPayableRow } from "@/lib/tax-portal";
import { queryTaxPayables } from "@/lib/tax-browser-queries";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";

type PayRow = TaxPayableRow;

const fmtMoney = (value: number) =>
    value.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export function TaxPaymentPayPage() {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const queryAccount = useCurrentAccountSet();
    const { token } = useAuth();
    /** 同步申报金额依赖浏览器插件实时取数：未连接时先弹安装引导。 */
    const gate = useTaxAssistantGate({ requiredCapability: "enterpriseQuery" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(queryAccount);

    const [rows, setRows] = useState<PayRow[]>([]);
    const [month, setMonth] = useState<Dayjs>(() => dayjs().subtract(1, "month").startOf("month"));
    const [loading, setLoading] = useState(false);
    const [syncedAt, setSyncedAt] = useState<string>();
    const requestId = useRef(0);
    const [hint, setHint] = useState<string | null>(null);

    const monthKey = month.format("YYYYMM");

    const load = useCallback(
        async (targetMonth: string, sync = false) => {
            if (!accountSetId) return;
            const id = ++requestId.current;
            setLoading(true);
            try {
                const result = await queryTaxPayables(accountSetId, token, targetMonth, queryAccount, sync);
                if (id !== requestId.current) return;

                const list = result.rows ?? [];
                setRows(list);
                setSyncedAt(result.fetchedAt);
                // 取自申报记录时税局不说缴款状态，这句提示要留在页面上。
                setHint(result.message ?? null);
            } catch (err) {
                if (id !== requestId.current) return;
                if (sync && handleLoginError(err, () => void load(targetMonth, true))) return;
                if (!sync) setRows([]);
                setHint(err instanceof Error && err.message ? err.message : "读取税局应缴税款失败，请稍后重试。");
            } finally {
                if (id === requestId.current) setLoading(false);
            }
        },
        [accountSetId, handleLoginError, queryAccount, token],
    );

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        void load(monthKey);
    }, [activeTab, load, monthKey]);

    /** 「同步申报金额」是插件实时动作：未连接时弹安装引导，不触发取数。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await load(monthKey, true);
    };

    const columns: TableColumnsType<PayRow> = [
        {
            title: "序号",
            key: "serial",
            width: 60,
            align: "center",
            render: (_, __, index) => index + 1,
        },
        { title: "申报种类", dataIndex: "kind", key: "kind", width: 260 },
        { title: "所属期起", dataIndex: "periodStart", key: "periodStart", width: 110 },
        { title: "所属期止", dataIndex: "periodEnd", key: "periodEnd", width: 110 },
        {
            title: "应补（退）税额",
            dataIndex: "refund",
            key: "refund",
            width: 130,
            align: "right",
            render: (value: number | null) => value === null ? "—" : fmtMoney(value),
        },
    ];

    return (
        <Card>
            <div className="flex flex-wrap items-start gap-3 pb-3">
                <span className="flex h-8 shrink-0 items-center gap-2 text-[13px] text-(--foreground)">
                    税款所属期：
                    <DatePicker
                        picker="month"
                        allowClear={false}
                        value={month}
                        format="YYYY-MM"
                        suffixIcon={<CalendarIcon />}
                        className="w-[130px]"
                        onChange={(value) => {
                            if (value) {
                                setMonth(value);
                            }
                        }}
                    />
                </span>
                <TaxTip>
                    本页按当前选择的税款所属期读取申报应补（退）税额；如金额有变化，请点击右侧「同步申报金额」重新取数。
                </TaxTip>
                <div className="flex shrink-0 flex-wrap items-center gap-2">
                    <Button loading={loading} onClick={() => void handleSync()}>
                        同步申报金额
                    </Button>
                    <Button
                        type="primary"
                        href="https://12366.chinatax.gov.cn/"
                        target="_blank"
                        rel="noopener noreferrer"
                    >
                        前往电子税务局缴款
                    </Button>
                </div>
            </div>

            <TaxSyncStatus savedAt={syncedAt} />
            {hint && rows.length > 0 && (
                <div className="mb-2 flex items-center gap-1.5 text-[12.5px] text-(--muted-foreground)">
                    <InfoCircleIcon className="text-(--brand)" />
                    {hint}
                </div>
            )}

            <div className="min-h-0 flex-1">
                <Table<PayRow>
                    columns={columns}
                    dataSource={rows}
                    rowKey="key"
                    tableLayout="fixed"
                    pagination={false}
                    scroll={{ x: 680 }}
                    loading={loading}
                    locale={{
                        emptyText: (
                            <span className="block py-16 text-[13px] text-(--muted-foreground)">{hint ?? "暂无数据"}</span>
                        ),
                    }}
                />
            </div>
            {gate.installModal}
            {loginModal}
        </Card>
    );
}
