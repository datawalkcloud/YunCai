/**
 * 发票录入增强表单（销项 / 进项共用）。覆盖「无票收入（未开具发票）」全页表单，
 * 分区：基本信息 / 业务类型 / 发票数据（多行明细，含税务归类）/ 附件占位。
 *
 * 说明：
 * - 走原生 fetch 提交，绕开尚未随新字段重新生成的 apis-gen 客户端（与补票冲销端点同策略）。
 * - 税务字段（征税项目 / 计税方法 / 印花税税目 / 子目）仅录入与存储，不改变既有税额 / 印花税口径。
 * - 无票种类：销项「未开具发票」/ 进项「未取得发票」，发票号码免填、后端生成占位号；
 *   进项无票税率锁 0（无扣税凭证不得抵扣进项）。
 */
import { useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";

import {
    Btn,
    CheckBox,
    DateInput,
    Dialog,
    HintBox,
    Select,
    TextInput,
    Toast,
} from "./components/ui";
import { apiErrorMessage } from "@/lib/api-client";
import type { InvoiceDto } from "@/apis-gen";

type Kind = "sales" | "purchase";

/**
 * 表单实际支持的票种（按方向）。
 * 录入表单对所有票种都是同一套字段，只有无票记录（未开具发票 / 未取得发票）有专门逻辑：
 * 免填票号、后端生成占位号、进项税率锁 0。因此菜单只列真正有区分意义的几类，
 * 机动车 / 二手车 / 通行费 / 客票等细分票种统一由「其他发票」兜底——它们走同一张表单，
 * 硬列出来只会让人误以为系统为每种票种做了专门字段。
 */
export const invoiceTypesFor = (kind: Kind): string[] => [
    "增值税专用发票",
    "增值税普通发票",
    "电子发票",
    kind === "sales" ? "未开具发票" : "未取得发票",
    "其他发票",
];

/** 明细行草稿：金额 / 税率按字符串暂存，提交时转数字并算税额。 */
type EntryLine = {
    goodsName: string;
    amount: string;
    taxRate: string;
    /** 已存票（含文件识别导入）的票面税额；金额或税率被改动前原样保留，禁止重算覆盖（设计 §5）。 */
    faceTax: string | null;
    taxItem: string;
    taxMethod: string; // "" / "0" 一般 / "1" 简易
    stampTaxItem: string;
    stampTaxSubitem: string;
};

type AssistOption = { value: string; label: string };

const VAT_ITEMS = ["货物", "劳务", "服务", "无形资产", "不动产"];
const TAX_METHODS: Array<AssistOption> = [
    { value: "0", label: "一般计税" },
    { value: "1", label: "简易计税" },
];

const emptyLine = (): EntryLine => ({
    goodsName: "",
    amount: "",
    taxRate: kind_defaultRate(),
    faceTax: null,
    taxItem: "",
    taxMethod: "",
    stampTaxItem: "",
    stampTaxSubitem: "",
});

function kind_defaultRate(): string {
    return "13";
}

const today = (): string => new Date().toISOString().substring(0, 10);

/** 单个附件上限 20 MB，与后端 InvoiceAttachmentService.MaxAttachmentBytes 一致。 */
const MAX_FILE_BYTES = 20 * 1024 * 1024;

/** 文件大小展示：按 MB / KB 保留一位小数。 */
const fmtSize = (bytes: number): string => {
    if (bytes >= 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
    if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${bytes} B`;
};

/** 取数：账套内某类辅助核算项（AssistType：项目 5 / 部门 4 / 职员 3）。 */
async function fetchAssistItems(token: string, accountSetId: string, type: number): Promise<AssistOption[]> {
    try {
        const res = await fetch(`/api/accountsets/${accountSetId}/assist-items?type=${type}`, {
            headers: { Authorization: `Bearer ${token}` },
        });
        if (!res.ok) return [];
        const items = (await res.json()) as Array<{ id?: string; name?: string; code?: string; isEnabled?: boolean }>;
        return items
            .filter((i) => i.id && i.isEnabled !== false)
            .map((i) => ({ value: i.id!, label: `${i.code ? i.code + " " : ""}${i.name ?? ""}` }));
    } catch {
        return [];
    }
}

/** 取数：账套内可命中当前发票方向的统一凭证模板（方向：0 不限 / 1 销项 / 2 进项）。 */
async function fetchTemplates(token: string, accountSetId: string, direction: number): Promise<AssistOption[]> {
    try {
        const res = await fetch(`/api/accountsets/${accountSetId}/vouchertemplates`, {
            headers: { Authorization: `Bearer ${token}` },
        });
        if (!res.ok) return [];
        const items = (await res.json()) as Array<{ id?: string; name?: string; direction?: number; isEnabled?: boolean }>;
        return items
            .filter((t) => t.id && t.isEnabled !== false && (t.direction === 0 || t.direction === direction))
            .map((t) => ({ value: t.id!, label: t.name ?? "" }));
    } catch {
        return [];
    }
}

export function InvoiceEntryDialog({
    kind,
    initialInvoiceType,
    editing,
    token,
    accountSetId,
    onClose,
    onSaved,
}: {
    kind: Kind;
    /** 从悬浮菜单选中的票种；快速新增时为空，按方向给默认值。 */
    initialInvoiceType?: string;
    /** 传入则为编辑既有发票（回填并走 PUT），为空则为新增。 */
    editing?: InvoiceDto | null;
    token: string;
    accountSetId: string;
    onClose: () => void;
    onSaved: () => void;
}) {
    const isSales = kind === "sales";
    const isEdit = !!editing?.id;
    // 完整票种清单与悬浮菜单同源；方向只决定无票记录用哪个名称，不裁掉其他票种。
    const typeOptions: string[] = invoiceTypesFor(kind);

    // 税率兼容后端小数（0.13）与百分数（13）两种口径，回填统一成百分数字符串。
    const rateToPercent = (v?: number | null): string => (v == null ? "" : String(v > 0 && v < 1 ? Math.round(v * 100) : v));
    const dayOnly = (v?: Date | string | null): string => (v ? new Date(v).toISOString().substring(0, 10) : "");

    const [invoiceType, setInvoiceType] = useState<string>(
        editing?.invoiceType || (initialInvoiceType && typeOptions.includes(initialInvoiceType) ? initialInvoiceType : "增值税专用发票"),
    );
    const [issueDate, setIssueDate] = useState(dayOnly(editing?.issueDate));
    const [issueDateRequired, setIssueDateRequired] = useState(false);
    const [inputDate, setInputDate] = useState(dayOnly(editing?.inputDate) || today());
    const [partnerName, setPartnerName] = useState(editing?.partnerName ?? "");
    const [partnerTaxNo, setPartnerTaxNo] = useState(editing?.partnerTaxNo ?? "");
    const [invoiceNo, setInvoiceNo] = useState(editing?.invoiceNo ?? "");
    const [projectId, setProjectId] = useState(editing?.projectId ?? "");
    const [departmentId, setDepartmentId] = useState(editing?.departmentId ?? "");
    const [employeeId, setEmployeeId] = useState(editing?.employeeId ?? "");
    const [voucherTemplateId, setVoucherTemplateId] = useState(editing?.voucherTemplateId ?? "");
    const [remark, setRemark] = useState(editing?.remark ?? "");
    const [lines, setLines] = useState<EntryLine[]>(
        editing?.lines && editing.lines.length > 0
            ? editing.lines.map((l) => ({
                  goodsName: l.goodsName ?? "",
                  amount: String(l.amount ?? ""),
                  taxRate: rateToPercent(l.taxRate),
                  faceTax: l.taxAmount == null ? null : String(l.taxAmount),
                  taxItem: l.taxItem ?? "",
                  taxMethod: l.taxMethod == null ? "" : String(l.taxMethod),
                  stampTaxItem: l.stampTaxItem ?? "",
                  stampTaxSubitem: l.stampTaxSubitem ?? "",
              }))
            : [emptyLine()],
    );
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<{ text: string; type: "success" | "error" | "warning" } | null>(null);

    // 进项「暂不入账」：仅进项显示；编辑回显原状态；已生成凭证时禁止切换（复选框禁用）。
    const [suspended, setSuspended] = useState(editing?.statusText === "暂不入账");
    const suspendLocked = isEdit && !!editing?.voucherId;

    const [projects, setProjects] = useState<AssistOption[]>([]);
    const [departments, setDepartments] = useState<AssistOption[]>([]);
    const [employees, setEmployees] = useState<AssistOption[]>([]);
    const [templates, setTemplates] = useState<AssistOption[]>([]);

    // 附件：新建时先本地暂存，发票保存拿到 id 后再逐个上传（附件按发票归属）。
    const [files, setFiles] = useState<File[]>([]);
    const fileInputRef = useRef<HTMLInputElement>(null);

    const isUninvoiced = (isSales && invoiceType === "未开具发票") || (!isSales && invoiceType === "未取得发票");
    const lockZeroTax = !isSales && isUninvoiced;

    useEffect(() => {
        void (async () => {
            const [p, d, e, t] = await Promise.all([
                fetchAssistItems(token, accountSetId, 5),
                fetchAssistItems(token, accountSetId, 4),
                fetchAssistItems(token, accountSetId, 3),
                fetchTemplates(token, accountSetId, isSales ? 1 : 2),
            ]);
            setProjects(p);
            setDepartments(d);
            setEmployees(e);
            setTemplates(t);
        })();
    }, [token, accountSetId, isSales]);

    // 进项无票：税率清零并锁定（不得抵扣进项），票面税额保护同时失效。
    useEffect(() => {
        if (lockZeroTax) {
            setLines((prev) => prev.map((l) => ({ ...l, taxRate: "0", faceTax: null })));
        }
    }, [lockZeroTax]);

    // 金额或税率变化即视为人工重录该行，票面税额保护失效、恢复「金额×税率」推算；只改其他字段不触发重算。
    const setLine = (idx: number, patch: Partial<EntryLine>) =>
        setLines((prev) =>
            prev.map((l, i) =>
                i === idx
                    ? { ...l, ...patch, ...("amount" in patch || "taxRate" in patch ? { faceTax: null } : null) }
                    : l,
            ),
        );
    const addLine = () => setLines((prev) => [...prev, emptyLine()]);
    const removeLine = (idx: number) => setLines((prev) => (prev.length <= 1 ? prev : prev.filter((_, i) => i !== idx)));

    // 选择附件：过滤超过 20MB 的文件，按文件名+大小去重后追加。
    const pickFiles = (picked: FileList | null) => {
        if (!picked || picked.length === 0) return;
        const incoming = Array.from(picked);
        const oversize = incoming.filter((f) => f.size > MAX_FILE_BYTES);
        if (oversize.length > 0) {
            setToast({ text: `以下文件超过 20MB，已忽略：${oversize.map((f) => f.name).join("、")}`, type: "warning" });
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

    // 有票面税额（编辑已存/导入票且未动金额、税率）时以票面值为准，避免重算覆盖导入结果。
    const lineTax = (l: EntryLine): number =>
        l.faceTax !== null && l.faceTax !== ""
            ? Number(l.faceTax) || 0
            : Math.round((Number(l.amount) || 0) * (Number(l.taxRate) || 0)) / 100;
    const totals = useMemo(() => {
        let amount = 0;
        let tax = 0;
        for (const l of lines) {
            amount += Number(l.amount) || 0;
            tax += lineTax(l);
        }
        return { amount, tax, withTax: amount + tax };
    }, [lines]);

    const save = async () => {
        if (busy) return;
        if (!issueDate) {
            setIssueDateRequired(true);
            return;
        }
        if (!partnerName.trim()) return setToast({ text: isSales ? "请填写客户名称" : "请填写供应商名称", type: "warning" });
        if (!isUninvoiced && !invoiceNo.trim()) return setToast({ text: "请填写发票号码", type: "warning" });
        const validLines = lines.filter((l) => l.goodsName.trim() && (Number(l.amount) || 0) !== 0);
        if (validLines.length === 0) return setToast({ text: "至少填写一行商品名称与金额", type: "warning" });

        setBusy(true);
        try {
            const body = {
                invoiceType,
                inputDate,
                issueDate,
                invoiceNo: isUninvoiced ? "" : invoiceNo.trim(),
                partnerName: partnerName.trim(),
                partnerTaxNo: partnerTaxNo.trim() || null,
                projectId: projectId || null,
                departmentId: departmentId || null,
                employeeId: employeeId || null,
                voucherTemplateId: voucherTemplateId || null,
                remark: remark.trim() || null,
                // 仅进项提交该字段；已生成凭证（禁用）时不覆盖后端原状态。
                suspended: isSales || suspendLocked ? null : suspended,
                lines: validLines.map((l) => ({
                    goodsName: l.goodsName.trim(),
                    amount: Number(l.amount) || 0,
                    taxRate: lockZeroTax ? 0 : Number(l.taxRate) || 0,
                    taxAmount: lockZeroTax ? 0 : lineTax(l),
                    taxItem: l.taxItem || null,
                    taxMethod: l.taxMethod === "" ? null : Number(l.taxMethod),
                    stampTaxItem: l.stampTaxItem.trim() || null,
                    stampTaxSubitem: l.stampTaxSubitem.trim() || null,
                })),
            };
            const res = await fetch(
                isEdit
                    ? `/api/accountsets/${accountSetId}/invoices/${editing!.id}`
                    : `/api/accountsets/${accountSetId}/invoices?direction=${isSales ? 1 : 2}`,
                {
                    method: isEdit ? "PUT" : "POST",
                    headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
                    body: JSON.stringify(body),
                },
            );
            if (!res.ok) {
                setToast({ text: await apiErrorMessage(await res.json().catch(() => null), isEdit ? "保存失败" : "登记失败"), type: "error" });
                return;
            }
            const saved = (await res.json().catch(() => null)) as { id?: string } | null;
            const invoiceId = saved?.id ?? editing?.id;

            // 附件：发票保存拿到 id 后逐个上传（multipart，不设 Content-Type，交给浏览器带 boundary）。
            let uploaded = 0;
            let failed = 0;
            if (invoiceId) {
                for (const f of files) {
                    try {
                        const form = new FormData();
                        form.append("file", f);
                        const up = await fetch(`/api/accountsets/${accountSetId}/invoices/${invoiceId}/attachments`, {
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

            const doneWord = isEdit ? "发票已更新" : "发票已登记";
            if (files.length === 0) {
                setToast({ text: doneWord, type: "success" });
            } else if (!invoiceId) {
                setToast({ text: `${doneWord}，但未取到发票标识，附件未能上传。`, type: "warning" });
            } else if (failed > 0) {
                setToast({ text: `${doneWord}，${uploaded} 个附件已上传，${failed} 个上传失败。`, type: "warning" });
            } else {
                setToast({ text: `${doneWord}，${uploaded} 个附件已上传。`, type: "success" });
            }
            onSaved();
            onClose();
        } catch (e) {
            setToast({ text: e instanceof Error ? e.message : isEdit ? "保存失败" : "登记失败", type: "error" });
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title={isEdit ? "编辑发票" : isSales ? "新增销项发票" : "新增进项发票"}
            width={920}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant="primary" disabled={busy} onClick={() => void save()}>
                        保存
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-4 px-1 text-[13px] text-(--foreground)">
                {/* 基本信息 */}
                <section>
                    <div className="mb-2 text-[14px] font-medium">基本信息</div>
                    <div className="grid grid-cols-2 gap-x-6 gap-y-2">
                        <Field label="开票日期" required>
                            <div className="min-w-0 flex-1">
                                <DateInput className="w-full" value={issueDate} onChange={setIssueDate} />
                                {issueDateRequired && !issueDate && (
                                    <div role="alert" className="mt-1 text-(--danger)">请选择开票日期</div>
                                )}
                            </div>
                        </Field>
                        <Field label="录入日期">
                            <DateInput className="w-full" value={inputDate} onChange={setInputDate} />
                        </Field>
                        <Field label={isSales ? "客户名称" : "供应商名称"} required>
                            <TextInput className="w-full" value={partnerName} onChange={setPartnerName} />
                        </Field>
                        <Field label="统一社会信用代码">
                            <TextInput className="w-full" value={partnerTaxNo} onChange={setPartnerTaxNo} maxLength={50} />
                        </Field>
                        <Field label="发票种类">
                            <Select className="w-full" value={invoiceType} onChange={setInvoiceType} options={typeOptions} />
                        </Field>
                        <Field label="发票号码">
                            <TextInput
                                className="w-full"
                                value={isUninvoiced ? "系统自动生成" : invoiceNo}
                                disabled={isUninvoiced}
                                placeholder={isUninvoiced ? "系统自动生成" : "请输入发票号码"}
                                onChange={setInvoiceNo}
                            />
                        </Field>
                        <Field label="项目">
                            <Select className="w-full" value={projectId} onChange={setProjectId} options={[{ value: "", label: "请选择" }, ...projects]} placeholder="请选择" />
                        </Field>
                        <Field label="部门">
                            <Select className="w-full" value={departmentId} onChange={setDepartmentId} options={[{ value: "", label: "请选择" }, ...departments]} placeholder="请选择" />
                        </Field>
                        <Field label="职员">
                            <Select className="w-full" value={employeeId} onChange={setEmployeeId} options={[{ value: "", label: "请选择" }, ...employees]} placeholder="请选择" />
                        </Field>
                        <Field label="备注">
                            <TextInput className="w-full" value={remark} onChange={setRemark} />
                        </Field>
                    </div>
                    {!isSales && (
                        <div className="mt-3 flex items-center gap-2">
                            <CheckBox
                                label="暂不入账"
                                checked={suspended}
                                onChange={suspendLocked ? undefined : setSuspended}
                            />
                            <span className="text-[12px] text-(--muted-foreground)">
                                {suspendLocked
                                    ? "该发票已生成凭证，不能切换入账状态。"
                                    : "勾选后此进项票不进入制证流程，可在「暂不入账发票」页签恢复。"}
                            </span>
                        </div>
                    )}
                </section>

                {/* 业务类型 */}
                <section>
                    <div className="mb-2 text-[14px] font-medium">业务类型</div>
                    <Field label="凭证模板">
                        <Select
                            className="w-[240px]"
                            value={voucherTemplateId}
                            onChange={setVoucherTemplateId}
                            options={[{ value: "", label: "自动（按系统默认科目）" }, ...templates]}
                        />
                    </Field>
                    {isUninvoiced && (
                        <div className="mt-2">
                            <HintBox>
                                {isSales
                                    ? "未开票收入：无需发票号码，保存后照常出现在销项列表，勾选即可生成「借 应收账款 / 贷 收入、贷 销项税额」凭证。"
                                    : "无票费用：无需发票号码；无扣税凭证不得抵扣进项，税率按 0，全额计入成本（借 费用 / 贷 应付账款）。"}
                            </HintBox>
                        </div>
                    )}
                </section>

                {/* 发票数据 */}
                <section>
                    <div className="mb-2 flex items-center gap-3">
                        <span className="text-[14px] font-medium">发票数据</span>
                        <Btn onClick={addLine}>+ 增加明细行</Btn>
                        <span className="ml-auto text-[12.5px] text-(--muted-foreground)">
                            金额合计 ¥{totals.amount.toFixed(2)}　税额 ¥{totals.tax.toFixed(2)}　价税合计 ¥{totals.withTax.toFixed(2)}
                        </span>
                    </div>
                    <div className="overflow-x-auto rounded-lg border border-(--border)">
                        <table className="w-full min-w-[840px] text-[12.5px]">
                            <thead>
                                <tr className="bg-(--table-zebra-bg) text-(--muted-foreground)">
                                    <th className="px-2 py-1.5 text-left">商品名称</th>
                                    <th className="px-2 py-1.5 text-right">金额</th>
                                    <th className="px-2 py-1.5 text-right">税率(%)</th>
                                    <th className="px-2 py-1.5 text-right">税额</th>
                                    <th className="px-2 py-1.5 text-left">征税项目</th>
                                    <th className="px-2 py-1.5 text-left">计税方法</th>
                                    <th className="px-2 py-1.5 text-left">印花税税目</th>
                                    <th className="px-2 py-1.5 text-left">印花税子目</th>
                                    <th className="px-2 py-1.5"></th>
                                </tr>
                            </thead>
                            <tbody>
                                {lines.map((l, i) => (
                                    <tr key={i} className="border-t border-(--border)">
                                        <td className="px-1 py-1"><TextInput className="w-[150px]" value={l.goodsName} onChange={(v) => setLine(i, { goodsName: v })} /></td>
                                        <td className="px-1 py-1"><TextInput className="w-[100px] text-right" type="number" value={l.amount} onChange={(v) => setLine(i, { amount: v })} /></td>
                                        <td className="px-1 py-1"><TextInput className="w-[70px] text-right" type="number" value={lockZeroTax ? "0" : l.taxRate} disabled={lockZeroTax} onChange={(v) => setLine(i, { taxRate: v })} /></td>
                                        <td className="px-2 py-1 text-right tabular-nums text-(--muted-foreground)">{lineTax(l).toFixed(2)}</td>
                                        <td className="px-1 py-1"><Select className="w-[100px]" value={l.taxItem} onChange={(v) => setLine(i, { taxItem: v })} options={[{ value: "", label: "—" }, ...VAT_ITEMS]} /></td>
                                        <td className="px-1 py-1"><Select className="w-[110px]" value={l.taxMethod} onChange={(v) => setLine(i, { taxMethod: v })} options={[{ value: "", label: "—" }, ...TAX_METHODS]} /></td>
                                        <td className="px-1 py-1"><TextInput className="w-[110px]" value={l.stampTaxItem} onChange={(v) => setLine(i, { stampTaxItem: v })} /></td>
                                        <td className="px-1 py-1"><TextInput className="w-[110px]" value={l.stampTaxSubitem} onChange={(v) => setLine(i, { stampTaxSubitem: v })} /></td>
                                        <td className="px-1 py-1 text-center">
                                            {lines.length > 1 && (
                                                <Btn onClick={() => removeLine(i)} title="删除该行">删除</Btn>
                                            )}
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                </section>

                {/* 附件 */}
                <section>
                    <div className="mb-2 flex items-center gap-3">
                        <span className="text-[14px] font-medium">附件</span>
                        <Btn onClick={() => fileInputRef.current?.click()} disabled={busy}>
                            + 选择文件
                        </Btn>
                        <span className="text-[12.5px] text-(--muted-foreground)">发票留存单据影像，单个不超过 20M，可多选；保存后随发票上传。</span>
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
                        <HintBox>尚未选择附件。支持发票影像、回单等单据，单个不超过 20M。</HintBox>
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
                                        disabled={busy}
                                    >
                                        移除
                                    </button>
                                </div>
                            ))}
                        </div>
                    )}
                </section>
            </div>

            {toast && <Toast text={toast.text} type={toast.type} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

function Field({ label, required, children }: { label: string; required?: boolean; children: ReactNode }) {
    return (
        <label className="flex items-center gap-3">
            <span className="w-[92px] shrink-0 text-right text-(--muted-foreground)">
                {required && <span className="text-(--danger)">* </span>}
                {label}：
            </span>
            <span className="flex-1">{children}</span>
        </label>
    );
}
