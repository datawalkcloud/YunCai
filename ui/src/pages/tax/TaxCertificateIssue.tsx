import { useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { useEffect, useRef, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Modal, Table } from "antd";
import type { TableColumnsType } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { useAuth } from "@/auth/AuthContext";
import { useStepUp } from "@/lib/step-up";
import { authorizeBrowserTaxQuery } from "@/lib/tax-browser-queries";
import {
    readTaxSnapshots, syncTaxSnapshots, taxSnapshotSummary, taxSnapshotWindow, taxSnapshotYears,
    type BrowserTaxAccount, type BrowserTaxSnapshot,
} from "@/lib/tax-browser-snapshots";
import { TaxSyncStatus } from "./TaxSyncStatus";
import { TaxTip } from "./TaxTip";
import { apiErrorMessage } from "@/lib/api-client";
import {
    authorizeCertificateIssue,
    CertificateIssueUnknown,
    certificateIssuePlugin,
    requestCertificateIssue,
    type CertificateIssueReceipt,
    type CertificateVoucher,
} from "@/lib/certificate-issue";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";

type DateRange = [Dayjs, Dayjs];
function isCertificateVoucher(value: unknown): value is CertificateVoucher {
    if (!value || typeof value !== "object") return false;
    const row = value as Partial<Record<keyof CertificateVoucher, unknown>>;
    return [row.voucherNo, row.periodStart, row.periodEnd, row.paidOn, row.amountText].every((field) => typeof field === "string");
}
interface PendingPreview { id: string; extensionId: string; voucher: CertificateVoucher }
type FinishedIssue = PendingPreview & { receipt: CertificateIssueReceipt };

export function TaxCertificateIssue({ accountSetId, taxpayerNumber, account }: { accountSetId: string; taxpayerNumber: string; account: BrowserTaxAccount }) {
    const { token } = useAuth();
    const { run: withStepUp } = useStepUp();
    const { message } = App.useApp();
    /** 同步 / 预览依赖浏览器插件；未连接时先弹安装引导。开具本身走既有 step-up 流程，不被检测自动触发。 */
    const gate = useTaxAssistantGate({ requiredCapability: "certificateIssue" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续刚才的同步或预览操作。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(account);
    const [range, setRange] = useState<DateRange>(() => [dayjs().startOf("year"), dayjs().startOf("day")]);
    const [snapshots, setSnapshots] = useState<BrowserTaxSnapshot<CertificateVoucher>[]>([]);
    const [loadingSaved, setLoadingSaved] = useState(true);
    const [issuedVoucher, setIssuedVoucher] = useState<CertificateVoucher | null>(null);
    const [preview, setPreview] = useState<PendingPreview | null>(null);
    const [receipt, setReceipt] = useState<FinishedIssue | null>(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const operation = useRef(false);

    const from = range[0].format("YYYY-MM-DD");
    const to = range[1].format("YYYY-MM-DD");
    const scopes = taxSnapshotYears(from, to);
    const filtered = snapshots.flatMap((snapshot) => snapshot.rows)
        .filter((row) => row.paidOn >= from && row.paidOn <= to && row.voucherNo !== issuedVoucher?.voucherNo);
    const summary = taxSnapshotSummary(scopes, snapshots);

    const activeTab = useKeepAliveActive();
    useEffect(() => {
        if (!activeTab) return;
        let active = true;
        const years = taxSnapshotYears(from, to);
        setError(null);
        setLoadingSaved(true);
        if (!years.length) {
            setSnapshots([]);
            setLoadingSaved(false);
            return;
        }
        void readTaxSnapshots(accountSetId, token, "certificateVouchers", years, isCertificateVoucher).then((data) => {
            if (active) setSnapshots(data);
        }).catch((err: Error) => {
            if (active) {
                setSnapshots([]);
                setError(err.message);
            }
        }).finally(() => {
            if (active) setLoadingSaved(false);
        });
        return () => { active = false; };
    }, [activeTab, accountSetId, token, from, to]);

    async function run(action: () => Promise<void>) {
        if (operation.current) return;
        operation.current = true;
        setBusy(true);
        setError(null);
        try {
            await action();
        } catch (cause) {
            if (handleLoginError(cause, () => void run(action))) return;
            setError(await apiErrorMessage(cause, "完税证明操作失败，请稍后重试。"));
        } finally {
            operation.current = false;
            setBusy(false);
        }
    }

    /** 同步 / 预览前先确保插件已连接；未连接时弹安装引导，不进入插件调用。 */
    const handleSync = async () => {
        if (!await gate.ensureConnected()) return;
        await run(sync);
    };
    const handlePreview = async (voucher: CertificateVoucher) => {
        if (!await gate.ensureConnected()) return;
        await run(() => showPreview(voucher));
    };

    async function sync() {
        if (!scopes.length) throw new Error("同步日期区间不能超过三个自然年。");
        const data = await syncTaxSnapshots(accountSetId, token, account, "certificateVouchers", scopes, isCertificateVoucher, async (taxpayer) => {
            const extensionId = await certificateIssuePlugin();
            const result: { rows: CertificateVoucher[] }[] = [];
            for (const scope of scopes) {
                const window = taxSnapshotWindow(scope);
                if (window.from > window.to) throw new Error("同步日期不能晚于今天。");
                const response = await requestCertificateIssue(extensionId, { action: "list", taxpayerNumber: taxpayer, ...window });
                if (!Array.isArray(response.rows)) throw new Error("无法识别税局的可开具凭证明细。");
                result.push({ rows: response.rows });
            }
            return result;
        });
        setSnapshots(data);
    }

    async function showPreview(voucher: CertificateVoucher) {
        await authorizeBrowserTaxQuery(accountSetId, token);
        const extensionId = await certificateIssuePlugin();
        const result = await requestCertificateIssue(extensionId, {
            action: "preview", taxpayerNumber, ...taxSnapshotWindow(voucher.paidOn.slice(0, 4)), voucher,
        });
        if (!result.previewId || !result.voucher) throw new Error("税局未返回有效的证明预览。");
        setReceipt(null);
        setPreview({ id: result.previewId, extensionId, voucher: result.voucher });
    }

    async function issue() {
        if (!preview) return;
        const grant = await withStepUp((headers) =>
            authorizeCertificateIssue(accountSetId, token, preview.id, preview.voucher.voucherNo, headers));
        // 发出开具指令后关闭确认入口。即使通信中断，也需先核对税局开具记录。
        setPreview(null);
        const response = await requestCertificateIssue(preview.extensionId, { action: "issue", previewId: preview.id, grant });
        if (!response.receipt) throw new CertificateIssueUnknown("未收到可核对的开具结果，请先查看税局开具记录。");
        setReceipt({ ...preview, receipt: response.receipt });
        setIssuedVoucher(preview.voucher);
    }

    function cancel() {
        if (!preview || operation.current) return;
        const current = preview;
        setPreview(null);
        void requestCertificateIssue(current.extensionId, { action: "cancel", previewId: current.id }).catch(() => {});
    }

    const columns: TableColumnsType<CertificateVoucher> = [
        { title: "原凭证号", dataIndex: "voucherNo" },
        { title: "税款所属期起", dataIndex: "periodStart" },
        { title: "税款所属期止", dataIndex: "periodEnd" },
        { title: "入（退）库日期", dataIndex: "paidOn" },
        { title: "实缴（退）金额", dataIndex: "amountText", align: "right" },
        { title: "操作", width: 100, render: (_, row) => (
            <Button type="link" disabled={busy} onClick={() => void handlePreview(row)}>预览</Button>
        ) },
    ];

    return <Card>
        <div className="flex flex-wrap items-start gap-3 pb-3">
            <span className="flex h-8 shrink-0 items-center text-[13px] text-(--foreground)">缴退款时间</span>
            <DatePicker.RangePicker
                allowClear={false}
                value={range}
                disabled={busy}
                onChange={(value) => {
                    if (value?.[0] && value[1]) {
                        setRange([value[0], value[1]]);
                        setSnapshots([]);
                    }
                }}
            />
            <TaxTip>请选择三年以内的缴退款时间，点击「同步可开具凭证」后，对需要开具的凭证逐条预览并确认。</TaxTip>
            <Button type="primary" className="shrink-0" loading={busy || loadingSaved} onClick={() => void handleSync()}>
                同步可开具凭证
            </Button>
        </div>
        <TaxSyncStatus savedAt={summary.fetchedAt} message={!scopes.length ? "请选择三年以内的区间。" : loadingSaved ? null : summary.message} />
        {error && <Alert className="mb-4" type="error" showIcon title={error} />}
        {receipt && (
            <Alert
                className="mb-4"
                type="success"
                showIcon
                title="税局开具成功"
                description={`税费金额合计 ${receipt.receipt.total} 元，${receipt.receipt.files} 份文件，开具于 ${receipt.receipt.issuedAt}。`}
                action={<Button loading={busy} onClick={() => void run(async () => {
                    await requestCertificateIssue(receipt.extensionId, { action: "download", previewId: receipt.id });
                    message.info("已请求税局下载 PDF，可在 Chrome 下载列表查看。");
                })}>下载 PDF</Button>}
            />
        )}
        <Table<CertificateVoucher>
            columns={columns}
            dataSource={filtered}
            loading={loadingSaved}
            rowKey={(row) => `${row.voucherNo}|${row.periodStart}|${row.periodEnd}|${row.paidOn}`}
            pagination={false}
            locale={{ emptyText: "所选日期内暂无已保存的可开具凭证" }}
        />
        {preview && (
            <Modal
                open
                title="确认开具税收完税证明"
                okText="确认开具"
                cancelText="取消"
                confirmLoading={busy}
                closable={!busy}
                keyboard={!busy}
                maskClosable={!busy}
                onCancel={cancel}
                onOk={() => void run(issue)}
            >
                <p>请先核对 Chrome 中的税局 PDF 预览。确认后，插件将向电子税务局提交开具。</p>
                <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2">
                    <dt>原凭证号</dt><dd>{preview.voucher.voucherNo}</dd>
                    <dt>税款所属期</dt><dd>{preview.voucher.periodStart} 至 {preview.voucher.periodEnd}</dd>
                    <dt>入（退）库日期</dt><dd>{preview.voucher.paidOn}</dd>
                    <dt>实缴（退）金额</dt><dd>{preview.voucher.amountText}</dd>
                </dl>
                {error && <Alert className="mt-4" type="error" showIcon title={error} />}
            </Modal>
        )}
            {gate.installModal}
            {loginModal}
    </Card>;
}
