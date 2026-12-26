import { useRef, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Table, type TableColumnsType } from "antd";
import type { Dayjs } from "dayjs";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { useAuth } from "@/auth/AuthContext";
import { requestDeclarationCorrection, type DeclarationCorrectionRow } from "@/lib/plugin-bridge";
import { authorizeBrowserTaxDeclaration, authorizeBrowserTaxQuery } from "@/lib/tax-browser-queries";

export function TaxCorrectionPage() {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const account = useCurrentAccountSet();
    const taxpayerNumber = account?.taxpayerNumber?.trim().toUpperCase() ?? "";
    return <CorrectionList
        key={`${accountSetId}:${taxpayerNumber}`}
        accountSetId={accountSetId}
        taxpayerNumber={taxpayerNumber}
        supported={account?.taxRegion === "浙江省"}
    />;
}

function CorrectionList({ accountSetId, taxpayerNumber, supported }: {
    accountSetId: string; taxpayerNumber: string; supported: boolean;
}) {
    const { token } = useAuth();
    const { message } = App.useApp();
    const [rows, setRows] = useState<DeclarationCorrectionRow[] | null>(null);
    const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(null);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const busy = useRef(false);
    const configured = supported && /^[0-9A-Z]{18}$/.test(taxpayerNumber);

    async function refresh() {
        if (!configured || busy.current) return;
        busy.current = true;
        setLoading(true);
        setError(null);
        try {
            await authorizeBrowserTaxQuery(accountSetId, token);
            setRows(await requestDeclarationCorrection(taxpayerNumber, { action: "list" }));
        } catch (err) {
            setRows(null);
            setError(err instanceof Error ? err.message : "同步税局清单失败，请重试。");
        } finally {
            busy.current = false;
            setLoading(false);
        }
    }

    async function open(row?: DeclarationCorrectionRow) {
        if (!configured || busy.current) return;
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
        { title: "应补退税额", dataIndex: "amount", width: 130, align: "right" },
        {
            title: "操作", key: "action", width: 200,
            render: (_, row) => row.actions.length === 0 ? "—" : row.actions.map((action) => (
                <Button key={action} type="link" disabled={loading || opening} onClick={() => void open(row)}>
                    在税局{action}
                </Button>
            )),
        },
    ];
    const from = range?.[0]?.format("YYYY-MM-DD");
    const to = range?.[1]?.format("YYYY-MM-DD");
    const displayed = rows?.filter((row) => (!from || row.declaredOn >= from) && (!to || row.declaredOn <= to));

    return (
        <Card>
            <div className="mb-4 flex flex-wrap items-center gap-3">
                <Button type="primary" loading={loading} disabled={!configured || opening} onClick={() => void refresh()}>
                    同步税局清单
                </Button>
                <Button loading={opening} disabled={!configured || loading} onClick={() => void open()}>
                    打开税局办理清单
                </Button>
                <span id="correction-date-label" className="text-sm">筛选已同步的申报日期</span>
                <DatePicker.RangePicker aria-labelledby="correction-date-label" value={range} onChange={setRange} />
            </div>
            {!configured && <Alert className="mb-3" type="warning" showIcon
                title={supported ? "请先在当前账套维护 18 位纳税人识别号。" : "当前仅支持浙江电子税务局。"} />}
            {error && <Alert className="mb-3" type="error" showIcon title={error} />}
            <Table<DeclarationCorrectionRow>
                columns={columns}
                dataSource={displayed ?? []}
                rowKey="position"
                loading={loading}
                scroll={{ x: 920 }}
                pagination={{ defaultPageSize: 20, showSizeChanger: true, showTotal: (total) => `共 ${total} 条` }}
                locale={{ emptyText: rows ? "没有符合条件的申报表" : "请同步税局清单" }}
            />
            <p className="mt-4 text-[13px] text-(--muted-foreground)">
                按税局办理清单的默认日期范围同步。请在税局核对申报表并确认提交，办完后可重新同步。
            </p>
        </Card>
    );
}
