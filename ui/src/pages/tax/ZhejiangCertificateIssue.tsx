import { useRef, useState } from "react";
import { Alert, App, Button, Card, DatePicker, Modal, Table } from "antd";
import type { TableColumnsType } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { useAuth } from "@/auth/AuthContext";
import { useStepUp } from "@/lib/step-up";
import { authorizeBrowserTaxQuery } from "@/lib/tax-browser-queries";
import { apiErrorMessage } from "@/lib/api-client";
import {
    authorizeCertificateIssue,
    CertificateIssueUnknown,
    certificateIssuePlugin,
    requestCertificateIssue,
    type CertificateIssueReceipt,
    type CertificateVoucher,
} from "@/lib/certificate-issue";

type DateRange = [Dayjs, Dayjs];
interface LoadedList { from: string; to: string; rows: CertificateVoucher[] }
interface PendingPreview { id: string; extensionId: string; voucher: CertificateVoucher }
type FinishedIssue = PendingPreview & { receipt: CertificateIssueReceipt };

export function ZhejiangCertificateIssue({ accountSetId, taxpayerNumber }: { accountSetId: string; taxpayerNumber: string }) {
    const { token } = useAuth();
    const { run: withStepUp } = useStepUp();
    const { message } = App.useApp();
    const [range, setRange] = useState<DateRange>(() => [dayjs().startOf("year"), dayjs().startOf("day")]);
    const [list, setList] = useState<LoadedList | null>(null);
    const [preview, setPreview] = useState<PendingPreview | null>(null);
    const [receipt, setReceipt] = useState<FinishedIssue | null>(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const operation = useRef(false);

    async function run(action: () => Promise<void>) {
        if (operation.current) return;
        operation.current = true;
        setBusy(true);
        setError(null);
        try {
            await action();
        } catch (cause) {
            setError(await apiErrorMessage(cause, "完税证明操作失败，请稍后重试。"));
        } finally {
            operation.current = false;
            setBusy(false);
        }
    }

    async function load() {
        setList(null);
        await authorizeBrowserTaxQuery(accountSetId, token);
        const extensionId = await certificateIssuePlugin();
        const from = range[0].format("YYYY-MM-DD");
        const to = range[1].format("YYYY-MM-DD");
        const response = await requestCertificateIssue(extensionId, { action: "list", taxpayerNumber, from, to });
        if (!Array.isArray(response.rows)) throw new Error("无法识别税局的可开具凭证明细。");
        setList({ from, to, rows: response.rows });
    }

    async function showPreview(voucher: CertificateVoucher) {
        if (!list) return;
        await authorizeBrowserTaxQuery(accountSetId, token);
        const extensionId = await certificateIssuePlugin();
        const result = await requestCertificateIssue(extensionId, {
            action: "preview", taxpayerNumber, from: list.from, to: list.to, voucher,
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
        setList(null);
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
            <Button type="link" disabled={busy} onClick={() => void run(() => showPreview(row))}>预览</Button>
        ) },
    ];

    return <Card>
        <div className="mb-4 flex flex-wrap items-center gap-3">
            <span>表格式 · 缴退款时间</span>
            <DatePicker.RangePicker
                allowClear={false}
                value={range}
                disabled={busy}
                onChange={(value) => {
                    if (value?.[0] && value[1]) {
                        setRange([value[0], value[1]]);
                        setList(null);
                    }
                }}
            />
            <Button type="primary" loading={busy} onClick={() => void run(load)}>查询可开具凭证</Button>
        </div>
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
            dataSource={list?.rows ?? []}
            rowKey={(row) => `${row.voucherNo}|${row.periodStart}|${row.periodEnd}|${row.paidOn}`}
            pagination={false}
            locale={{ emptyText: list ? "所选日期内暂无可开具凭证" : "请选择缴退款日期并查询" }}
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
                <p>请先核对 Chrome 中的税局 PDF 预览。确认后，插件将向浙江电子税务局提交开具。</p>
                <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2">
                    <dt>原凭证号</dt><dd>{preview.voucher.voucherNo}</dd>
                    <dt>税款所属期</dt><dd>{preview.voucher.periodStart} 至 {preview.voucher.periodEnd}</dd>
                    <dt>入（退）库日期</dt><dd>{preview.voucher.paidOn}</dd>
                    <dt>实缴（退）金额</dt><dd>{preview.voucher.amountText}</dd>
                </dl>
                {error && <Alert className="mt-4" type="error" showIcon title={error} />}
            </Modal>
        )}
    </Card>;
}
