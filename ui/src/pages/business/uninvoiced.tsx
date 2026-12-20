/**
 * 无票业务：不依赖发票也能入账。
 * 收入端——电商顾客不要票、跨境不对个人开票的未开票收入，按所属期归集，照常计提销项或按免征处理；
 * 成本费用端——取得的是境外形式发票、付汇水单等非扣税凭证，只作列支依据，不计进项税额。
 * 生成的凭证按「制单即入账」直接过账，因此会立即体现在账簿与利润表里。
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";

import {
    Btn,
    ComboBox,
    DateInput,
    Dialog,
    EmptyTip,
    HintBox,
    LinkAction,
    Page,
    RefreshIcon,
    Select,
    StateBar,
    Table,
    TextInput,
    Toast,
    ToolRow,
} from "./components/ui";
import type { Col, Row } from "./components/ui";
import { AttachmentDrawer } from "./components/AttachmentDrawer";
import {
    AccountsApi,
    UninvoicedApi,
    type AccountDto,
    type UninvoicedDocDto,
    type UninvoicedSummaryDto,
} from "@/apis-gen";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { usePermissions } from "@/accountSets/PermissionsContext";
import { apiConfig } from "@/lib/api-client";

/** 记账依据候选：收入端与成本费用端各自常见的外部依据。 */
const INCOME_EVIDENCES = ["平台结算账单", "收款截图", "发货清单", "自制结算单", "销售对账单"];
const EXPENSE_EVIDENCES = ["境外商业发票", "形式发票", "境外收据", "付汇水单", "海关完税凭证", "自制付款说明"];

/** 税务处理口径：收入端可计提销项或按免征，成本费用端只能作非扣税凭证列支。 */
const TREATMENTS_INCOME = [
    { value: "1", label: "计提销项税额" },
    { value: "2", label: "免征，不计提销项" },
];
const TREATMENTS_EXPENSE = [{ value: "3", label: "非扣税凭证，不得抵扣进项" }];

const money = (v?: number | null): string =>
    (v ?? 0).toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** apis-gen 运行时把日期解析成 Date，展示统一回到 yyyy-MM-dd（避免渲染出英文星期）。 */
const dayText = (v?: Date | string | null): string => (v ? new Date(v).toISOString().substring(0, 10) : "");

const periodText = (p?: number | null): string =>
    p ? `${Math.floor(p / 100)}-${String(p % 100).padStart(2, "0")}` : "";

/** 单个附件上限 20 MB，与后端 UninvoicedAttachmentService.MaxAttachmentBytes 一致。 */
const MAX_FILE_BYTES = 20 * 1024 * 1024;

/** 文件大小展示：按 MB / KB 保留一位小数。 */
const fmtSize = (bytes: number): string => {
    if (bytes >= 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
    if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${bytes} B`;
};

/** 编辑中的一张单据；明细行按字符串暂存，提交时再转数字。 */
type DraftLine = { name: string; amount: string; taxRate: string; taxAmount: string };

type Draft = {
    id?: string;
    direction: number;
    taxTreatment: number;
    bizDate: string;
    taxPeriod: string;
    counterparty: string;
    evidenceType: string;
    evidenceNo: string;
    bizType: string;
    remark: string;
    lines: DraftLine[];
};

const emptyDraft = (): Draft => ({
    direction: 1,
    taxTreatment: 1,
    bizDate: new Date().toISOString().substring(0, 10),
    taxPeriod: "",
    counterparty: "",
    evidenceType: INCOME_EVIDENCES[0],
    evidenceNo: "",
    bizType: "",
    remark: "",
    lines: [{ name: "", amount: "", taxRate: "0", taxAmount: "" }],
});

const draftOf = (doc: UninvoicedDocDto): Draft => ({
    id: doc.id,
    direction: doc.direction ?? 1,
    taxTreatment: doc.taxTreatment ?? 1,
    bizDate: dayText(doc.bizDate),
    taxPeriod: doc.taxPeriod ? String(doc.taxPeriod) : "",
    counterparty: doc.counterparty ?? "",
    evidenceType: doc.evidenceType ?? "",
    evidenceNo: doc.evidenceNo ?? "",
    bizType: doc.bizType ?? "",
    remark: doc.remark ?? "",
    lines: (doc.lines ?? []).map((l) => ({
        name: l.goodsName ?? "",
        amount: String(l.amount ?? ""),
        taxRate: String(l.taxRate ?? 0),
        taxAmount: String(l.taxAmount ?? 0),
    })),
});

/** 表单校验：返回错误文案，null 表示通过。 */
function validateDraft(draft: Draft): string | null {
    if (!draft.counterparty.trim()) return "请填写往来单位名称。";
    if (!draft.evidenceType.trim()) return "请填写记账依据。";
    if (!draft.bizDate) return "请选择业务发生日期。";
    if (draft.taxPeriod && !/^(\d{4})(0[1-9]|1[0-2])$/.test(draft.taxPeriod)) return "所属期应为 yyyyMM，例如 202601。";
    if (draft.lines.length === 0) return "至少要有一行明细。";
    for (const [i, line] of draft.lines.entries()) {
        if (!line.name.trim()) return `第 ${i + 1} 行名称不能为空。`;
        const amount = Number(line.amount);
        if (!Number.isFinite(amount) || amount <= 0) return `第 ${i + 1} 行金额必须大于零。`;
        const rate = Number(line.taxRate);
        if (!Number.isFinite(rate) || rate < 0 || rate > 100) return `第 ${i + 1} 行税率应在 0-100 之间。`;
        const tax = Number(line.taxAmount || 0);
        if (!Number.isFinite(tax) || tax < 0) return `第 ${i + 1} 行税额不能为负数。`;
        if (draft.taxTreatment !== 1 && tax !== 0) {
            return draft.direction === 1
                ? `第 ${i + 1} 行：按免征处理不计提销项，税额请留 0。`
                : `第 ${i + 1} 行：非扣税凭证不能抵扣进项，税额请留 0。`;
        }
    }
    return null;
}

export function UninvoicedDocs() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const { has } = usePermissions();
    const canEdit = has("uninvoiced.edit");
    const canDelete = has("uninvoiced.delete");

    const [tab, setTab] = useState(0);
    const [docs, setDocs] = useState<UninvoicedDocDto[]>([]);
    const [summary, setSummary] = useState<UninvoicedSummaryDto | null>(null);
    const [accounts, setAccounts] = useState<AccountDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);
    const [keyword, setKeyword] = useState("");
    const [draft, setDraft] = useState<Draft | null>(null);
    const [formError, setFormError] = useState<string | null>(null);
    const [saving, setSaving] = useState(false);
    const [bookingDoc, setBookingDoc] = useState<UninvoicedDocDto | null>(null);
    /** 点击「附件」打开附件抽屉的单据；为空表示抽屉关闭。 */
    const [attachmentDoc, setAttachmentDoc] = useState<UninvoicedDocDto | null>(null);
    const [booking, setBooking] = useState({ counter: "", subject: "", tax: "", date: "" });
    // 附件：保存单据拿到 id 后逐个上传（附件按单据归属）。新建/编辑时先本地暂存。
    const [files, setFiles] = useState<File[]>([]);
    const fileInputRef = useRef<HTMLInputElement>(null);

    const api = useMemo(() => new UninvoicedApi(apiConfig(token)), [token]);
    const direction = tab === 0 ? undefined : tab;

    const load = useCallback(async () => {
        if (!token || !accountSetId) return;
        setLoading(true);
        setError(null);
        try {
            const accountsApi = new AccountsApi(apiConfig(token));
            const [list, sum, leaf] = await Promise.all([
                api.accountsetsAccountSetIdUninvoicedGet({ accountSetId, direction }),
                api.accountsetsAccountSetIdUninvoicedSummaryGet({ accountSetId, direction }),
                accountsApi.accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true }),
            ]);
            setDocs(list);
            setSummary(sum);
            setAccounts(leaf.filter((a) => a.isEnabled));
        } catch (e) {
            setError(e instanceof Error ? e.message : "无票业务加载失败");
        } finally {
            setLoading(false);
        }
    }, [token, accountSetId, api, direction]);

    useEffect(() => {
        void load();
    }, [load]);

    const visible = useMemo(() => {
        const text = keyword.trim().toLowerCase();
        if (!text) return docs;
        return docs.filter((d) =>
            [d.counterparty, d.evidenceType, d.evidenceNo, d.bizType]
                .filter(Boolean)
                .some((v) => String(v).toLowerCase().includes(text)),
        );
    }, [docs, keyword]);

    const subjectOptions = useMemo(
        () => accounts.map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` })),
        [accounts],
    );

    const openCreate = () => {
        setFormError(null);
        setFiles([]);
        setDraft({ ...emptyDraft(), direction: tab === 2 ? 2 : 1, taxTreatment: tab === 2 ? 3 : 1 });
    };

    const openEdit = (doc: UninvoicedDocDto) => {
        setFormError(null);
        setFiles([]);
        setDraft(draftOf(doc));
    };

    const patchDraft = (patch: Partial<Draft>) => setDraft((d) => (d ? { ...d, ...patch } : d));

    const patchLine = (index: number, patch: Partial<DraftLine>) =>
        setDraft((d) => {
            if (!d) return d;
            const lines = d.lines.map((l, i) => (i === index ? { ...l, ...patch } : l));
            return { ...d, lines };
        });

    /** 收入端切到免征、或换到成本费用端时把税额清零，避免带着旧税额提交被后端拒。 */
    const switchKind = (direction: number, taxTreatment: number) =>
        setDraft((d) => {
            if (!d) return d;
            const ignoreTax = taxTreatment !== 1;
            return {
                ...d,
                direction,
                taxTreatment,
                evidenceType: ignoreTax && direction === 2 ? EXPENSE_EVIDENCES[0] : d.evidenceType,
                lines: d.lines.map((l) => (ignoreTax ? { ...l, taxAmount: "0" } : l)),
            };
        });

    // 选择附件：过滤超过 20MB 的文件，按文件名+大小去重后追加。
    const pickFiles = (picked: FileList | null) => {
        if (!picked || picked.length === 0) return;
        const incoming = Array.from(picked);
        const oversize = incoming.filter((f) => f.size > MAX_FILE_BYTES);
        if (oversize.length > 0) {
            setToast(`以下文件超过 20MB，已忽略：${oversize.map((f) => f.name).join("、")}`);
        }
        setFiles((prev) => {
            const next = [...prev];
            for (const f of incoming) {
                if (f.size > MAX_FILE_BYTES) continue;
                if (next.some((x) => x.name === f.name && x.size === f.size)) continue;
                next.push(f);
            }
            return next;
        });
    };
    const removeFile = (idx: number) => setFiles((prev) => prev.filter((_, i) => i !== idx));

    const submitDraft = async () => {
        if (!draft) return;
        const invalid = validateDraft(draft);
        if (invalid) {
            setFormError(invalid);
            return;
        }
        setSaving(true);
        setError(null);
        try {
            const request = {
                direction: draft.direction,
                taxTreatment: draft.taxTreatment,
                inputDate: new Date(draft.bizDate),
                bizDate: new Date(draft.bizDate),
                taxPeriod: draft.taxPeriod ? Number(draft.taxPeriod) : null,
                counterparty: draft.counterparty.trim(),
                evidenceType: draft.evidenceType.trim(),
                evidenceNo: draft.evidenceNo.trim() || null,
                bizType: draft.bizType.trim() || null,
                remark: draft.remark.trim() || null,
                lines: draft.lines.map((l) => ({
                    goodsName: l.name.trim(),
                    amount: Number(l.amount),
                    taxRate: Number(l.taxRate),
                    taxAmount: Number(l.taxAmount || 0),
                })),
            };
            const saved = draft.id
                ? await api.accountsetsAccountSetIdUninvoicedIdPut({ accountSetId, id: draft.id, saveUninvoicedDocRequest: request })
                : await api.accountsetsAccountSetIdUninvoicedPost({ accountSetId, saveUninvoicedDocRequest: request });
            const docId = saved?.id ?? draft.id;

            // 附件：单据保存拿到 id 后逐个上传（multipart，不设 Content-Type，交给浏览器带 boundary）。
            let uploaded = 0;
            let failed = 0;
            if (docId) {
                for (const f of files) {
                    try {
                        const form = new FormData();
                        form.append("file", f);
                        const up = await fetch(`/api/accountsets/${accountSetId}/uninvoiced/${docId}/attachments`, {
                            method: "POST",
                            headers: { Authorization: `Bearer ${token}` },
                            body: form,
                        });
                        if (up.ok) uploaded += 1;
                        else failed += 1;
                    } catch {
                        failed += 1;
                    }
                }
            }

            setDraft(null);
            setFiles([]);
            if (files.length === 0) {
                setToast(draft.id ? "单据已更新。" : "单据已录入，可继续生成凭证。");
            } else if (!docId) {
                setToast("单据已保存，但未取到单据标识，附件未能上传。");
            } else if (failed > 0) {
                setToast(`单据已保存，${uploaded} 个附件已上传，${failed} 个上传失败。`);
            } else {
                setToast(`单据已保存，${uploaded} 个附件已上传。`);
            }
            await load();
        } catch (e) {
            setFormError(e instanceof Error ? e.message : "保存失败");
        } finally {
            setSaving(false);
        }
    };

    const openBooking = (doc: UninvoicedDocDto) => {
        const income = (doc.direction ?? 1) === 1;
        setBooking({
            counter: pickAccount(income ? "1122" : "2202"),
            subject: pickAccount(income ? "5001" : "1405"),
            tax: income ? pickAccount("222100105") : "",
            date: dayText(doc.bizDate),
        });
        setBookingDoc(doc);
    };

    /** 按编码预选默认科目；账套里没有该编码时留空，由用户手选（与后端默认编码提示一致）。 */
    const pickAccount = (code: string) => accounts.find((a) => a.code === code)?.id ?? "";

    const submitBooking = async () => {
        if (!bookingDoc) return;
        if (!booking.counter || !booking.subject) {
            setError("请选择对方科目与本科目。");
            return;
        }
        setSaving(true);
        setError(null);
        try {
            const result = await api.accountsetsAccountSetIdUninvoicedIdVoucherPost({
                accountSetId,
                id: bookingDoc.id ?? "",
                generateUninvoicedVoucherRequest: {
                    counterAccountId: booking.counter || null,
                    subjectAccountId: booking.subject || null,
                    taxAccountId: booking.tax || null,
                    date: booking.date ? new Date(booking.date) : null,
                },
            });
            setBookingDoc(null);
            setToast(`已生成凭证 ${result.voucherNo}，并已入账。`);
            await load();
        } catch (e) {
            setError(e instanceof Error ? e.message : "生成凭证失败");
            setBookingDoc(null);
        } finally {
            setSaving(false);
        }
    };

    const removeDoc = async (doc: UninvoicedDocDto) => {
        setError(null);
        try {
            await api.accountsetsAccountSetIdUninvoicedIdDelete({ accountSetId, id: doc.id ?? "" });
            setToast("单据已删除；若已入账，关联凭证同时移入回收站。");
            await load();
        } catch (e) {
            setError(e instanceof Error ? e.message : "删除失败");
        }
    };

    const suspend = async (doc: UninvoicedDocDto, on: boolean) => {
        setError(null);
        try {
            await api.accountsetsAccountSetIdUninvoicedIdStatusPost({
                accountSetId,
                id: doc.id ?? "",
                changeUninvoicedStatusRequest: { status: on ? 3 : 1 },
            });
            await load();
        } catch (e) {
            setError(e instanceof Error ? e.message : "状态变更失败");
        }
    };

    const cols: Col[] = [
        { key: "bizDate", title: "业务日期", width: "110px", render: (r) => dayText((r as UninvoicedDocDto).bizDate) },
        { key: "taxPeriod", title: "所属期", width: "90px", render: (r) => periodText((r as UninvoicedDocDto).taxPeriod) },
        { key: "counterparty", title: "往来单位", width: "160px" },
        { key: "evidence", title: "记账依据", width: "180px", render: (r) => (r as UninvoicedDocDto).evidenceType },
        { key: "evidenceNo", title: "单据编号", width: "140px", render: (r) => (r as UninvoicedDocDto).evidenceNo ?? "-" },
        { key: "kind", title: "口径", width: "150px", render: (r) => (r as UninvoicedDocDto).taxTreatmentText },
        { key: "totalAmount", title: "金额", align: "right", width: "110px", neg: true, render: (r) => money((r as UninvoicedDocDto).totalAmount) },
        { key: "totalTax", title: "税额", align: "right", width: "100px", neg: true, render: (r) => money((r as UninvoicedDocDto).totalTax) },
        { key: "totalWithTax", title: "价税合计", align: "right", width: "120px", neg: true, render: (r) => money((r as UninvoicedDocDto).totalWithTax) },
        { key: "statusText", title: "状态", width: "90px" },
        { key: "voucherText", title: "关联凭证", width: "100px", render: (r) => (r as UninvoicedDocDto).voucherText ?? "-" },
        {
            key: "ops",
            title: "操作",
            width: canEdit || canDelete ? "340px" : "70px",
            render: (r) => {
                const doc = r as UninvoicedDocDto;
                const posted = doc.status === 2;
                return (
                    <div className="flex items-center gap-x-3">
                        {canEdit && !posted && <LinkAction onClick={() => openEdit(doc)}>编辑</LinkAction>}
                        {canDelete && <LinkAction onClick={() => void removeDoc(doc)}>删除</LinkAction>}
                        <LinkAction onClick={() => setAttachmentDoc(doc)} title="查看 / 管理附件">附件({doc.attachmentCount ?? 0})</LinkAction>
                        {canEdit && !posted && <LinkAction onClick={() => openBooking(doc)}>生成凭证</LinkAction>}
                        {canEdit && !posted && (
                            <LinkAction onClick={() => suspend(doc, doc.status !== 3)}>
                                {doc.status === 3 ? "恢复入账" : "暂不入账"}
                            </LinkAction>
                        )}
                        {posted && <span className="px-2 text-[12.5px] text-(--muted-foreground)">已入账</span>}
                    </div>
                );
            },
        },
    ];

    const rows: Row[] = visible.map((d) => ({ ...d }));

    return (
        <Page tabs={["全部", "无票收入", "成本费用"]} active={tab} onTabChange={setTab}>
            <ToolRow
                left={
                    <>
                        <span className="text-[13px] text-(--muted-foreground)">关键字：</span>
                        <TextInput value={keyword} onChange={setKeyword} placeholder="往来单位 / 依据 / 单据号" style={{ width: 220 }} />
                        <Btn variant="primary" onClick={() => void load()}>
                            查询
                        </Btn>
                    </>
                }
                right={
                    <>
                        {canEdit && <Btn variant="primary" onClick={openCreate}>新增单据</Btn>}
                        <RefreshIcon onClick={() => void load()} />
                    </>
                }
            />

            <StateBar loading={loading} error={error} />

            <HintBox className="mx-4 mb-3">
                收入端：已向顾客收款或取得收款权利但未开票的收入，按所属期归集，申报时填增值税申报表「未开具发票」栏；
                成本费用端：境外形式发票、付汇水单等非扣税凭证只作列支依据，不计进项税额。生成的凭证直接过账，立即进入账簿与报表。
            </HintBox>

            <div className="px-4 pb-2">
                <Table cols={cols} rows={rows} scrollY="52vh" empty={<EmptyTip text="暂无无票业务单据" />} />
            </div>

            {summary && (
                <div className="px-4 pb-4">
                    <div className="mb-2 text-[13px] text-(--muted-foreground)">
                        合计 {summary.count} 张：金额 {money(summary.totalAmount)}，税额 {money(summary.totalTax)}，价税合计 {money(summary.totalWithTax)}
                    </div>
                    <Table
                        cols={[
                            { key: "period", title: "所属期", width: "120px" },
                            { key: "income", title: "无票收入（价税合计）", align: "right" },
                            { key: "incomeTax", title: "其中销项税额", align: "right" },
                            { key: "expense", title: "成本费用（价税合计）", align: "right" },
                        ] as Col[]}
                        rows={(summary.periods ?? []).map((p) => ({
                            period: periodText(p.taxPeriod),
                            income: money(p.incomeWithTax),
                            incomeTax: money(p.incomeTax),
                            expense: money(p.expenseWithTax),
                        }))}
                        empty={<EmptyTip text="按所属期暂无归集数据" />}
                    />
                </div>
            )}

            {draft && (
                <Dialog title={draft.id ? "编辑无票业务单据" : "新增无票业务单据"} width={760} onClose={() => setDraft(null)}
                    footer={
                        <>
                            <Btn onClick={() => setDraft(null)}>取消</Btn>
                            <Btn variant="primary" disabled={saving} onClick={() => void submitDraft()}>
                                {saving ? "保存中…" : "保存"}
                            </Btn>
                        </>
                    }>
                    <div className="grid grid-cols-2 gap-3">
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            业务方向
                            <Select
                                value={String(draft.direction)}
                                onChange={(v) => switchKind(Number(v), Number(v) === 1 ? 1 : 3)}
                                options={[
                                    { value: "1", label: "无票收入" },
                                    { value: "2", label: "成本费用" },
                                ]}
                            />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            税务处理口径
                            <Select
                                value={String(draft.taxTreatment)}
                                onChange={(v) => switchKind(draft.direction, Number(v))}
                                options={draft.direction === 1 ? TREATMENTS_INCOME : TREATMENTS_EXPENSE}
                            />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            业务发生日期
                            <DateInput value={draft.bizDate} onChange={(v) => patchDraft({ bizDate: v })} />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            所属期（留空按业务日期）
                            <TextInput value={draft.taxPeriod} onChange={(v) => patchDraft({ taxPeriod: v })} placeholder="202601" maxLength={6} />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            往来单位
                            <TextInput value={draft.counterparty} onChange={(v) => patchDraft({ counterparty: v })} placeholder="顾客 / 供应商名称" />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            记账依据
                            <ComboBox
                                value={draft.evidenceType}
                                onChange={(v) => patchDraft({ evidenceType: v })}
                                options={(draft.direction === 1 ? INCOME_EVIDENCES : EXPENSE_EVIDENCES).map((t) => ({ value: t, label: t }))}
                            />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            单据编号
                            <TextInput value={draft.evidenceNo} onChange={(v) => patchDraft({ evidenceNo: v })} placeholder="形式发票 / 水单上的编号" />
                        </label>
                        <label className="flex flex-col gap-1 text-[12.5px]">
                            业务类型
                            <TextInput value={draft.bizType} onChange={(v) => patchDraft({ bizType: v })} placeholder="如 零售 / 国际运费" />
                        </label>
                    </div>

                    <div className="mt-4 mb-1 text-[13px] font-medium">明细行</div>
                    <Table
                        cols={[
                            {
                                key: "name",
                                title: "品名 / 费用项目",
                                render: (r, i) => (
                                    <TextInput value={(r as unknown as DraftLine & { __i: number }).name} onChange={(v) => patchLine(i, { name: v })} />
                                ),
                            },
                            {
                                key: "amount",
                                title: "金额",
                                width: "140px",
                                render: (r, i) => (
                                    <TextInput type="number" value={(r as unknown as DraftLine).amount} onChange={(v) => patchLine(i, { amount: v })} />
                                ),
                            },
                            {
                                key: "taxRate",
                                title: "税率 %",
                                width: "110px",
                                render: (r, i) => (
                                    <TextInput type="number" value={(r as unknown as DraftLine).taxRate} onChange={(v) => patchLine(i, { taxRate: v })} />
                                ),
                            },
                            {
                                key: "taxAmount",
                                title: "税额",
                                width: "130px",
                                render: (r, i) => (
                                    <TextInput
                                        type="number"
                                        disabled={draft.taxTreatment !== 1}
                                        value={(r as unknown as DraftLine).taxAmount}
                                        onChange={(v) => patchLine(i, { taxAmount: v })}
                                    />
                                ),
                            },
                            {
                                key: "del",
                                title: "",
                                width: "60px",
                                render: (_r, i) => (
                                    <LinkAction
                                        danger
                                        disabled={draft.lines.length <= 1}
                                        onClick={() => setDraft({ ...draft, lines: draft.lines.filter((_, idx) => idx !== i) })}
                                    >
                                        移除
                                    </LinkAction>
                                ),
                            },
                        ] as Col[]}
                        rows={draft.lines.map((l) => l as unknown as Row)}
                    />
                    <div className="mt-2">
                        <Btn onClick={() => setDraft({ ...draft, lines: [...draft.lines, { name: "", amount: "", taxRate: "0", taxAmount: "0" }] })}>
                            增加一行
                        </Btn>
                    </div>

                    {/* 附件 */}
                    <div className="mt-4">
                        <div className="mb-2 flex items-center gap-3">
                            <span className="text-[13px] font-medium">附件</span>
                            <Btn onClick={() => fileInputRef.current?.click()} disabled={saving}>
                                + 选择文件
                            </Btn>
                            <span className="text-[12.5px] text-(--muted-foreground)">记账依据影像（结算单 / 水单 / 账单等），单个不超过 20M，可多选；保存后随单据上传。</span>
                            <input
                                ref={fileInputRef}
                                type="file"
                                multiple
                                className="hidden"
                                onChange={(e) => {
                                    pickFiles(e.target.files);
                                    e.target.value = "";
                                }}
                            />
                        </div>
                        {files.length === 0 ? (
                            <HintBox>尚未选择附件。可上传境外形式发票、付汇水单、平台账单等单据影像，单个不超过 20M。</HintBox>
                        ) : (
                            <div className="flex flex-col gap-1 rounded-lg border border-(--border) px-3 py-2">
                                {files.map((f, i) => (
                                    <div key={`${f.name}-${i}`} className="flex items-center gap-2 text-[12.5px]">
                                        <span className="truncate text-(--foreground)">{f.name}</span>
                                        <span className="shrink-0 tabular-nums text-(--muted-foreground)">{fmtSize(f.size)}</span>
                                        <button
                                            type="button"
                                            className="ml-auto shrink-0 text-(--danger) hover:underline"
                                            onClick={() => removeFile(i)}
                                            disabled={saving}
                                        >
                                            移除
                                        </button>
                                    </div>
                                ))}
                            </div>
                        )}
                    </div>

                    {formError && <div className="mt-3 text-[12.5px] text-(--danger)">{formError}</div>}
                </Dialog>
            )}

            {bookingDoc && (
                <Dialog title="生成凭证" width={520} onClose={() => setBookingDoc(null)}
                    footer={
                        <>
                            <Btn onClick={() => setBookingDoc(null)}>取消</Btn>
                            <Btn variant="primary" disabled={saving} onClick={() => void submitBooking()}>
                                {saving ? "生成中…" : "生成并入账"}
                            </Btn>
                        </>
                    }>
                    <div className="flex flex-col gap-3 text-[12.5px]">
                        <HintBox>
                            {(bookingDoc.direction ?? 1) === 1
                                ? "收入端：借 对方科目（价税合计） / 贷 收入科目（金额）、贷 销项税额科目（税额）。"
                                : "成本费用端：借 科目（金额） / 贷 对方科目（价税合计），非扣税凭证不出税额行。"}
                        </HintBox>
                        <label className="flex flex-col gap-1">
                            对方科目
                            <Select value={booking.counter} onChange={(v) => setBooking({ ...booking, counter: v })} options={subjectOptions} placeholder="请选择" />
                        </label>
                        <label className="flex flex-col gap-1">
                            {(bookingDoc.direction ?? 1) === 1 ? "收入科目" : "成本费用科目"}
                            <Select value={booking.subject} onChange={(v) => setBooking({ ...booking, subject: v })} options={subjectOptions} placeholder="请选择" />
                        </label>
                        {(bookingDoc.taxTreatment ?? 1) === 1 && (
                            <label className="flex flex-col gap-1">
                                销项税额科目
                                <Select value={booking.tax} onChange={(v) => setBooking({ ...booking, tax: v })} options={subjectOptions} placeholder="请选择" />
                            </label>
                        )}
                        <label className="flex flex-col gap-1">
                            凭证日期
                            <DateInput value={booking.date} onChange={(v) => setBooking({ ...booking, date: v })} />
                        </label>
                        <div className="text-[12.5px] text-(--muted-foreground)">
                            金额 {money(bookingDoc.totalAmount)}，税额 {money(bookingDoc.totalTax)}，价税合计 {money(bookingDoc.totalWithTax)}
                        </div>
                    </div>
                </Dialog>
            )}

            {toast && <Toast text={toast} onClose={() => setToast(null)} />}

            <AttachmentDrawer
                open={!!attachmentDoc}
                baseUrl={attachmentDoc?.id ? `/api/accountsets/${accountSetId}/uninvoiced/${attachmentDoc.id}` : ""}
                title={`无票单据附件 · ${attachmentDoc?.counterparty || attachmentDoc?.evidenceNo || ""}`}
                token={token}
                onClose={() => setAttachmentDoc(null)}
                onChanged={() => void load()}
            />
        </Page>
    );
}
