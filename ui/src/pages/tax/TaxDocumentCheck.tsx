import { useEffect, useState } from "react";
import { Alert, Button, Card, DatePicker, Table } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { useAuth } from "@/auth/AuthContext";
import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { certificateIssuePlugin, requestCertificateIssue } from "@/lib/certificate-issue";
import { trackBrowserTaxQuery } from "@/lib/browser-tax-task";
import { documentRows, isDocumentDetail, type DocumentDetail, type DocumentRow } from "@/lib/tax-document-rows";
import { formatAmount } from "@/lib/tax-format";
import { authorizeBrowserTaxQuery, queryTaxPayments, type BrowserTaxAccount } from "@/lib/tax-browser-queries";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";

export function TaxDocumentCheck({ accountSetId, account }: { accountSetId: string; account: BrowserTaxAccount }) {
    const { token } = useAuth();
    const gate = useTaxAssistantGate({ requiredCapability: "certificateDocuments" });
    const active = useKeepAliveActive();
    const [range, setRange] = useState<[Dayjs, Dayjs]>(() => {
        const end = dayjs().startOf("month").subtract(1, "day");
        return [end.startOf("year"), end];
    });
    const [data, setData] = useState<Awaited<ReturnType<typeof queryTaxPayments>>>();
    const [live, setLive] = useState<{ rows: DocumentDetail[]; at: string }>();
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState("");
    const from = range[0].format("YYYY-MM-DD");
    const to = range[1].format("YYYY-MM-DD");
    const today = dayjs().format("YYYY-MM-DD");
    const paymentStart = today.slice(0, 4) + "-01-01";

    useEffect(() => {
        if (!active) return;
        let current = true;
        setLoading(true);
        setError("");
        setData(undefined);
        setLive(undefined);
        void queryTaxPayments(accountSetId, token, paymentStart, today, account)
            .then((result) => { if (current) setData(result); })
            .catch((err: Error) => { if (current) setError(err.message); })
            .finally(() => { if (current) setLoading(false); });
        return () => { current = false; };
    }, [active, accountSetId, token, paymentStart, today, from, to, account]);

    async function sync() {
        if (!await gate.ensureConnected()) return;
        setLoading(true);
        setError("");
        try {
            await authorizeBrowserTaxQuery(accountSetId, token);
            const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
            if (!/^[A-Z0-9]{18}$/.test(taxpayerNumber)) throw new Error("请先维护当前账套的纳税人识别号。");
            const extensionId = await certificateIssuePlugin();
            const rows = await trackBrowserTaxQuery(accountSetId, token, "certificateDocuments", async () => {
                const reply = await requestCertificateIssue(extensionId, { action: "documents", taxpayerNumber, from, to });
                if (!Array.isArray(reply.documents) || !reply.documents.every(isDocumentDetail))
                    throw new Error("未取得文书式明细，请更新报税助手后重试。");
                return reply.documents;
            });
            setLive({ rows, at: new Date().toISOString() });
        } catch (err) {
            setError(err instanceof Error ? err.message : "文书式查询失败。");
        } finally {
            setLoading(false);
        }
    }

    return <Card>
        <div className="flex flex-wrap items-start gap-3 pb-3">
            <span className="flex h-8 shrink-0 items-center text-[13px] text-(--foreground)">税款所属期</span>
            <DatePicker.RangePicker value={range} disabled={loading} allowClear={false}
                onChange={(dates) => { if (dates?.[0] && dates[1]) setRange([dates[0], dates[1]]); }} />
            <TaxTip>文书式核对仅用于查看税局原凭证与入库日期，查询结果不会开具证明，也不在本页之外保存。</TaxTip>
            <Button type="primary" className="shrink-0" loading={loading} onClick={() => void sync()}>查询文书式明细</Button>
        </div>
        <Alert className="mb-4" type="info" showIcon title={live ? "税局文书式完税证明明细（只读）" : "已保存缴款明细汇总（仅供核对）"}
            description={`缴退款时间 ${paymentStart} 至 ${today}。${live ? "本次查询未开具证明，结果仅在当前页面显示。" : "点击查询文书式明细可核对税局原凭证和入库日期。"}`} />
        {error && <Alert type="error" title={error} />}
        <TaxSyncStatus savedAt={live?.at ?? data?.fetchedAt} message={live ? undefined : data?.message} />
        <Table<DocumentRow> rowKey="key" loading={loading} dataSource={documentRows(live?.rows ?? data?.rows ?? [], from, to)}
            pagination={false} columns={[
                { title: "原凭证号 / 征收项目及品目", dataIndex: "name" },
                { title: "税款所属期起", dataIndex: "periodStart" },
                { title: "税款所属期止", dataIndex: "periodEnd" },
                { title: "缴款日期", dataIndex: "paidOn", hidden: !!live },
                { title: "入（退）库日期", dataIndex: "treasuryDate", render: (value?: string) => value || "—" },
                { title: "实缴（退）金额", dataIndex: "amount", align: "right", render: formatAmount },
            ]} />
        {gate.installModal}
    </Card>;
}
