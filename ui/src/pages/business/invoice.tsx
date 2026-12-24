/**
 * 复刻区发票模块：
 * 销项发票、进项发票（期间可切换、批量认证已接后端单条认证端点、
 * 生成凭证已接后端单张 / 批量端点，科目可留空由后端按方向取默认）、
 * 费用单据（已接后端）、发票资金一览表（已接后端）、发票风险分析（建设中）。
 * 商品明细页签把发票列表接口返回的行明细直接摊平展示（真实数据）；
 * 暂不入账页签走发票列表接口 status=3（暂不入账），「入账」经状态变更端点恢复发票进入账流程。
 * 视觉遵循全站「云财蓝」设计语言：主色 #273cf3、直角卡片、白卡 + slate 灰阶文字。
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Alert, Button, DatePicker, Dropdown, Form, Input, Modal, InputNumber, Select as AntSelect, Table as AntTable } from "antd";
import dayjs from "dayjs";

import { HelpTip } from "@/components/page/help-tip";
import { PageHeader } from "@/components/page/page-header";
import { type PillTone, FORM_CONTROL_W, FORM_LABEL_W } from "@/components/page/styles";
import {
    Btn,
    ExportBtn,
    PrintBtn,
    CheckBox,
    Dialog,
    EmptyTip,
    FakeInput,
    FakeSelect,
    DateInput,
    HintBox,
    LinkAction,
    Page,
    Pager,
    PeriodStepper,
    RefreshIcon,
    Select,
    SubTabs,
    Table,
    TextInput,
    Toast,
    ToolRow,
    WipBtn,
    WipNotice,
    WipTag,
} from "./components/ui";
import type { Col, Row } from "./components/ui";
import { pickToStep } from "./components/usePeriodStepper";
import { StatusPill } from "@/components/page/status-pill";
import { VoucherDetailSheet } from "@/components/ledger/VoucherDetailSheet";
import { AttachmentDrawer } from "./components/AttachmentDrawer";
import { AccountsApi, ExpensesApi, InvoicesApi, type AccountDto, type ExpenseBillDto, type ExpenseImportResultDto, type InvoiceDto, type InvoiceFundOverviewRowDto, type InvoiceImportResult, type InvoiceSummaryDto } from "@/apis-gen";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { makePeriod, shiftPeriod, useDefaultAccountingPeriod, type AccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { printPdf } from "@/lib/print-pdf";
import { fmtAmount } from "@/lib/format";
import { InvoiceEntryDialog, invoiceTypesFor } from "./invoice-entry";
import { RecognitionModal } from "@/features/invoice-recognition/components/RecognitionModal";
import {
    generateInvoiceVouchers,
    previewVouchers,
    type InvoiceVoucherAccountOverride,
    type InvoiceVoucherPreviewDto,
    type InvoiceVoucherPreviewResultDto,
} from "@/api/invoice-templates";

/** 后端日期字段运行时是 Date，统一按 yyyy-MM-dd 展示。 */
const fmtDate = (v: Date | string | null | undefined): string => (v ? new Date(v).toISOString().substring(0, 10) : "");
/** 模板分录取值来源（1=流水金额 / 2=发票金额 / 3=税额 / 4=价税合计）。 */
const sourceLabel = (s: number): string =>
    s === 2 ? "发票金额" : s === 3 ? "税额" : s === 4 ? "价税合计" : s === 1 ? "流水金额" : "—";
/** 税款所属期 yyyyMM → yyyy-MM。 */
const fmtTaxPeriod = (p: number | null | undefined): string => (p ? `${String(p).slice(0, 4)}-${String(p).slice(4)}` : "");
/** 税率兼容小数（0.13）与百分数（13）两种口径。 */
const fmtRate = (v: number | null | undefined): string => (v == null ? "" : `${v > 0 && v < 1 ? Math.round(v * 100) : v}%`);

/** 发票数据 Hook（按方向 / 区间 / 入账状态取列表与合计）。 */
function useInvoiceData(direction: 1 | 2, startDate: string, endDate: string, status?: number) {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [invoices, setInvoices] = useState<InvoiceDto[]>([]);
    const [summary, setSummary] = useState<InvoiceSummaryDto | null>(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            setLoading(false);
            return;
        }
        setLoading(true);
        const api = new InvoicesApi(apiConfig(token));
        const range = { startDate: new Date(startDate), endDate: new Date(endDate) };
        try {
            setInvoices(await api.accountsetsAccountSetIdInvoicesGet({ accountSetId, direction, status, ...range }));
            setSummary(await api.accountsetsAccountSetIdInvoicesSummaryGet({ accountSetId, direction, status, ...range }));
            setError(null);
        } catch (err) {
            setError(await apiErrorMessage(err, "加载发票失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, direction, status, startDate, endDate]);

    useEffect(() => {
        void reload();
    }, [reload]);

    return { invoices, summary, loading, error, reload };
}

/** 发票资金一览表数据 Hook（含加载与错误状态）。 */
function useFundOverview(startDate: string, endDate: string) {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [rows, setRows] = useState<InvoiceFundOverviewRowDto[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const reload = useCallback(async () => {
        if (!accountSetId) {
            setLoading(false);
            return;
        }
        setLoading(true);
        try {
            setRows(await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesFundOverviewGet({
                accountSetId,
                startDate: new Date(startDate),
                endDate: new Date(endDate),
            }));
            setError(null);
        } catch (err) {
            setRows([]);
            setError(await apiErrorMessage(err, "加载发票资金一览表失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, startDate, endDate]);
    useEffect(() => {
        void reload();
    }, [reload]);
    return { rows, loading, error, reload };
}

/* ---------- 销项/进项发票列表 ---------- */

/** 补票冲销建议：一张真实发票可冲销的若干未开票收入（后端 offset-suggestions 契约）。 */
type UninvoicedMatch = { invoiceId: string; invoiceNo: string; totalWithTax: number; statusText: string };
type OffsetSuggestion = {
    realInvoiceId: string;
    realInvoiceNo: string;
    partnerName: string;
    issueDate: string;
    totalWithTax: number;
    candidates: UninvoicedMatch[];
};

/** 发票状态文案 → 状态胶囊色调（纯视觉口径：完成类绿、暂不入账类橙、其余蓝，空值灰）。 */
function invoiceStatusTone(text?: string | null): PillTone {
    if (!text) return "gray";
    if (text.includes("暂不")) return "amber";
    if (text.includes("补票")) return "gray";
    if (text.startsWith("已")) return "green";
    return "blue";
}

/** 发票列表页（销项/进项共用骨架；新增发票与进项批量认证已接后端）。 */
function InvoiceListPage({ kind }: { kind: "sales" | "purchase" }) {
    const [tab, setTab] = useState(0);
    const defaultPeriod = useDefaultAccountingPeriod();
    const [userPeriod, setUserPeriod] = useState<AccountingPeriod | null>(null);
    const period = userPeriod ?? defaultPeriod;
    const stepPeriod = (d: number) => setUserPeriod(shiftPeriod(period, d));
    const data = useInvoiceData(kind === "sales" ? 1 : 2, period.startDate, period.endDate);
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [busy, setBusy] = useState(false);
    const [addToast, setAddToast] = useState<string | null>(null);
    const [selected, setSelected] = useState<Set<string>>(new Set());
    const [showVoucher, setShowVoucher] = useState(false);
    /** 点击「关联凭证」下钻查看的凭证 id；为空表示抽屉关闭。 */
    const [detailVoucherId, setDetailVoucherId] = useState<string | null>(null);
    /** 点击「编辑」打开录入弹窗的发票；为空表示新增。 */
    const [editingInvoice, setEditingInvoice] = useState<InvoiceDto | null>(null);
    /** 点击「附件」打开附件抽屉的发票；为空表示抽屉关闭。 */
    const [attachmentInvoice, setAttachmentInvoice] = useState<InvoiceDto | null>(null);
    /** 智能生成凭证：加载 / 提交状态、预览结果、逐张改选与凭证字 / 日期。 */
    const [voucherLoading, setVoucherLoading] = useState(false);
    const [voucherSaving, setVoucherSaving] = useState(false);
    const [voucherError, setVoucherError] = useState<string | null>(null);
    const [voucherPreview, setVoucherPreview] = useState<InvoiceVoucherPreviewResultDto | null>(null);
    const [voucherOverrides, setVoucherOverrides] = useState<Record<string, { counter?: string; subject?: string; tax?: string }>>({});
    const [voucherUniform, setVoucherUniform] = useState({ counter: "", subject: "", tax: "" });
    const [voucherWord, setVoucherWord] = useState("记");
    const [voucherDate, setVoucherDate] = useState("");
    const voucherPreviewReq = useRef<AbortController | null>(null);
    const [showImport, setShowImport] = useState(false);
    const [showRecognition, setShowRecognition] = useState(false);
    const [importFile, setImportFile] = useState<File | null>(null);
    /** 显示所有信息：在标准列之外展开全部商品行与商品行数。 */
    const [showAll, setShowAll] = useState(false);
    const [importResult, setImportResult] = useState<InvoiceImportResult | null>(null);
    /** 增强录入弹窗（新组件）：分区表单，含辅助核算 / 模板 / 多行明细 / 税务字段。 */
    const [showEntry, setShowEntry] = useState(false);
    /** 悬浮菜单选中的票种；为空（如编辑场景）时由弹窗按方向给默认票种。 */
    const [entryInvoiceType, setEntryInvoiceType] = useState<string | undefined>(undefined);
    const openEntry = (invoiceType?: string) => {
        setEditingInvoice(null);
        setEntryInvoiceType(invoiceType);
        setShowEntry(true);
    };
    /** 编辑既有发票：回填录入弹窗并走 PUT。 */
    const openEdit = (inv: InvoiceDto) => {
        setEntryInvoiceType(undefined);
        setEditingInvoice(inv);
        setShowEntry(true);
    };
    /** 删除单张发票：走单条删除端点，已入账的由后端拒绝并回文案。 */
    const deleteInvoice = (inv: InvoiceDto) => {
        if (!token || !accountSetId || busy || !inv.id) {
            return;
        }
        if (!window.confirm(`确定删除发票「${inv.invoiceNo || inv.partnerName || ""}」？`)) {
            return;
        }
        setBusy(true);
        void (async () => {
            try {
                const res = await fetch(`/api/accountsets/${accountSetId}/invoices/${inv.id}`, {
                    method: "DELETE",
                    headers: { Authorization: `Bearer ${token}` },
                });
                if (!res.ok) {
                    setAddToast(await apiErrorMessage(await res.json().catch(() => null), "删除失败"));
                    return;
                }
                setAddToast("发票已删除");
                await data.reload();
            } catch (e) {
                setAddToast(await apiErrorMessage(e, "删除失败"));
            } finally {
                setBusy(false);
            }
        })();
    };
    /** 补票冲销：真实发票与未开票收入的匹配建议（仅销项）。 */
    const [offsetSuggestions, setOffsetSuggestions] = useState<OffsetSuggestion[]>([]);
    const [showOffset, setShowOffset] = useState(false);
    const [offsetBusy, setOffsetBusy] = useState(false);
    const importInputRef = useRef<HTMLInputElement>(null);

    const toggleSel = (id: string) =>
        setSelected((prev) => {
            const next = new Set(prev);
            if (next.has(id)) {
                next.delete(id);
            } else {
                next.add(id);
            }
            return next;
        });
    const allSelected = data.invoices.length > 0 && data.invoices.every((inv) => selected.has(inv.id ?? ""));
    const toggleAll = () =>
        setSelected(allSelected ? new Set() : new Set(data.invoices.map((inv) => inv.id ?? "")));

    /** 拉取补票冲销建议（仅销项）：真实发票与未开票收入按同客户+同属期+同金额配对。 */
    const loadOffsetSuggestions = useCallback(async () => {
        if (kind !== "sales" || !token || !accountSetId) {
            setOffsetSuggestions([]);
            return;
        }
        try {
            const res = await fetch(`/api/accountsets/${accountSetId}/invoices/offset-suggestions`, {
                headers: { Authorization: `Bearer ${token}` },
            });
            setOffsetSuggestions(res.ok ? ((await res.json()) as OffsetSuggestion[]) : []);
        } catch {
            // 建议非关键路径，失败静默，不打断列表。
        }
    }, [kind, token, accountSetId]);

    // 列表数据变化（首次加载 / 新增 / 取票 / 批量后 reload）时刷新冲销建议。
    useEffect(() => {
        void loadOffsetSuggestions();
    }, [loadOffsetSuggestions, data.invoices]);

    /** 执行补票冲销：把某张真实发票匹配到的未开票收入标记为已承接。 */
    const applyOffset = async (s: OffsetSuggestion) => {
        if (!token || !accountSetId || offsetBusy) {
            return;
        }
        setOffsetBusy(true);
        try {
            const res = await fetch(`/api/accountsets/${accountSetId}/invoices/offset`, {
                method: "POST",
                headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
                body: JSON.stringify({ realInvoiceId: s.realInvoiceId, uninvoicedIds: s.candidates.map((c) => c.invoiceId) }),
            });
            if (!res.ok) {
                setAddToast(await apiErrorMessage(await res.json().catch(() => null), "冲销失败"));
                return;
            }
            const r = (await res.json()) as { affected: number; skipped: number };
            setAddToast(
                `已冲销 ${r.affected ?? 0} 条未开票收入` +
                    (r.skipped ? `，跳过 ${r.skipped} 条（已结账期间无法反过账等）` : ""),
            );
            await data.reload();
        } catch (e) {
            setAddToast(e instanceof Error ? e.message : "冲销失败");
        } finally {
            setOffsetBusy(false);
        }
    };

    /** 二进制下载：后端返回 application/octet-stream 的 xlsx，用 blob + a[download] 落盘。 */
    const downloadBlob = async (url: string, fallbackName: string) => {
        const res = await fetch(url, { headers: { Authorization: `Bearer ${token}` } });
        if (!res.ok) {
            setAddToast(await apiErrorMessage(await res.json().catch(() => null), "下载失败，请重试。"));
            return;
        }
        const disposition = res.headers.get("Content-Disposition") ?? "";
        const star = /filename\*=UTF-8''([^;\n]+)/i.exec(disposition);
        const plain = /filename="?([^";\n]+)"?/i.exec(disposition);
        const name = star ? decodeURIComponent(star[1]) : plain?.[1] ?? fallbackName;
        const url2 = URL.createObjectURL(await res.blob());
        const anchor = document.createElement("a");
        anchor.href = url2;
        anchor.download = name;
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        URL.revokeObjectURL(url2);
    };

    /** 导出当前期间发票；文件名由后端按方向与期间生成。 */
    const exportInvoices = async () => {
        if (!token || !accountSetId) {
            return;
        }
        await downloadBlob(
            `/api/accountsets/${accountSetId}/invoices/export?direction=${kind === "sales" ? 1 : 2}` +
                `&startDate=${period.startDate}&endDate=${period.endDate}&period=${period.year}-${String(period.month).padStart(2, "0")}`,
            `${kind === "sales" ? "销项" : "进项"}发票.xlsx`,
        );
        setAddToast("导出已开始下载");
    };

    /** 打印当前期间发票：后端渲染 PDF 并在新窗口预览，版式（分组表头、页码、打印时间）全在后端。 */
    const printInvoices = async () => {
        if (!accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            await printPdf(
                `/api/accountsets/${accountSetId}/invoices/pdf?direction=${kind === "sales" ? 1 : 2}` +
                    `&startDate=${period.startDate}&endDate=${period.endDate}&period=${period.year}-${String(period.month).padStart(2, "0")}`,
                token,
            );
        } catch (e) {
            setAddToast(e instanceof Error ? e.message : "生成打印稿失败，请重试。");
        } finally {
            setBusy(false);
        }
    };

    /** 下载导入模板（与导出同列，仅含表头）。 */
    const downloadTemplate = async () => {
        if (!token || !accountSetId) {
            return;
        }
        await downloadBlob(
            `/api/accountsets/${accountSetId}/invoices/import-template?direction=${kind === "sales" ? 1 : 2}`,
            `${kind === "sales" ? "销项" : "进项"}发票导入模板.xlsx`,
        );
    };

    /** 导入发票：选中的 .xls/.xlsx 走批量导入端点，按发票号码聚合明细行。 */
    const submitImport = async () => {
        if (!token || !accountSetId || !importFile) {
            setAddToast("请选择要导入的 .xls/.xlsx 文件");
            return;
        }
        setBusy(true);
        try {
            const body = new FormData();
            body.append("file", importFile);
            const res = await fetch(
                `/api/accountsets/${accountSetId}/invoices/import?direction=${kind === "sales" ? 1 : 2}`,
                { method: "POST", headers: { Authorization: `Bearer ${token}` }, body },
            );
            if (!res.ok) {
                setAddToast(await apiErrorMessage(await res.json().catch(() => null), "导入失败"));
                return;
            }
            const result = (await res.json()) as InvoiceImportResult;
            setImportResult(result);
            setImportFile(null);
            setShowImport(false);
            // 导入的发票（或与库中重复的发票）开票日期取自文件/库，可能落在当前期间之外；
            // 列表按期间过滤，不切期间会出现「导入成功/已存在却看不到」。
            // 只要返回的日期范围与当前视图不重叠，就切到数据所在月份（新增与重复同规则）。
            const first = result.firstDate ? fmtDate(result.firstDate) : "";
            const last = result.lastDate ? fmtDate(result.lastDate) : "";
            const outside = !!last && !!first && (last < period.startDate || first > period.endDate);
            if (outside) {
                const [y, m] = last.split("-").map(Number);
                if (y && m) setUserPeriod(makePeriod(y, m));
            }
            await data.reload();
            const warn = result.warnings?.length ? `，${result.warnings[0]}` : "";
            setAddToast(`导入完成：成功 ${result.imported ?? 0} 张，跳过 ${result.skipped ?? 0} 行${warn}`);
        } finally {
            setBusy(false);
        }
    };

    /** 批量操作：删除 / 置暂不入账 / 恢复未入账，均作用于勾选行。 */
    const runBulk = async (action: "delete" | "suspend" | "pending") => {
        if (!token || !accountSetId || busy) {
            return;
        }
        if (selected.size === 0) {
            setAddToast("请先勾选要操作的发票");
            return;
        }
        const ids = [...selected];
        const label = action === "delete" ? "删除" : action === "suspend" ? "置为暂不入账" : "恢复正常入账";
        if (action === "delete" && !window.confirm(`确定删除已勾选的 ${ids.length} 张发票吗？`)) {
            return;
        }
        setBusy(true);
        const api = new InvoicesApi(apiConfig(token));
        try {
            const res = action === "delete"
                ? await api.accountsetsAccountSetIdInvoicesBulkDeletePost({ accountSetId, bulkInvoiceIdsRequest: { ids } })
                : await api.accountsetsAccountSetIdInvoicesBulkStatusPost({
                    accountSetId,
                    bulkInvoiceStatusRequest: { ids, status: action === "suspend" ? 3 : 1 },
                });
            setSelected(new Set());
            setAddToast(`已${label} ${res.affected ?? 0} 张${(res.skipped ?? 0) > 0 ? `，跳过 ${res.skipped} 张` : ""}`);
            await data.reload();
        } catch (e) {
            setAddToast(await apiErrorMessage(e, `${label}失败`));
        } finally {
            setBusy(false);
        }
    };

    /** 行内单张置为暂不入账：复用批量状态端点（ids 传单元素）。已生成凭证的由后端跳过。 */
    const suspendInvoice = async (inv: InvoiceDto) => {
        if (!token || !accountSetId || busy) {
            return;
        }
        const id = inv.id ?? "";
        setBusy(true);
        try {
            const res = await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesBulkStatusPost({
                accountSetId,
                bulkInvoiceStatusRequest: { ids: [id], status: 3 },
            });
            setSelected((prev) => {
                const next = new Set(prev);
                next.delete(id);
                return next;
            });
            setAddToast((res.affected ?? 0) > 0 ? "已置为暂不入账" : "该发票已生成凭证或状态不允许暂缓");
            await data.reload();
        } catch (e) {
            setAddToast(await apiErrorMessage(e, "置为暂不入账失败"));
        } finally {
            setBusy(false);
        }
    };

    /** 批量认证：走批量端点，销项发票由后端跳过而不是整批失败。 */
    const bulkAuthenticate = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        if (selected.size === 0) {
            setAddToast("请先勾选要认证的进项发票");
            return;
        }
        setBusy(true);
        try {
            const res = await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesBulkAuthenticatePost({
                accountSetId,
                bulkAuthenticateRequest: { ids: [...selected], authDate: new Date(period.endDate), taxPeriod: period.period },
            });
            setSelected(new Set());
            setAddToast(
                (res.skipped ?? 0) > 0
                    ? `已认证 ${res.affected ?? 0} 张，跳过 ${res.skipped} 张（仅进项发票可认证）`
                    : `已认证 ${res.affected ?? 0} 张发票`,
            );
            await data.reload();
        } catch (e) {
            setAddToast(await apiErrorMessage(e, "认证失败"));
        } finally {
            setBusy(false);
        }
    };

    /** 拉取智能预览（逐张科目建议 + 可选科目）；切换弹窗或重新匹配时中止旧请求。 */
    const loadVoucherPreview = async (ids: string[]) => {
        if (!token || !accountSetId) {
            return;
        }
        voucherPreviewReq.current?.abort();
        const controller = new AbortController();
        voucherPreviewReq.current = controller;
        setVoucherLoading(true);
        setVoucherError(null);
        setVoucherPreview(null);
        setVoucherOverrides({});
        setVoucherUniform({ counter: "", subject: "", tax: "" });
        try {
            const preview = await previewVouchers(accountSetId, ids, token, controller.signal);
            if (!controller.signal.aborted) {
                setVoucherPreview(preview);
            }
        } catch (e) {
            if (!controller.signal.aborted) {
                setVoucherError(await apiErrorMessage(e, "匹配科目失败，请重试。"));
            }
        } finally {
            if (!controller.signal.aborted) {
                setVoucherLoading(false);
            }
        }
    };

    /** 打开智能生成凭证弹窗：先剔除已入账 / 暂不入账，再按未入账发票试算科目。 */
    const openVoucherDialog = () => {
        if (!token || !accountSetId) {
            return;
        }
        if (selected.size === 0) {
            setAddToast("请先勾选要生成凭证的发票");
            return;
        }
        const picked = data.invoices.filter((inv) => selected.has(inv.id ?? ""));
        const eligible = picked.filter((inv) => inv.statusText === "未入账").map((inv) => inv.id ?? "");
        if (eligible.length === 0) {
            setAddToast("请勾选「未入账」的发票；已入账 / 暂不入账的发票无需重复生成凭证");
            return;
        }
        if (eligible.length < picked.length) {
            setAddToast(`已跳过 ${picked.length - eligible.length} 张已入账 / 暂不入账的发票`);
            setSelected(new Set(eligible));
        }
        setVoucherWord("记");
        setVoucherDate("");
        setShowVoucher(true);
        void loadVoucherPreview(eligible);
    };

    const closeVoucherDialog = () => {
        if (voucherSaving) {
            return;
        }
        voucherPreviewReq.current?.abort();
        setShowVoucher(false);
        setVoucherError(null);
    };

    const voucherRows = voucherPreview?.suggestions ?? [];
    const voucherAccounts = voucherPreview?.accounts ?? [];
    const voucherAccountOptions = voucherAccounts.map((a) => ({ value: a.id, label: `${a.code} ${a.name}` }));
    const rowAccountValue = (row: InvoiceVoucherPreviewDto, field: "counter" | "subject" | "tax"): string => {
        const override = voucherOverrides[row.invoiceId]?.[field];
        if (override) {
            return override;
        }
        return (field === "counter" ? row.counterAccountId : field === "subject" ? row.subjectAccountId : row.taxAccountId) ?? "";
    };
    /** 某行某档是否仍缺科目（有税额才要求税额科目；不可出票的行不参与校验）。 */
    const rowMissing = (row: InvoiceVoucherPreviewDto): string[] => {
        if (!row.eligible) {
            return [];
        }
        const missing: string[] = [];
        if (!rowAccountValue(row, "counter")) missing.push("对方科目");
        if (!rowAccountValue(row, "subject")) missing.push(kind === "sales" ? "收入科目" : "商品科目");
        if ((row.tax ?? 0) !== 0 && !rowAccountValue(row, "tax")) missing.push("税额科目");
        return missing;
    };
    const voucherUnresolved = voucherRows.filter((row) => rowMissing(row).length > 0);
    const voucherEligibleRows = voucherRows.filter((row) => row.eligible);

    const setRowAccount = (invoiceId: string, field: "counter" | "subject" | "tax", accountId?: string) => {
        setVoucherOverrides((prev) => ({
            ...prev,
            [invoiceId]: { ...(prev[invoiceId] ?? {}), [field]: accountId ?? "" },
        }));
    };

    /** 统一指定某档科目：把当前选中的科目一次写入全部可出票行的对应档位。 */
    const applyVoucherUniform = (field: "counter" | "subject" | "tax", accountId: string) => {
        setVoucherUniform((prev) => ({ ...prev, [field]: accountId }));
        if (!accountId) {
            return;
        }
        setVoucherOverrides((prev) => {
            const next = { ...prev };
            for (const row of voucherRows) {
                if (!row.eligible) {
                    continue;
                }
                next[row.invoiceId] = { ...(next[row.invoiceId] ?? {}), [field]: accountId };
            }
            return next;
        });
    };

    /**
     * 提交智能生成：把预览标识、凭证字 / 日期与逐张改选科目交给后端批量端点。
     * 后端重新试算并校验预览未过期，再逐张出票；单条失败不影响其余并回传失败原因。
     */
    const generateVouchers = async () => {
        if (!token || !accountSetId || voucherSaving || !voucherPreview?.token || voucherUnresolved.length > 0) {
            return;
        }
        const rows = voucherEligibleRows;
        if (rows.length === 0) {
            setVoucherError("没有可生成凭证的发票。");
            return;
        }
        const overrides: InvoiceVoucherAccountOverride[] = [];
        for (const row of rows) {
            const ov = voucherOverrides[row.invoiceId] ?? {};
            const taxAccountId = (row.tax ?? 0) !== 0 ? ov.tax || undefined : undefined;
            if (ov.counter || ov.subject || taxAccountId) {
                overrides.push({
                    invoiceId: row.invoiceId,
                    counterAccountId: ov.counter || undefined,
                    subjectAccountId: ov.subject || undefined,
                    taxAccountId,
                });
            }
        }
        setVoucherSaving(true);
        setVoucherError(null);
        try {
            const res = await generateInvoiceVouchers(
                accountSetId,
                {
                    ids: rows.map((row) => row.invoiceId),
                    previewToken: voucherPreview.token,
                    options: {
                        word: voucherWord.trim() || undefined,
                        date: voucherDate || undefined,
                    },
                    overrides,
                },
                token,
            );
            setShowVoucher(false);
            const labels = (res.vouchers ?? []).map((v) => v.voucherNo).filter(Boolean) as string[];
            const parts = [`已生成 ${res.created ?? 0} 张凭证`];
            if (labels.length > 0) {
                parts.push(`${labels.slice(0, 8).join("、")}${labels.length > 8 ? " 等" : ""}`);
            }
            if ((res.skipped ?? 0) > 0) {
                parts.push(`跳过 ${res.skipped} 张`);
            }
            const failures = res.failures ?? [];
            if (failures.length > 0) {
                const first = failures[0];
                parts.push(`失败 ${failures.length} 张：${first.invoiceNo ? `${first.invoiceNo} ` : ""}${first.reason ?? ""}`);
            }
            setAddToast(parts.join("，"));
            setSelected(new Set());
            await data.reload();
        } catch (e) {
            setVoucherError(await apiErrorMessage(e, "生成凭证失败，请重试。"));
        } finally {
            setVoucherSaving(false);
        }
    };

    /** 删除发票关联的凭证：凭证反过账后进回收站，发票恢复为「未入账」。 */
    const deleteVoucher = (inv: InvoiceDto) => {
        if (!token || !accountSetId || busy || !inv.id) {
            return;
        }
        Modal.confirm({
            title: "删除关联凭证",
            content: `将删除发票「${inv.invoiceNo || inv.partnerName || ""}」关联的凭证「${inv.voucherText ?? ""}」，凭证移入回收站，发票恢复为未入账。确定删除？`,
            okText: "删除",
            okButtonProps: { danger: true },
            cancelText: "取消",
            onOk: async () => {
                setBusy(true);
                try {
                    const res = await fetch(`/api/accountsets/${accountSetId}/invoices/${inv.id}/voucher`, {
                        method: "DELETE",
                        headers: { Authorization: `Bearer ${token}` },
                    });
                    if (!res.ok) {
                        setAddToast(await apiErrorMessage(await res.json().catch(() => null), "删除凭证失败"));
                        return;
                    }
                    setAddToast("已删除关联凭证，发票恢复为未入账");
                    await data.reload();
                } catch (e) {
                    setAddToast(await apiErrorMessage(e, "删除凭证失败"));
                } finally {
                    setBusy(false);
                }
            },
        });
    };

    /** 重新生成凭证：先删除原凭证（移入回收站），再按默认科目立即出票。 */
    const regenerateVoucher = (inv: InvoiceDto) => {
        if (!token || !accountSetId || busy || !inv.id) {
            return;
        }
        const invoiceId = inv.id;
        Modal.confirm({
            title: "重新生成凭证",
            content: `将删除发票「${inv.invoiceNo || inv.partnerName || ""}」当前的凭证「${inv.voucherText ?? ""}」并按默认科目重新生成一张。确定继续？`,
            okText: "重新生成",
            cancelText: "取消",
            onOk: async () => {
                setBusy(true);
                try {
                    const res = await fetch(`/api/accountsets/${accountSetId}/invoices/${invoiceId}/voucher`, {
                        method: "DELETE",
                        headers: { Authorization: `Bearer ${token}` },
                    });
                    if (!res.ok) {
                        setAddToast(await apiErrorMessage(await res.json().catch(() => null), "删除原凭证失败"));
                        return;
                    }
                    const created = await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesIdVoucherPost({
                        accountSetId,
                        id: invoiceId,
                        generateInvoiceVoucherRequest: {},
                    });
                    setAddToast(`已重新生成凭证 ${created.voucherNo ?? ""}`);
                    await data.reload();
                } catch (e) {
                    setAddToast(await apiErrorMessage(e, "重新生成凭证失败"));
                } finally {
                    setBusy(false);
                }
            },
        });
    };

    if (tab === 1) {
        return <InvoiceGoodsTable kind={kind} period={period} invoices={data.invoices} loading={data.loading} error={data.error} onTab={setTab} onStep={stepPeriod} onReload={() => void data.reload()} />;
    }
    if (tab === 2) {
        return <InvoicePendingTable period={period} onTab={setTab} onStep={stepPeriod} onRestored={() => void data.reload()} />;
    }
    const cols: Col[] = [
        { key: "ck", title: <CheckBox label="" checked={allSelected} onChange={toggleAll} />, width: "36px" },
        { key: "type", title: "发票种类", width: "100px" },
        { key: "inputDate", title: "录入日期", width: "100px" },
        { key: "issueDate", title: "开票日期", width: "100px" },
        { key: "no", title: "发票号码", width: "150px" },
        { key: "partner", title: kind === "sales" ? "客户名称" : "供应商名称", width: "180px" },
        ...(kind === "purchase"
            ? ([{ key: "authDate", title: "认证日期", width: "100px" }, { key: "period", title: "税款所属期", width: "100px" }] as Col[])
            : []),
        { key: "biz", title: "业务类型", width: "100px" },
        { key: "goods", title: "商品名称", width: "150px" },
        ...(showAll
            ? ([
                  { key: "allGoods", title: "商品明细（全部行）", width: "260px" },
                  { key: "lineCount", title: "商品行数", align: "right", width: "90px" },
                  { key: "taxItem", title: "征税项目", width: "90px" },
                  { key: "taxMethod", title: "计税方法", width: "90px" },
                  { key: "stampTax", title: "印花税税目/子目", width: "150px" },
              ] as Col[])
            : []),
        { key: "amount", title: "合计金额", align: "right", width: "110px" },
        { key: "rate", title: "税率", width: "70px" },
        { key: "tax", title: "合计税额", align: "right", width: "100px" },
        // 进项发票独有：有效抵扣税额（已认证发票按合计税额全额抵扣）
        ...(kind === "purchase" ? ([{ key: "deductible", title: "有效抵扣税额", align: "right", width: "120px" }] as Col[]) : []),
        { key: "total", title: "价税合计", align: "right", width: "110px" },
        { key: "voucher", title: "关联凭证", width: "110px" },
        { key: "source", title: "发票来源", width: "110px" },
        { key: "state", title: "状态", width: "90px" },
        { key: "status", title: "操作", fixed: "right", width: "170px" },
    ];
    const tabs = kind === "sales" ? ["销项发票", "商品明细"] : ["进项发票", "商品明细", "暂不入账发票"];
    return (
        <>
            <PageHeader tabs={<SubTabs tabs={tabs} active={tab} onChange={setTab} />} />
            <Page>
            <ToolRow
                left={
                    <PeriodStepper
                        text={`${period.year}年${period.month}月`}
                        onPrev={() => stepPeriod(-1)}
                        onNext={() => stepPeriod(1)}
                        value={period}
                        onPick={setUserPeriod}
                    />
                }
                right={
                    <>
                        <CheckBox label="显示所有信息" checked={showAll} onChange={setShowAll} />
                        {kind === "sales" && <WipBtn title="开具发票建设中，后端未提供端点">开具发票</WipBtn>}
                        <Dropdown
                            trigger={["hover", "click"]}
                            placement="bottomLeft"
                            menu={{
                                items: invoiceTypesFor(kind).map((type) => ({ key: type, label: type })),
                                onClick: ({ key }) => openEntry(key),
                            }}
                        >
                            <Btn variant="primary" dropdown>新增发票</Btn>
                        </Dropdown>
                        <ExportBtn disabled={busy} title="导出当前期间的发票为 .xlsx" onClick={() => void exportInvoices()}>导出</ExportBtn>
                        <Dropdown
                            trigger={["hover", "click"]}
                            placement="bottomLeft"
                            menu={{
                                items: [
                                    { key: "excel", label: "Excel 模板导入" },
                                    { key: "recognition", label: "发票文件识别导入" },
                                ],
                                onClick: ({ key }) => {
                                    if (key === "excel") setShowImport(true);
                                    if (key === "recognition") setShowRecognition(true);
                                },
                            }}
                        >
                            <Btn dropdown title="导入发票">导入</Btn>
                        </Dropdown>
                        <PrintBtn disabled={busy} onClick={() => void printInvoices()} title="打印当前期间的发票清单（后端生成 PDF）">打印列表</PrintBtn>
                        {kind === "purchase" && (
                            <Btn dropdown disabled={busy} title="对勾选的进项发票调用批量认证端点" onClick={() => void bulkAuthenticate()}>批量认证</Btn>
                        )}
                        <Dropdown
                            trigger={["click"]}
                            menu={{
                                items:
                                    kind === "purchase"
                                        ? [
                                              { key: "suspend", label: "批量置为暂不入账" },
                                              { key: "pending", label: "批量恢复正常入账" },
                                              { key: "delete", label: "批量删除" },
                                          ]
                                        : [{ key: "delete", label: "批量删除" }],
                                onClick: ({ key }) => void runBulk(key as "delete" | "suspend" | "pending"),
                            }}
                        >
                            <Btn dropdown disabled={busy} title="对勾选发票执行批量操作">批量操作</Btn>
                        </Dropdown>
                        <Btn dropdown disabled={busy} title="对勾选的未入账发票逐张生成凭证" onClick={() => openVoucherDialog()}>生成凭证</Btn>
                        <RefreshIcon onClick={() => void data.reload()} />
                    </>
                }
            />
            <div className="flex-1 px-4">
                {error2(data.error)}
                {data.loading && <div className="px-3 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                {data.invoices.length > 0 && (
                    <div className="mb-3 flex flex-wrap items-center gap-x-8 gap-y-2 rounded-lg bg-(--table-zebra-bg) px-4 py-2.5 text-[13px]">
                        <span className="text-(--muted-foreground)">
                            发票 <span className="ml-1 font-medium tabular-nums text-(--foreground)">{data.invoices.length}</span> 张
                        </span>
                        <span className="text-(--muted-foreground)">
                            金额合计 <span className="ml-1 font-medium tabular-nums text-(--foreground)">¥{fmtAmount(data.summary?.totalAmount, true)}</span>
                        </span>
                        <span className="text-(--muted-foreground)">
                            税额合计 <span className="ml-1 font-medium tabular-nums text-(--foreground)">¥{fmtAmount(data.summary?.totalTax, true)}</span>
                        </span>
                        <span className="text-(--muted-foreground)">
                            价税合计 <span className="ml-1 text-[14px] font-semibold tabular-nums text-(--foreground)">¥{fmtAmount(data.summary?.totalWithTax, true)}</span>
                        </span>
                        {selected.size > 0 && (
                            <span className="ml-auto text-[12.5px] text-(--brand)">已选 {selected.size} 张</span>
                        )}
                    </div>
                )}
                {kind === "sales" && offsetSuggestions.length > 0 && (
                    <div className="mb-3 flex flex-wrap items-center gap-3 rounded-lg border border-(--brand) bg-(--brand-soft) px-4 py-2.5 text-[13px]">
                        <span>
                            检测到 <b className="tabular-nums">{offsetSuggestions.length}</b> 张发票与未开票收入金额匹配，建议冲销以避免重复确认收入。
                        </span>
                        <Btn className="ml-auto" onClick={() => setShowOffset(true)}>查看并冲销</Btn>
                    </div>
                )}
                <Table
                    cols={cols}
                    rows={data.invoices.map(
                        (inv) =>
                            ({
                                ck: <CheckBox label="" checked={selected.has(inv.id ?? "")} onChange={() => toggleSel(inv.id ?? "")} />,
                                type: inv.invoiceType,
                                inputDate: fmtDate(inv.inputDate),
                                issueDate: fmtDate(inv.issueDate),
                                no: inv.invoiceNo,
                                partner: inv.partnerName,
                                authDate: fmtDate(inv.authDate),
                                period: fmtTaxPeriod(inv.taxPeriod),
                                biz: inv.bizType,
                                goods: inv.lines?.[0]?.goodsName ?? "",
                                allGoods: (inv.lines ?? []).map((l) => l.goodsName).filter(Boolean).join(" / "),
                                lineCount: String((inv.lines ?? []).length),
                                taxItem: (inv.lines?.[0] as { taxItem?: string } | undefined)?.taxItem ?? "",
                                taxMethod: (() => {
                                    const m = (inv.lines?.[0] as { taxMethod?: number } | undefined)?.taxMethod;
                                    return m === 1 ? "简易计税" : m === 0 ? "一般计税" : "";
                                })(),
                                stampTax: (() => {
                                    const l = inv.lines?.[0] as { stampTaxItem?: string; stampTaxSubitem?: string } | undefined;
                                    return [l?.stampTaxItem, l?.stampTaxSubitem].filter(Boolean).join(" / ");
                                })(),
                                amount: fmtAmount(inv.totalAmount),
                                rate: fmtRate(inv.lines?.[0]?.taxRate),
                                tax: fmtAmount(inv.totalTax),
                                // 已认证进项按合计税额全额抵扣；未认证/销项不显示
                                deductible:
                                    kind === "purchase" && inv.statusText === "已认证"
                                        ? fmtAmount(inv.totalTax, true)
                                        : "",
                                total: fmtAmount(inv.totalWithTax),
                                voucher:
                                    inv.voucherId ? (
                                        <LinkAction onClick={() => setDetailVoucherId(inv.voucherId ?? null)} title="点击查看凭证详情">
                                            {inv.voucherText}
                                        </LinkAction>
                                    ) : (
                                        inv.voucherText
                                    ),
                                source: inv.source,
                                state: <StatusPill tone={invoiceStatusTone(inv.statusText)}>{inv.statusText}</StatusPill>,
                                status: (
                                    <div className="flex flex-col items-start gap-0.5">
                                        <div className="flex items-center gap-x-3">
                                            <LinkAction onClick={() => openEdit(inv)} title="编辑发票">编辑</LinkAction>
                                            <LinkAction onClick={() => deleteInvoice(inv)} title="删除发票">删除</LinkAction>
                                            <LinkAction onClick={() => setAttachmentInvoice(inv)} title="查看 / 管理附件">附件({inv.attachmentCount ?? 0})</LinkAction>
                                            {kind === "purchase" && !inv.voucherId && (
                                                <LinkAction onClick={() => void suspendInvoice(inv)} title="置为暂不入账">暂不入账</LinkAction>
                                            )}
                                        </div>
                                        {inv.voucherId && (
                                            <div className="flex gap-1.5">
                                                <LinkAction onClick={() => regenerateVoucher(inv)}>重新生成</LinkAction>
                                                <LinkAction onClick={() => deleteVoucher(inv)}>删除凭证</LinkAction>
                                            </div>
                                        )}
                                    </div>
                                ),
                                __style: selected.has(inv.id ?? "") ? { background: "var(--brand-soft)" } : undefined,
                            }) as Row,
                    )}
                    empty={data.invoices.length === 0 && !data.loading ? <EmptyTip /> : undefined}
                />
            </div>
            {/* 真实数据不足一页时隐藏分页控件，不显示假页码 */}
            <Pager total={data.invoices.length} />
            {/* 补票冲销弹窗 */}
            {showOffset && (
                <Dialog
                    title="补票冲销"
                    width={640}
                    onClose={() => setShowOffset(false)}
                    footer={
                        <div className="flex justify-end">
                            <Btn onClick={() => setShowOffset(false)}>关闭</Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                        <HintBox>
                            把「未开具发票」的未开票收入标记为已被这张真实发票承接：标记后该未开票收入不再单独生成凭证；若它已出过凭证，会自动反过账回收，改由真实发票确认收入，避免重复计收入。
                        </HintBox>
                        {offsetSuggestions.length === 0 && <EmptyTip text="暂无可冲销的匹配项" />}
                        {offsetSuggestions.map((s) => (
                            <div key={s.realInvoiceId} className="rounded-lg border border-(--border) p-3">
                                <div className="mb-1 font-medium">
                                    {s.realInvoiceNo} · {s.partnerName} · ¥{fmtAmount(s.totalWithTax, true)}
                                </div>
                                <div className="mb-2 text-[12px] text-(--muted-foreground)">
                                    匹配未开票收入：
                                    {s.candidates.map((c) => `${c.invoiceNo}（${c.statusText}）`).join("、")}
                                </div>
                                <Btn variant="primary" disabled={offsetBusy} onClick={() => void applyOffset(s)}>
                                    冲销这 {s.candidates.length} 条
                                </Btn>
                            </div>
                        ))}
                    </div>
                </Dialog>
            )}
            {/* 导入发票弹窗 */}
            <RecognitionModal
                open={showRecognition}
                onClose={() => setShowRecognition(false)}
                accountSetId={accountSetId ?? ""}
                direction={kind === "sales" ? 1 : 2}
                onImported={() => void data.reload()}
            />
            {showImport && (
                <Dialog
                    title={kind === "sales" ? "导入销项发票" : "导入进项发票"}
                    onClose={() => setShowImport(false)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" onClick={() => void submitImport()}>
                                导入
                            </Btn>
                            <Btn onClick={() => setShowImport(false)}>取消</Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                        <HintBox>
                            支持 .xlsx 与本系统/税局导出的 .xls（同一发票号码的多行商品会合并为一张发票的多条明细；「合计」行自动忽略）。已存在的发票号会被跳过。
                        </HintBox>
                        <div className="flex items-center gap-3">
                            <span className={`${FORM_LABEL_W} text-right`}>选择文件：</span>
                            <input
                                ref={importInputRef}
                                type="file"
                                accept=".xls,.xlsx"
                                className="hidden"
                                onChange={(e) => setImportFile(e.target.files?.[0] ?? null)}
                            />
                            <Btn onClick={() => importInputRef.current?.click()}>选择文件</Btn>
                            <span className="text-[12px] text-(--muted-foreground)">{importFile ? importFile.name : "未选择文件"}</span>
                        </div>
                        <div className="flex items-center gap-3">
                            <span className={`${FORM_LABEL_W} text-right`} />
                            <LinkAction onClick={() => void downloadTemplate()}>下载导入模板</LinkAction>
                        </div>
                    </div>
                </Dialog>
            )}
            {/* 关联凭证下钻：整张凭证抽屉，账页同款组件 */}
            <VoucherDetailSheet
                accountSetId={accountSetId}
                token={token}
                voucherId={detailVoucherId}
                onOpenChange={(open) => !open && setDetailVoucherId(null)}
            />
            <AttachmentDrawer
                open={!!attachmentInvoice}
                baseUrl={attachmentInvoice?.id ? `/api/accountsets/${accountSetId}/invoices/${attachmentInvoice.id}` : ""}
                title={`发票附件 · ${attachmentInvoice?.invoiceNo || attachmentInvoice?.partnerName || ""}`}
                token={token}
                onClose={() => setAttachmentInvoice(null)}
                onChanged={() => void data.reload()}
            />
            {/* 智能生成凭证：逐张发票确认科目（参考日记账智能出票的预览 + 改选模式） */}
            {showVoucher && (
                <Dialog
                    title="智能生成凭证"
                    width={1120}
                    onClose={closeVoucherDialog}
                    footer={
                        <div className="flex items-center justify-between gap-3">
                            <span className="text-[12px] text-(--muted-foreground)">
                                凭证日期留空时取各发票开票日期；确认后逐张生成已过账凭证并回写「已入账」。
                            </span>
                            <div className="flex gap-3">
                                <Btn onClick={closeVoucherDialog} disabled={voucherSaving}>取消</Btn>
                                <Btn
                                    variant="primary"
                                    onClick={() => void generateVouchers()}
                                    disabled={voucherLoading || voucherSaving || !voucherPreview?.token || voucherEligibleRows.length === 0 || voucherUnresolved.length > 0}
                                >
                                    {voucherSaving ? "生成中…" : `确认生成${voucherEligibleRows.length > 0 ? `（${voucherEligibleRows.length} 张）` : ""}`}
                                </Btn>
                            </div>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                        <HintBox>
                            已勾选 {selected.size} 张未入账发票。系统按凭证模板与科目角色逐张匹配三档科目；可直接修改任意一行，或先统一指定某一档科目再单独调整。
                        </HintBox>
                        <div className="flex flex-wrap items-end gap-x-4 gap-y-2">
                            <label className="flex items-center gap-2">
                                <span className="text-[12.5px] text-(--muted-foreground)">凭证字：</span>
                                <TextInput className={FORM_CONTROL_W} value={voucherWord} onChange={setVoucherWord} disabled={voucherSaving} />
                            </label>
                            <label className="flex items-center gap-2">
                                <span className="text-[12.5px] text-(--muted-foreground)">凭证日期：</span>
                                <DateInput className={FORM_CONTROL_W} value={voucherDate} onChange={setVoucherDate} disabled={voucherSaving} />
                            </label>
                            <div className="ml-auto flex flex-wrap items-center gap-2">
                                <AntSelect
                                    className="w-[190px]"
                                    placeholder="统一指定对方科目"
                                    allowClear
                                    showSearch={{ optionFilterProp: "label" }}
                                    value={voucherUniform.counter || undefined}
                                    options={voucherAccountOptions}
                                    disabled={voucherLoading || voucherSaving || voucherAccounts.length === 0}
                                    onChange={(v) => applyVoucherUniform("counter", v ?? "")}
                                />
                                <AntSelect
                                    className="w-[190px]"
                                    placeholder={kind === "sales" ? "统一指定收入科目" : "统一指定商品科目"}
                                    allowClear
                                    showSearch={{ optionFilterProp: "label" }}
                                    value={voucherUniform.subject || undefined}
                                    options={voucherAccountOptions}
                                    disabled={voucherLoading || voucherSaving || voucherAccounts.length === 0}
                                    onChange={(v) => applyVoucherUniform("subject", v ?? "")}
                                />
                                <AntSelect
                                    className="w-[190px]"
                                    placeholder="统一指定税额科目"
                                    allowClear
                                    showSearch={{ optionFilterProp: "label" }}
                                    value={voucherUniform.tax || undefined}
                                    options={voucherAccountOptions}
                                    disabled={voucherLoading || voucherSaving || voucherAccounts.length === 0}
                                    onChange={(v) => applyVoucherUniform("tax", v ?? "")}
                                />
                                <Btn
                                    size="small"
                                    disabled={voucherLoading || voucherSaving || selected.size === 0}
                                    onClick={() => void loadVoucherPreview([...selected])}
                                >
                                    重新匹配
                                </Btn>
                            </div>
                        </div>
                        {voucherError && <Alert type="error" showIcon title={voucherError} />}
                        {!voucherLoading && voucherUnresolved.length > 0 && (
                            <Alert
                                type="warning"
                                showIcon
                                title={`还有 ${voucherUnresolved.length} 张发票缺少科目，请补齐后再生成。`}
                            />
                        )}
                        <AntTable<InvoiceVoucherPreviewDto>
                            rowKey={(row) => row.invoiceId}
                            dataSource={voucherRows}
                            loading={voucherLoading}
                            pagination={voucherRows.length > 10 ? { pageSize: 10, showSizeChanger: false } : false}
                            size="small"
                            scroll={{ x: 1040, y: 360 }}
                            locale={{ emptyText: voucherLoading ? "正在匹配科目…" : "暂无可生成凭证的发票" }}
                            columns={[
                                {
                                    title: "发票",
                                    width: 170,
                                    render: (_, row) => (
                                        <div className="flex flex-col">
                                            <span className="font-medium">{row.invoiceNo || "—"}</span>
                                            <span className="text-[12px] text-(--muted-foreground)">{row.partnerName}</span>
                                        </div>
                                    ),
                                },
                                {
                                    title: "开票日期",
                                    width: 100,
                                    render: (_, row) => fmtDate(row.issueDate),
                                },
                                {
                                    title: "价税合计",
                                    width: 110,
                                    align: "right",
                                    render: (_, row) => (
                                        <div className="flex flex-col items-end">
                                            <span className="tabular-nums">{fmtAmount(row.totalWithTax)}</span>
                                            <span className="text-[12px] text-(--muted-foreground)">税额 {fmtAmount(row.tax)}</span>
                                        </div>
                                    ),
                                },
                                {
                                    title: "对方科目",
                                    width: 220,
                                    render: (_, row) => (
                                        <AntSelect<string>
                                            className="w-full"
                                            placeholder="选择科目"
                                            showSearch={{ optionFilterProp: "label" }}
                                            disabled={!row.eligible || voucherSaving}
                                            status={row.eligible && !rowAccountValue(row, "counter") ? "error" : undefined}
                                            value={rowAccountValue(row, "counter") || undefined}
                                            options={voucherAccounts.some((a) => a.id === row.counterAccountId)
                                                ? voucherAccountOptions
                                                : row.counterAccountId
                                                    ? [{ value: row.counterAccountId, label: row.counterAccountText ?? row.counterAccountId }, ...voucherAccountOptions]
                                                    : voucherAccountOptions}
                                            onChange={(v) => setRowAccount(row.invoiceId, "counter", v)}
                                        />
                                    ),
                                },
                                {
                                    title: kind === "sales" ? "收入科目" : "商品科目",
                                    width: 220,
                                    render: (_, row) => (
                                        <AntSelect<string>
                                            className="w-full"
                                            placeholder="选择科目"
                                            showSearch={{ optionFilterProp: "label" }}
                                            disabled={!row.eligible || voucherSaving}
                                            status={row.eligible && !rowAccountValue(row, "subject") ? "error" : undefined}
                                            value={rowAccountValue(row, "subject") || undefined}
                                            options={voucherAccounts.some((a) => a.id === row.subjectAccountId)
                                                ? voucherAccountOptions
                                                : row.subjectAccountId
                                                    ? [{ value: row.subjectAccountId, label: row.subjectAccountText ?? row.subjectAccountId }, ...voucherAccountOptions]
                                                    : voucherAccountOptions}
                                            onChange={(v) => setRowAccount(row.invoiceId, "subject", v)}
                                        />
                                    ),
                                },
                                {
                                    title: "税额科目",
                                    width: 210,
                                    render: (_, row) => {
                                        if ((row.tax ?? 0) === 0) {
                                            return <span className="text-[12px] text-(--muted-foreground)">无税额行</span>;
                                        }
                                        return (
                                            <AntSelect<string>
                                                className="w-full"
                                                placeholder="选择科目"
                                                showSearch={{ optionFilterProp: "label" }}
                                                disabled={!row.eligible || voucherSaving}
                                                status={row.eligible && !rowAccountValue(row, "tax") ? "error" : undefined}
                                                value={rowAccountValue(row, "tax") || undefined}
                                                options={voucherAccounts.some((a) => a.id === row.taxAccountId)
                                                    ? voucherAccountOptions
                                                    : row.taxAccountId
                                                        ? [{ value: row.taxAccountId, label: row.taxAccountText ?? row.taxAccountId }, ...voucherAccountOptions]
                                                        : voucherAccountOptions}
                                                onChange={(v) => setRowAccount(row.invoiceId, "tax", v)}
                                            />
                                        );
                                    },
                                },
                                {
                                    title: "匹配说明",
                                    width: 200,
                                    render: (_, row) => {
                                        if (!row.eligible) {
                                            return <span className="text-[12px] text-(--tone-amber)">{row.ineligibleReason ?? "不可生成凭证"}</span>;
                                        }
                                        const missing = rowMissing(row);
                                        if (missing.length > 0) {
                                            return <span className="text-[12px] text-(--tone-red)">请选择{missing.join("、")}</span>;
                                        }
                                        return <span className="text-[12px] text-(--muted-foreground)">{row.reason}</span>;
                                    },
                                },
                            ]}
                            expandable={{
                                // 命中模板且真正摊出多行分录时才可展开，让用户核对实际入账的每一行（所见即所记）。
                                rowExpandable: (row) => (row.entries?.length ?? 0) >= 2,
                                expandedRowRender: (row) => (
                                    <div className="flex flex-col gap-1 py-1">
                                        <span className="text-[12px] text-(--muted-foreground)">
                                            模板「{row.templateName ?? "—"}」实际生成的完整分录（{row.entries?.length ?? 0} 行）：
                                        </span>
                                        <table className="w-full text-[12px]">
                                            <thead>
                                                <tr className="text-(--muted-foreground)">
                                                    <th className="py-1 text-left font-normal">摘要</th>
                                                    <th className="py-1 text-left font-normal">科目</th>
                                                    <th className="py-1 text-left font-normal">方向</th>
                                                    <th className="py-1 text-right font-normal">金额</th>
                                                    <th className="py-1 text-right font-normal">取值来源</th>
                                                </tr>
                                            </thead>
                                            <tbody>
                                                {(row.entries ?? []).map((entry, i) => (
                                                    <tr key={i} className="border-t border-(--border) align-top">
                                                        <td className="py-1 pr-3">{entry.summary || "—"}</td>
                                                        <td className="py-1 pr-3 tabular-nums">
                                                            {voucherAccounts.find((a) => a.id === entry.accountId)
                                                                ? `${voucherAccounts.find((a) => a.id === entry.accountId)!.code} ${voucherAccounts.find((a) => a.id === entry.accountId)!.name}`
                                                                : entry.accountId}
                                                        </td>
                                                        <td className="py-1 pr-3">{entry.isDebit ? "借" : "贷"}</td>
                                                        <td className="py-1 text-right tabular-nums">{fmtAmount(entry.amount)}</td>
                                                        <td className="py-1 text-right tabular-nums">{sourceLabel(entry.source)}</td>
                                                    </tr>
                                                ))}
                                            </tbody>
                                        </table>
                                    </div>
                                ),
                            }}
                        />
                    </div>
                </Dialog>
            )}
            {/* 导入结果：成功 / 跳过张数与告警明细 */}
            <Modal
                open={importResult !== null}
                title="导入结果"
                width={520}
                onCancel={() => setImportResult(null)}
                onOk={() => setImportResult(null)}
                okText="确定"
                cancelText="关闭"
            >
                {importResult && (
                    <div className="flex flex-col gap-2 py-1 text-[13px] text-(--foreground)">
                        <div>
                            解析 {importResult.totalRows ?? 0} 行，成功导入 <b>{importResult.imported ?? 0}</b> 张发票，
                            跳过 <b>{importResult.skipped ?? 0}</b> 行。
                        </div>
                        {(importResult.warnings?.length ?? 0) > 0 && (
                            <div className="flex flex-col gap-1">
                                <span className="text-(--muted-foreground)">告警：</span>
                                <ul className="ml-4 list-disc text-[12.5px] text-(--foreground)">
                                    {(importResult.warnings ?? []).map((w, i) => (
                                        <li key={i}>{w}</li>
                                    ))}
                                </ul>
                            </div>
                        )}
                    </div>
                )}
            </Modal>
            {showEntry && token && accountSetId && (
                <InvoiceEntryDialog
                    key={editingInvoice?.id ?? "new"}
                    kind={kind}
                    initialInvoiceType={entryInvoiceType}
                    editing={editingInvoice}
                    token={token}
                    accountSetId={accountSetId}
                    onClose={() => {
                        setShowEntry(false);
                        setEditingInvoice(null);
                    }}
                    onSaved={() => void data.reload()}
                />
            )}
            {addToast && <Toast text={addToast} onClose={() => setAddToast(null)} />}
            </Page>
        </>
    );
}

/** 错误可见化小件：有错误时渲染红色提示行，无错误渲染 null。 */
function error2(err: string | null) {
    return err ? <div className="px-3 py-2 text-[13px] text-(--danger)">{err}</div> : null;
}

/** 销项发票。 */
export function SalesInvoice() {
    return <InvoiceListPage kind="sales" />;
}

/** 进项发票。 */
export function PurchaseInvoice() {
    return <InvoiceListPage kind="purchase" />;
}

/* ---------- 费用单据（已接后端） ---------- */

/** 费用单据接口前缀。 */
const expenseBase = (accountSetId: string) => `/api/accountsets/${accountSetId}/expensebills`;

/** 结算方式候选项。 */
const SETTLE_METHODS = ["银行转账", "现金", "支付宝", "微信支付", "其他"];

/** 费用单据表单（金额保留字符串，提交时再转数字）。 */
type ExpenseFormState = {
    billNo: string;
    billDate: string;
    reason: string;
    expenseType: string;
    payee: string;
    settleMethod: string;
    amount: string;
    deductibleTax: string;
};

/** 空表单：编号留空由后端按 FY-0001 规则生成。 */
const emptyExpenseForm = (date: string): ExpenseFormState => ({
    billNo: "",
    billDate: date,
    reason: "",
    expenseType: "办公费",
    payee: "",
    settleMethod: "银行转账",
    amount: "",
    deductibleTax: "",
});

/** 二进制下载（xlsx）：fetch + blob + a[download]，返回错误文案（成功返回 null）。 */
async function expenseDownload(url: string, token: string, fallbackName: string): Promise<string | null> {
    const res = await fetch(url, { headers: { Authorization: `Bearer ${token}` } });
    if (!res.ok) {
        const body = await res.json().catch(() => null);
        const message = body && typeof body === "object" && "message" in body ? String((body as { message?: unknown }).message ?? "") : "";
        return message || `下载失败（HTTP ${res.status}）`;
    }
    const disposition = res.headers.get("Content-Disposition") ?? "";
    const star = /filename\*=UTF-8''([^;\n]+)/i.exec(disposition);
    const plain = /filename="?([^";\n]+)"?/i.exec(disposition);
    const name = star ? decodeURIComponent(star[1]) : plain?.[1] ?? fallbackName;
    const href = URL.createObjectURL(await res.blob());
    const a = document.createElement("a");
    a.href = href;
    a.download = name;
    a.click();
    URL.revokeObjectURL(href);
    return null;
}

/** 上传 .xlsx 到导入端点，返回解析结果或错误文案。 */
async function expenseUpload<T>(url: string, token: string, file: File): Promise<{ data?: T; error?: string }> {
    const form = new FormData();
    form.append("file", file);
    const res = await fetch(url, { method: "POST", headers: { Authorization: `Bearer ${token}` }, body: form });
    const body = await res.json().catch(() => null);
    if (!res.ok) {
        const message = body && typeof body === "object" && "message" in body ? String((body as { message?: unknown }).message ?? "") : "";
        return { error: message || `导入失败（HTTP ${res.status}）` };
    }
    return { data: body as T };
}

/**
 * 费用单据页：登记 / 修改 / 删除 / 批量删除 / 导入导出 / 生成凭证。
 * 凭证口径与后端一致：借 费用科目（不含税）+ 借 进项税额（可抵扣税额）/ 贷 对方科目（含税）。
 */
export function ExpenseBill() {
    const defaultPeriod = useDefaultAccountingPeriod();
    const [userPeriod, setUserPeriod] = useState<AccountingPeriod | null>(null);
    const period = userPeriod ?? defaultPeriod;
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";

    const [bills, setBills] = useState<ExpenseBillDto[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [showAll, setShowAll] = useState(false);
    const [selected, setSelected] = useState<Set<string>>(new Set());
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<string | null>(null);

    const [accounts, setAccounts] = useState<AccountDto[]>([]);
    const [showExpense, setShowExpense] = useState(false);
    const [expForm] = Form.useForm();
    const expAmount = Number(Form.useWatch("amount", expForm) || 0);
    const expTax = Number(Form.useWatch("deductibleTax", expForm) || 0);
    const expBillNo = Form.useWatch("billNo", expForm);
    const [editId, setEditId] = useState<string | null>(null);
    const [voucherIds, setVoucherIds] = useState<string[]>([]);
    const [showVoucher, setShowVoucher] = useState(false);
    const [voucherForm, setVoucherForm] = useState({ expense: "", counter: "", tax: "", word: "记" });
    const [importResult, setImportResult] = useState<ExpenseImportResultDto | null>(null);
    const [confirmDelete, setConfirmDelete] = useState<{ ids: string[]; label: string } | null>(null);
    const importRef = useRef<HTMLInputElement>(null);

    const stepPeriod = (delta: number) => setUserPeriod(shiftPeriod(period, delta));

    const reload = useCallback(async () => {
        if (!accountSetId) {
            setLoading(false);
            return;
        }
        setLoading(true);
        try {
            const api = new ExpensesApi(apiConfig(token));
            setBills(await api.accountsetsAccountSetIdExpensebillsGet({ accountSetId }));
            setError(null);
        } catch (err) {
            setError(await apiErrorMessage(err, "加载费用单据失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void reload();
    }, [reload]);

    /** 期间内单据（勾选「显示全部」时不按期间过滤），按单据日期倒序。 */
    const visible = useMemo(() => {
        const list = showAll
            ? bills
            : bills.filter((b) => {
                  const date = fmtDate(b.billDate);
                  return date >= period.startDate && date <= period.endDate;
              });
        return [...list].sort((a, b) => {
            const d = fmtDate(b.billDate).localeCompare(fmtDate(a.billDate));
            return d !== 0 ? d : (b.billNo ?? "").localeCompare(a.billNo ?? "");
        });
    }, [bills, showAll, period.startDate, period.endDate]);

    const totalAmount = visible.reduce((s, b) => s + (b.amount ?? 0), 0);
    const totalTax = visible.reduce((s, b) => s + (b.deductibleTax ?? 0), 0);
    const selectableIds = visible.map((b) => b.id ?? "").filter(Boolean);
    const allSelected = selectableIds.length > 0 && selectableIds.every((id) => selected.has(id));

    const toggleSel = (id: string) =>
        setSelected((prev) => {
            const next = new Set(prev);
            if (next.has(id)) next.delete(id);
            else next.add(id);
            return next;
        });

    const toggleAll = () => setSelected(allSelected ? new Set() : new Set(selectableIds));

    /** 打开新增 / 编辑弹窗；编辑时回填单据要素。 */
    const openEdit = (bill?: ExpenseBillDto) => {
        setEditId(bill?.id ?? null);
        expForm.setFieldsValue(
            bill
                ? {
                      billNo: bill.billNo ?? "",
                      billDate: bill.billDate ? dayjs(fmtDate(bill.billDate)) : null,
                      reason: bill.reason ?? "",
                      expenseType: bill.expenseType ?? "",
                      payee: bill.payee ?? "",
                      settleMethod: bill.settleMethod ?? "",
                      amount: bill.amount ?? "",
                      deductibleTax: bill.deductibleTax ?? "",
                  }
                : { ...emptyExpenseForm(period.startDate), billDate: dayjs(period.startDate) },
        );
        setShowExpense(true);
    };

    const submitForm = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        // 必填与金额校验交给 antd Form，错误显示在字段下方。
        const values = await expForm.validateFields().catch(() => null);
        if (!values) {
            return;
        }
        const amount = Number(values.amount || 0);
        const tax = Number(values.deductibleTax || 0);
        setBusy(true);
        const body = {
            billNo: String(values.billNo ?? "").trim() || undefined,
            billDate: new Date(values.billDate.format("YYYY-MM-DD")),
            reason: String(values.reason).trim(),
            expenseType: String(values.expenseType).trim(),
            payee: String(values.payee ?? "").trim() || undefined,
            settleMethod: values.settleMethod || undefined,
            amount,
            deductibleTax: tax,
        };
        try {
            const api = new ExpensesApi(apiConfig(token));
            if (editId) {
                await api.accountsetsAccountSetIdExpensebillsIdPut({ accountSetId, id: editId, saveExpenseBillRequest: body });
            } else {
                await api.accountsetsAccountSetIdExpensebillsPost({ accountSetId, saveExpenseBillRequest: body });
            }
            setToast(editId ? "已保存修改" : "已新增费用单据");
            setShowExpense(false);
            setEditId(null);
            await reload();
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存失败"));
        } finally {
            setBusy(false);
        }
    };

    /** 删除（单张）与批量删除共用：已入账单据由后端跳过并给出原因。 */
    const runDelete = async () => {
        if (!token || !accountSetId || !confirmDelete || busy) {
            return;
        }
        setBusy(true);
        const ids = confirmDelete.ids;
        try {
            const api = new ExpensesApi(apiConfig(token));
            if (ids.length === 1) {
                await api.accountsetsAccountSetIdExpensebillsIdDelete({ accountSetId, id: ids[0] });
                setToast("已删除 1 张费用单据");
            } else {
                const res = await api.accountsetsAccountSetIdExpensebillsBulkDeletePost({
                    accountSetId,
                    expenseBulkIdsRequest: { ids },
                });
                setToast(
                    `已删除 ${res.affected ?? 0} 张费用单据` +
                        ((res.skipped ?? 0) > 0 ? `，跳过 ${res.skipped} 张（已生成凭证的单据需先删除凭证）` : ""),
                );
            }
            setSelected(new Set());
            setConfirmDelete(null);
            await reload();
        } catch (err) {
            setToast(await apiErrorMessage(err, "删除失败"));
        } finally {
            setBusy(false);
        }
    };

    /** 生成凭证前按需加载末级科目，并预选常见科目（管理费用 / 银行存款 / 进项税额）。 */
    const openVoucherDialog = async () => {
        if (selected.size === 0) {
            setToast("请先勾选要生成凭证的费用单据");
            return;
        }
        setVoucherIds([...selected]);
        if (accounts.length === 0 && token && accountSetId) {
            try {
                const list = await new AccountsApi(apiConfig(token)).accountsetsAccountSetIdAccountsGet({
                    accountSetId,
                    leafOnly: true,
                });
                setAccounts(list);
                const pick = (pred: (a: AccountDto) => boolean) => list.find(pred)?.id ?? "";
                setVoucherForm((prev) => ({
                    ...prev,
                    expense: prev.expense || pick((a) => (a.code ?? "").startsWith("5602") || (a.code ?? "").startsWith("5601")),
                    counter: prev.counter || pick((a) => (a.code ?? "").startsWith("1002")),
                    tax: prev.tax || pick((a) => (a.code ?? "").startsWith("2221") && (a.name ?? "").includes("进项税额")),
                }));
            } catch {
                // 科目加载失败不阻断弹窗：用户可手动选择。
            }
        }
        setShowVoucher(true);
    };

    const generateVouchers = async () => {
        if (!token || !accountSetId || busy || voucherIds.length === 0) {
            return;
        }
        if (!voucherForm.expense || !voucherForm.counter) {
            setToast("请选择费用科目与对方科目");
            return;
        }
        setBusy(true);
        const word = voucherForm.word.trim() || undefined;
        const taxAccountId = voucherForm.tax || undefined;
        try {
            const api = new ExpensesApi(apiConfig(token));
            if (voucherIds.length === 1) {
                const res = await api.accountsetsAccountSetIdExpensebillsIdVoucherPost({
                    accountSetId,
                    id: voucherIds[0],
                    generateExpenseVoucherRequest: {
                        expenseAccountId: voucherForm.expense,
                        counterAccountId: voucherForm.counter,
                        taxAccountId,
                        word,
                    },
                });
                setToast(`已生成凭证 ${res.voucherText ?? ""}`);
            } else {
                const res = await api.accountsetsAccountSetIdExpensebillsVouchersPost({
                    accountSetId,
                    generateExpenseVouchersRequest: {
                        billIds: voucherIds,
                        expenseAccountId: voucherForm.expense,
                        counterAccountId: voucherForm.counter,
                        taxAccountId,
                        word,
                    },
                });
                const failures = res.failures ?? [];
                setToast(
                    `已生成 ${res.generated ?? 0} 张凭证` +
                        ((res.skipped ?? 0) > 0 ? `，跳过 ${res.skipped} 张` : "") +
                        (failures.length > 0 ? `，失败 ${failures.length} 张：${failures[0].reason ?? ""}` : ""),
                );
            }
            setShowVoucher(false);
            setSelected(new Set());
            await reload();
        } catch (err) {
            setToast(await apiErrorMessage(err, "生成凭证失败"));
        } finally {
            setBusy(false);
        }
    };

    const exportBills = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await expenseDownload(`${expenseBase(accountSetId)}/export`, token, "费用单据.xlsx");
        if (err) {
            setToast(err);
        }
    };

    const downloadTemplate = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await expenseDownload(`${expenseBase(accountSetId)}/import-template`, token, "费用单据导入模板.xlsx");
        if (err) {
            setToast(err);
        }
    };

    const submitImport = async (file: File) => {
        if (!token || !accountSetId) {
            return;
        }
        setBusy(true);
        try {
            const res = await expenseUpload<ExpenseImportResultDto>(`${expenseBase(accountSetId)}/import`, token, file);
            if (res.error) {
                setToast(res.error);
            } else {
                const result = res.data ?? null;
                setImportResult(result);
                // 导入单据的日期取自文件，可能落在当前期间之外；列表按期间过滤，
                // 不切期间会「导入成功却看不到」。切到数据所在月份后再刷新。
                const first = result?.firstDate ? fmtDate(result.firstDate) : "";
                const last = result?.lastDate ? fmtDate(result.lastDate) : "";
                const written = (result?.imported ?? 0) + (result?.updated ?? 0);
                if (written > 0 && !!last && (last < period.startDate || first > period.endDate)) {
                    const [y, m] = last.split("-").map(Number);
                    if (y && m) setUserPeriod(makePeriod(y, m));
                }
                await reload();
            }
        } finally {
            setBusy(false);
        }
    };

    const cols: Col[] = [
        { key: "ck", title: <CheckBox label="" checked={allSelected} onChange={toggleAll} />, width: "36px" },
        // 列顺序与「费用单据」一致
        { key: "date", title: "单据日期", width: "110px" },
        { key: "reason", title: "费用事由" },
        { key: "type", title: "费用类型", width: "110px" },
        { key: "payee", title: "收款人", width: "100px" },
        { key: "settle", title: "结算方式", width: "110px" },
        { key: "deductTax", title: "可抵扣税额", align: "right", width: "120px" },
        { key: "amount", title: "单据金额（含税）", align: "right", width: "120px" },
        { key: "voucher", title: "关联凭证", width: "110px" },
        { key: "no", title: "单据编号", width: "130px" },
        { key: "ops", title: "操作", fixed: "right", width: "120px" },
    ];

    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <PeriodStepper
                            text={`${period.year}年${period.month}月`}
                            onPrev={() => stepPeriod(-1)}
                            onNext={() => stepPeriod(1)}
                            value={period}
                            onPick={setUserPeriod}
                        />
                        <CheckBox label="显示全部" checked={showAll} onChange={() => setShowAll((v) => !v)} />
                    </>
                }
                right={
                    <>
                        <Btn variant="primary" dropdown onClick={() => openEdit()}>新增</Btn>
                        <Btn dropdown title="从 .xlsx 导入费用单据（按单据编号更新已存在单据）" onClick={() => importRef.current?.click()}>
                            导入
                        </Btn>
                        <ExportBtn disabled={busy} title="导出全部费用单据为 .xlsx" onClick={() => void exportBills()}>
                            导出
                        </ExportBtn>
                        <Dropdown
                            trigger={["click"]}
                            menu={{
                                items: [{ key: "delete", label: "批量删除" }],
                                onClick: () =>
                                    selected.size === 0 ? setToast("请先勾选要删除的费用单据") : setConfirmDelete({ ids: [...selected], label: `${selected.size} 张单据` }),
                            }}
                        >
                            <Btn dropdown disabled={busy} title="对勾选单据执行批量操作">批量操作</Btn>
                        </Dropdown>
                        <Btn dropdown disabled={busy} title="对勾选的未入账单据生成凭证" onClick={() => void openVoucherDialog()}>
                            生成凭证
                        </Btn>
                        <RefreshIcon onClick={() => void reload()} />
                    </>
                }
            />
            <input
                ref={importRef}
                type="file"
                accept=".xlsx"
                className="hidden"
                onChange={(e) => {
                    const file = e.target.files?.[0];
                    e.target.value = "";
                    if (file) {
                        void submitImport(file);
                    }
                }}
            />
            <div className="flex-1 px-4">
                {error2(error)}
                {loading && <div className="px-3 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                <Table
                    cols={cols}
                    rows={[
                        // 空数据时不渲染合计行，空态交给 Table 的 empty
                        ...(visible.length
                            ? [
                                  {
                                      ck: "",
                                      date: "",
                                      no: "",
                                      type: "",
                                      reason: <span className="font-bold text-(--foreground)">合计（{visible.length} 张）</span>,
                                      settle: "",
                                      payee: "",
                                      deductTax: totalTax.toFixed(2),
                                      amount: totalAmount.toFixed(2),
                                      voucher: "",
                                      status: "",
                                      ops: "",
                                      __style: { background: "var(--table-zebra-bg)", fontWeight: 500 },
                                  } as Row,
                              ]
                            : []),
                        ...visible.map(
                            (b) =>
                                ({
                                    ck: <CheckBox label="" checked={selected.has(b.id ?? "")} onChange={() => toggleSel(b.id ?? "")} />,
                                    date: fmtDate(b.billDate),
                                    no: b.billNo,
                                    type: b.expenseType,
                                    reason: b.reason,
                                    settle: b.settleMethod ?? "",
                                    payee: b.payee ?? "",
                                    deductTax: (b.deductibleTax ?? 0).toFixed(2),
                                    amount: (b.amount ?? 0).toFixed(2),
                                    voucher: b.voucherText ?? "",
                                    status: <StatusPill tone={b.voucherText ? "green" : "gray"}>{b.statusText}</StatusPill>,
                                    ops: (
                                        <span className="flex items-center gap-3">
                                            <LinkAction disabled={Boolean(b.voucherText)} onClick={() => openEdit(b)}>
                                                编辑
                                            </LinkAction>
                                            <LinkAction danger disabled={Boolean(b.voucherText)} onClick={() => setConfirmDelete({ ids: [b.id ?? ""], label: b.billNo ?? "" })}>
                                                删除
                                            </LinkAction>
                                        </span>
                                    ),
                                    __style: selected.has(b.id ?? "") ? { background: "var(--brand-soft)" } : undefined,
                                }) as Row
                        ),
                    ]}
                    empty={visible.length === 0 && !loading ? <EmptyTip text="本期暂无费用单据" /> : undefined}
                />
            </div>
            <Pager total={visible.length} />
            {/* 新增 / 编辑单据 */}
            {showExpense && (
                <Dialog
                    title={editId ? `编辑费用单据 ${expBillNo ?? ""}` : "新增费用单据"}
                    width={520}
                    onClose={() => {
                        setShowExpense(false);
                        setEditId(null);
                    }}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" disabled={busy} onClick={() => void submitForm()}>
                                保存
                            </Btn>
                            <Btn
                                onClick={() => {
                                    setShowExpense(false);
                                    setEditId(null);
                                }}
                            >
                                取消
                            </Btn>
                        </div>
                    }
                >
                    <Form
                        form={expForm}
                        layout="horizontal"
                        labelAlign="right"
                        labelCol={{ style: { width: 110 } }}
                        wrapperCol={{ style: { width: 260 } }}
                        className="px-1 text-[13px] text-(--foreground)"
                    >
                        <Form.Item wrapperCol={{ style: { maxWidth: 460 } }}>
                            <HintBox>
                                单据编号留空时自动生成（FY-0001）。单据金额为含税总额，可抵扣税额需小于单据金额。
                            </HintBox>
                        </Form.Item>
                        <Form.Item label="单据编号" name="billNo">
                            <Input placeholder="留空自动生成" />
                        </Form.Item>
                        <Form.Item label="单据日期" name="billDate" rules={[{ required: true, message: "请选择单据日期" }]}>
                            <DatePicker className="w-full" placeholder="请选择" />
                        </Form.Item>
                        <Form.Item label="费用事由" name="reason" rules={[{ required: true, whitespace: true, message: "请填写费用事由" }]}>
                            <Input />
                        </Form.Item>
                        <Form.Item label="费用类型" name="expenseType" rules={[{ required: true, message: "请选择费用类型" }]}>
                            <AntSelect options={["办公费", "差旅费", "业务招待费", "水电费", "房租", "通讯费", "运输费", "其他"].map((v) => ({ value: v, label: v }))} />
                        </Form.Item>
                        <Form.Item label="收款人" name="payee">
                            <Input />
                        </Form.Item>
                        <Form.Item label="结算方式" name="settleMethod">
                            <AntSelect options={SETTLE_METHODS.map((v) => ({ value: v, label: v }))} />
                        </Form.Item>
                        <Form.Item
                            label="单据金额"
                            name="amount"
                            rules={[
                                { required: true, message: "请填写单据金额" },
                                { validator: (_, v) => (Number(v) > 0 ? Promise.resolve() : Promise.reject(new Error("单据金额需大于 0"))) },
                            ]}
                        >
                            <InputNumber className="w-full" min={0} controls={false} placeholder="含税总额" />
                        </Form.Item>
                        <Form.Item
                            label="可抵扣税额"
                            name="deductibleTax"
                            dependencies={["amount"]}
                            rules={[
                                { validator: (_, v) => {
                                    const tax = Number(v || 0);
                                    const amt = Number(expForm.getFieldValue("amount") || 0);
                                    if (tax < 0) return Promise.reject(new Error("可抵扣税额需大于等于 0"));
                                    if (tax >= amt) return Promise.reject(new Error("可抵扣税额需小于单据金额"));
                                    return Promise.resolve();
                                } },
                            ]}
                        >
                            <InputNumber className="w-full" min={0} controls={false} placeholder="无进项税额填 0" />
                        </Form.Item>
                        <Form.Item label=" " colon={false}>
                            <span className="text-[12px] text-(--muted-foreground)">不含税金额 {(expAmount - expTax).toFixed(2)} 元</span>
                        </Form.Item>
                    </Form>
                </Dialog>
            )}
            {/* 生成凭证 */}
            {showVoucher && (
                <Dialog
                    title="生成凭证"
                    width={520}
                    onClose={() => setShowVoucher(false)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" disabled={busy} onClick={() => void generateVouchers()}>
                                确定
                            </Btn>
                            <Btn onClick={() => setShowVoucher(false)}>取消</Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                        <HintBox>
                            已勾选 {voucherIds.length} 张单据，将逐张生成「借 费用科目（不含税）+ 借 进项税额（可抵扣税额）/ 贷 对方科目（含税）」。
                            税额科目留空时自动取 2221 下的「进项税额」。
                        </HintBox>
                        {([
                            [
                                "费用科目：",
                                <Select
                                    key="e"
                                    className={FORM_CONTROL_W}
                                    value={voucherForm.expense}
                                    onChange={(v) => setVoucherForm({ ...voucherForm, expense: v })}
                                    options={accounts.map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` }))}
                                />,
                            ],
                            [
                                "对方科目：",
                                <Select
                                    key="c"
                                    className={FORM_CONTROL_W}
                                    value={voucherForm.counter}
                                    onChange={(v) => setVoucherForm({ ...voucherForm, counter: v })}
                                    options={accounts.map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` }))}
                                />,
                            ],
                            [
                                "税额科目：",
                                <Select
                                    key="t"
                                    className={FORM_CONTROL_W}
                                    value={voucherForm.tax}
                                    onChange={(v) => setVoucherForm({ ...voucherForm, tax: v })}
                                    options={[
                                        { value: "", label: "自动：应交税费-进项税额" },
                                        ...accounts.map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` })),
                                    ]}
                                />,
                            ],
                            [
                                "凭证字：",
                                <TextInput key="w" className={FORM_CONTROL_W} value={voucherForm.word} onChange={(v) => setVoucherForm({ ...voucherForm, word: v })} />,
                            ],
                        ] as Array<[string, ReactNode]>).map(([label, control]) => (
                            <label key={label} className="flex items-center gap-3">
                                <span className={`${FORM_LABEL_W} text-right`}>{label}</span>
                                {control}
                            </label>
                        ))}
                    </div>
                </Dialog>
            )}
            {/* 删除确认 */}
            {confirmDelete && (
                <Dialog
                    title="确认删除"
                    onClose={() => setConfirmDelete(null)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" disabled={busy} onClick={() => void runDelete()}>
                                确定删除
                            </Btn>
                            <Btn onClick={() => setConfirmDelete(null)}>取消</Btn>
                        </div>
                    }
                >
                    <div className="px-1 py-2 text-[13px] text-(--foreground)">
                        将删除{confirmDelete.label || "所选费用单据"}，删除后不可恢复。已生成凭证的单据会被跳过。
                    </div>
                </Dialog>
            )}
            {/* 导入结果 */}
            {importResult && (
                <Dialog
                    title="导入结果"
                    width={520}
                    onClose={() => setImportResult(null)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" onClick={() => setImportResult(null)}>
                                确定
                            </Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-2 px-1 py-1 text-[13px] text-(--foreground)">
                        <div>
                            新增 <b>{importResult.imported ?? 0}</b> 张，更新 <b>{importResult.updated ?? 0}</b> 张。
                        </div>
                        {(importResult.failures?.length ?? 0) > 0 && (
                            <div className="flex flex-col gap-1">
                                <span className="text-(--muted-foreground)">失败明细：</span>
                                <ul className="ml-4 max-h-[220px] list-disc overflow-auto text-[12.5px] text-(--foreground)">
                                    {(importResult.failures ?? []).map((f, i) => (
                                        <li key={i}>
                                            第 {f.row} 行：{f.reason}
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        )}
                        <LinkAction onClick={() => void downloadTemplate()}>下载导入模板</LinkAction>
                    </div>
                </Dialog>
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 发票资金一览表（已接后端） ---------- */

export function InvoiceSummary() {
    const defaultPeriod = useDefaultAccountingPeriod();
    const [userPeriod, setUserPeriod] = useState<AccountingPeriod | null>(null);
    const period = userPeriod ?? defaultPeriod;
    const { rows, loading, error, reload } = useFundOverview(period.startDate, period.endDate);
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";

    /** 导出资金一览表（按往来单位的票款差异）。 */
    const exportOverview = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const res = await fetch(
            `/api/accountsets/${accountSetId}/invoices/fund-overview/export` +
                `?startDate=${period.startDate}&endDate=${period.endDate}&period=${period.year}-${String(period.month).padStart(2, "0")}`,
            { headers: { Authorization: `Bearer ${token}` } },
        );
        if (!res.ok) {
            return;
        }
        const disposition = res.headers.get("Content-Disposition") ?? "";
        const star = /filename\*=UTF-8''([^;\n]+)/i.exec(disposition);
        const plain = /filename="?([^";\n]+)"?/i.exec(disposition);
        const name = star ? decodeURIComponent(star[1]) : plain?.[1] ?? "发票资金一览表.xlsx";
        const url = URL.createObjectURL(await res.blob());
        const anchor = document.createElement("a");
        anchor.href = url;
        anchor.download = name;
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        URL.revokeObjectURL(url);
    };
    const cols: Col[] = [
        { key: "partner", title: "往来单位", width: "200px" },
        { key: "sales", title: "销项发票金额（含税）", align: "right", group: "发票" },
        { key: "received", title: "收款金额", align: "right", group: "资金" },
        { key: "notInvoiced", title: "未开发票金额（含税）", align: "right", group: "差异" },
        { key: "notReceived", title: "未收款金额", align: "right", group: "差异" },
        { key: "ops", title: "操作", fixed: "right", width: "110px" },
    ];
    const tableRows: Row[] = rows.map((r) => ({
        partner: <span className="text-(--brand)">{r.partnerName}</span>,
        sales: (r.salesWithTax ?? 0).toFixed(2),
        received: (r.received ?? 0).toFixed(2),
        notInvoiced: (r.notInvoiced ?? 0).toFixed(2),
        notReceived: (r.notReceived ?? 0).toFixed(2),
        // 逐户核对后端未提供端点
        ops: <WipTag text="核对建设中" />,
    }));
    return (
        <Page>
            <ToolRow
                left={
                    <PeriodStepper
                        text={`${period.year}年${period.month}月`}
                        onPrev={() => setUserPeriod(shiftPeriod(period, -1))}
                        onNext={() => setUserPeriod(shiftPeriod(period, 1))}
                        value={period}
                        onPick={setUserPeriod}
                    />
                }
                right={
                    <>
                        <ExportBtn title="导出当前期间的发票资金一览表" onClick={() => void exportOverview()}>导出</ExportBtn>
                        <RefreshIcon onClick={() => void reload()} />
                    </>
                }
            />
            <div className="flex-1 px-4">
                {error2(error)}
                {loading && <div className="px-3 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                <Table cols={cols} rows={tableRows} empty={rows.length === 0 && !loading && !error ? <EmptyTip /> : undefined} />
            </div>
            {/* 真实数据不足一页时隐藏分页控件，不显示假页码 */}
            <Pager total={rows.length} />
        </Page>
    );
}

/* ---------- 发票风险分析（引导页，建设中） ---------- */

const RISK_POINTS = [
    {
        color: "var(--tone-green)",
        text: "发票风险分析数据来源于企业通过一键取票从税局获取的发票数据，通过获取的发票数据，依据相关政策规定为您公司检测可能存在的发票风险及销售采购资金分析等",
    },
    {
        color: "var(--warn-icon)",
        text: "进销项对比、虚开发票、采购虚假发票、销售采购资金分析、销售收入分析等多维度分析发票潜在风险",
    },
    {
        color: "var(--tone-red)",
        text: "通过发票风险分析，可了解企业当前开票是否合规，客户及供应商情况，商品明细信息，规避企业潜在的发票风险",
    },
];

export function InvoiceRisk() {
    return (
        <Page>
            <WipNotice text="发票风险分析依赖一键取票取得的税局发票数据，后端尚未提供分析端点，本页为功能介绍（建设中）。" />
            <div className="flex flex-1 items-center justify-center px-4 py-10">
                <div className="flex w-[1100px] max-w-full items-center gap-10 rounded-2xl border border-(--border) bg-(--card) px-10 py-12 shadow-[0_1px_2px_rgba(16,24,40,0.04)]">
                    <div className={`${FORM_CONTROL_W} flex h-[240px] shrink-0 items-center justify-center rounded-xl border border-(--border) bg-(--table-zebra-bg) text-[13px] text-(--muted-foreground)`}>
                        风险分析插画
                    </div>
                    <div className="flex flex-1 flex-col items-center">
                        <div className="text-[22px] font-bold text-(--foreground)">发票风险分析</div>
                        <div className="mt-6 flex flex-col gap-4">
                            {RISK_POINTS.map((p, i) => (
                                <div key={i} className="flex items-start gap-2 text-[13px] text-(--muted-foreground)">
                                    <span
                                        className="mt-1.5 h-2 w-2 shrink-0 rounded-full"
                                        style={{ background: p.color }}
                                    />
                                    {p.text}
                                </div>
                            ))}
                        </div>
                        <div className="mt-8">
                            <WipBtn title="发票风险分析建设中，后端未提供端点">立即分析</WipBtn>
                        </div>
                    </div>
                </div>
            </div>
        </Page>
    );
}

/** 商品明细页签：把发票列表接口返回的行明细按行摊开，均为真实数据（无独立后端端点）。 */
function InvoiceGoodsTable({
    kind,
    period,
    invoices,
    loading,
    error,
    onTab,
    onStep,
    onReload,
}: {
    kind: "sales" | "purchase";
    period: AccountingPeriod;
    invoices: InvoiceDto[];
    loading: boolean;
    error: string | null;
    onTab: (i: number) => void;
    onStep: (d: number) => void;
    onReload: () => void;
}) {
    const cols: Col[] = [
        { key: "no", title: "发票号码", width: "150px" },
        { key: "date", title: "开票日期", width: "100px" },
        { key: "type", title: "发票种类", width: "100px" },
        ...(kind === "purchase" ? ([{ key: "period", title: "税款所属期", width: "100px" }] as Col[]) : []),
        { key: "partner", title: kind === "sales" ? "客户名称" : "供应商名称", width: "160px" },
        { key: "goods", title: "商品名称", width: "150px" },
        { key: "amount", title: "金额", align: "right", width: "100px" },
        { key: "rate", title: "税率", width: "70px" },
        { key: "tax", title: "税额", align: "right", width: "90px" },
        { key: "total", title: "价税合计", align: "right", width: "100px" },
    ];
    // 行明细摊平：一张发票多行商品时逐行展示
    const flat: Row[] = [];
    invoices.forEach((inv) => {
        (inv.lines ?? []).forEach((ln, i) => {
            const amount = ln.amount ?? 0;
            const tax = ln.taxAmount ?? 0;
            flat.push({
                no: `${inv.invoiceNo ?? ""}${(inv.lines ?? []).length > 1 ? `-${i + 1}` : ""}`,
                date: fmtDate(inv.issueDate),
                type: inv.invoiceType,
                period: fmtTaxPeriod(inv.taxPeriod),
                partner: inv.partnerName,
                goods: ln.goodsName,
                amount: amount.toFixed(2),
                rate: fmtRate(ln.taxRate),
                tax: tax.toFixed(2),
                total: (ln.totalWithTax ?? amount + tax).toFixed(2),
            });
        });
    });
    const sum = (key: string) => flat.reduce((a, r) => a + Number(r[key] ?? 0), 0);
    const totalRow: Row = {
        no: "合计",
        date: "",
        type: "",
        period: "",
        partner: "",
        goods: "",
        amount: sum("amount").toFixed(2),
        rate: "",
        tax: sum("tax").toFixed(2),
        total: sum("total").toFixed(2),
        __style: { background: "var(--table-zebra-bg)", fontWeight: 700, color: "var(--foreground)" },
    };
    // 合计行在最后一行，；没有明细时只剩这一行，金额列显示 0.00。
    const rows: Row[] = [...flat, totalRow];
    return (
        <>
            <PageHeader
                tabs={
                    <SubTabs
                        tabs={kind === "sales" ? ["销项发票", "商品明细"] : ["进项发票", "商品明细", "暂不入账发票"]}
                        active={1}
                        onChange={onTab}
                    />
                }
            />
            <Page>
            <ToolRow
                left={
                    <PeriodStepper
                        text={`${period.year}年${period.month}月`}
                        onPrev={() => onStep(-1)}
                        onNext={() => onStep(1)}
                        value={period}
                        onPick={pickToStep(period, onStep)}
                    />
                }
                right={
                    <>
                        <WipBtn dropdown title="批量操作建设中，后端未提供端点">批量操作</WipBtn>
                        <RefreshIcon onClick={onReload} />
                    </>
                }
            />
            <div className="flex-1 px-4">
                {error2(error)}
                {loading && <div className="px-3 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                <Table cols={cols} rows={rows} empty={<EmptyTip />} />
            </div>
            </Page>
        </>
    );
}

/** 暂不入账发票页签：真实数据（发票列表接口 status=3 暂不入账），「恢复正常入账」走状态变更端点把发票退回正常入账流程。 */
function InvoicePendingTable({ period, onTab, onStep, onRestored }: { period: AccountingPeriod; onTab: (i: number) => void; onStep: (d: number) => void; onRestored?: () => void }) {
    const data = useInvoiceData(2, period.startDate, period.endDate, 3);
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [selected, setSelected] = useState<Set<string>>(new Set());
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    /** 显示所有信息：展开全部商品行与商品行数。 */
    const [showAll, setShowAll] = useState(false);

    /** 恢复正常入账：把暂不入账发票状态恢复为正常入账，使其重新回到入账流程（凭证在销项 / 进项发票页勾选后生成）。 */
    const postNow = async (ids: string[]) => {
        if (!token || !accountSetId || busy) {
            return;
        }
        if (ids.length === 0) {
            setToast("请先勾选要入账的发票");
            return;
        }
        setBusy(true);
        try {
            const res = await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesBulkStatusPost({
                accountSetId,
                bulkInvoiceStatusRequest: { ids, status: 1 },
            });
            setToast(`已恢复 ${res.affected ?? 0} 张发票至入账流程`);
        } catch (e) {
            setToast(await apiErrorMessage(e, "入账失败"));
        } finally {
            setSelected(new Set());
            setBusy(false);
            await data.reload();
            // 恢复后同步刷新父级进项列表与合计，避免切回时看到旧数据。
            onRestored?.();
        }
    };

    /** 导出当前期间的暂不入账发票。 */
    const exportPending = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const res = await fetch(
            `/api/accountsets/${accountSetId}/invoices/export?direction=2&status=3` +
                `&startDate=${period.startDate}&endDate=${period.endDate}&period=${period.year}-${String(period.month).padStart(2, "0")}`,
            { headers: { Authorization: `Bearer ${token}` } },
        );
        if (!res.ok) {
            setToast("导出失败，请重试。");
            return;
        }
        const disposition = res.headers.get("Content-Disposition") ?? "";
        const star = /filename\*=UTF-8''([^;\n]+)/i.exec(disposition);
        const plain = /filename="?([^";\n]+)"?/i.exec(disposition);
        const url = URL.createObjectURL(await res.blob());
        const anchor = document.createElement("a");
        anchor.href = url;
        anchor.download = star ? decodeURIComponent(star[1]) : plain?.[1] ?? "暂不入账发票.xlsx";
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        URL.revokeObjectURL(url);
    };

    /** 批量删除暂不入账发票。 */
    const deletePending = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        if (selected.size === 0) {
            setToast("请先勾选要删除的发票");
            return;
        }
        if (!window.confirm(`确定删除已勾选的 ${selected.size} 张暂不入账发票吗？`)) {
            return;
        }
        setBusy(true);
        try {
            const res = await new InvoicesApi(apiConfig(token)).accountsetsAccountSetIdInvoicesBulkDeletePost({
                accountSetId,
                bulkInvoiceIdsRequest: { ids: [...selected] },
            });
            setToast(`已删除 ${res.affected ?? 0} 张发票`);
        } catch (e) {
            setToast(await apiErrorMessage(e, "删除失败"));
        } finally {
            setSelected(new Set());
            setBusy(false);
            await data.reload();
        }
    };

    const toggleSel = (id: string) =>
        setSelected((prev) => {
            const next = new Set(prev);
            if (next.has(id)) {
                next.delete(id);
            } else {
                next.add(id);
            }
            return next;
        });
    const allSelected = data.invoices.length > 0 && data.invoices.every((inv) => selected.has(inv.id ?? ""));
    const toggleAll = () =>
        setSelected(allSelected ? new Set() : new Set(data.invoices.map((inv) => inv.id ?? "")));

    const cols: Col[] = [
        { key: "ck", title: <CheckBox label="" checked={allSelected} onChange={toggleAll} />, width: "36px" },
        { key: "type", title: "发票种类", width: "100px" },
        { key: "inputDate", title: "录入日期", width: "100px" },
        { key: "issueDate", title: "开票日期", width: "100px" },
        { key: "no", title: "发票号码", width: "150px" },
        { key: "status", title: "发票状态", width: "90px" },
        { key: "partner", title: "供应商名称", width: "160px" },
        { key: "goods", title: "商品名称", width: "150px" },
        ...(showAll
            ? ([
                  { key: "allGoods", title: "商品明细（全部行）", width: "260px" },
                  { key: "lineCount", title: "商品行数", align: "right", width: "90px" },
              ] as Col[])
            : []),
        { key: "amount", title: "合计金额", align: "right", width: "110px" },
        { key: "rate", title: "税率", width: "70px" },
        { key: "tax", title: "合计税额", align: "right", width: "100px" },
        { key: "total", title: "价税合计", align: "right", width: "110px" },
        { key: "source", title: "发票来源", width: "100px" },
        { key: "ops", title: "操作", fixed: "right", width: "110px" },
    ];
    const rows: Row[] = data.invoices.map(
        (inv) =>
            ({
                ck: <CheckBox label="" checked={selected.has(inv.id ?? "")} onChange={() => toggleSel(inv.id ?? "")} />,
                type: inv.invoiceType,
                inputDate: fmtDate(inv.inputDate),
                issueDate: fmtDate(inv.issueDate),
                no: inv.invoiceNo,
                status: <StatusPill tone={invoiceStatusTone(inv.statusText)}>{inv.statusText}</StatusPill>,
                partner: inv.partnerName,
                goods: inv.lines?.[0]?.goodsName ?? "",
                allGoods: (inv.lines ?? []).map((l) => l.goodsName).filter(Boolean).join(" / "),
                lineCount: String((inv.lines ?? []).length),
                amount: fmtAmount(inv.totalAmount),
                rate: fmtRate(inv.lines?.[0]?.taxRate),
                tax: fmtAmount(inv.totalTax),
                total: fmtAmount(inv.totalWithTax),
                source: inv.source,
                ops: <LinkAction onClick={() => void postNow([inv.id ?? ""])} title="恢复正常入账">恢复正常入账</LinkAction>,
            }) as Row,
    );
    // 合计行固定在最后一行，没有暂不入账发票时也照常显示 0.00。
    rows.push({
        goods: "合计",
        amount: fmtAmount(data.summary?.totalAmount, true),
        tax: fmtAmount(data.summary?.totalTax, true),
        __style: { background: "var(--table-zebra-bg)", fontWeight: 700, color: "var(--foreground)" },
    } as Row);
    return (
        <>
            <PageHeader
                tabs={<SubTabs tabs={["进项发票", "商品明细", "暂不入账发票"]} active={2} onChange={onTab} />}
            />
            <Page>
            <WipNotice text="「恢复正常入账」把发票退回正常入账流程，恢复后需回到销项 / 进项发票页勾选并生成凭证。" />
            <ToolRow
                left={
                    <PeriodStepper
                        text={`${period.year}年${period.month}月`}
                        onPrev={() => onStep(-1)}
                        onNext={() => onStep(1)}
                        value={period}
                        onPick={pickToStep(period, onStep)}
                    />
                }
                right={
                    <>
                        <CheckBox label="显示所有信息" checked={showAll} onChange={setShowAll} />
                        <ExportBtn title="导出当前期间的暂不入账发票" onClick={() => void exportPending()}>导出</ExportBtn>
                        <Dropdown
                            trigger={["click"]}
                            menu={{
                                items: [{ key: "delete", label: "批量删除" }],
                                onClick: () => void deletePending(),
                            }}
                        >
                            <Btn dropdown disabled={busy} title="批量删除勾选的暂不入账发票">批量操作</Btn>
                        </Dropdown>
                        <Btn variant="primary" disabled={busy} title="把勾选的暂不入账发票恢复正常入账" onClick={() => void postNow([...selected])}>恢复正常入账</Btn>
                        <RefreshIcon onClick={() => void data.reload()} />
                    </>
                }
            />
            <div className="flex-1 px-4">
                {error2(data.error)}
                {data.loading && <div className="px-3 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                {data.invoices.length > 0 && (
                    <div className="mb-3 flex flex-wrap items-center gap-x-8 gap-y-2 rounded-lg bg-(--table-zebra-bg) px-4 py-2.5 text-[13px]">
                        <span className="text-(--muted-foreground)">
                            暂不入账 <span className="ml-1 font-medium tabular-nums text-(--foreground)">{data.invoices.length}</span> 张
                        </span>
                        <span className="text-(--muted-foreground)">
                            价税合计 <span className="ml-1 text-[14px] font-semibold tabular-nums text-(--foreground)">¥{fmtAmount(data.summary?.totalWithTax, true)}</span>
                        </span>
                        {selected.size > 0 && (
                            <span className="ml-auto text-[12.5px] text-(--brand)">已选 {selected.size} 张</span>
                        )}
                    </div>
                )}
                <Table cols={cols} rows={rows} empty={<EmptyTip />} />
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
        </>
    );
}

/** 收票宝落地页：，只放介绍与授权入口；授权依赖微信小程序服务。 */
export function Spb() {
    const [authOpen, setAuthOpen] = useState(false);
    return (
        <Page>
            <div className="flex flex-1 flex-col items-center px-4 pt-10">
                <div className="text-[16px] text-(--muted-foreground)">帮您智能收取票据，一键提交财务，解放双手之神器</div>
                <div className="mt-8">
                    <Button type="primary" size="large" onClick={() => setAuthOpen(true)}>
                        立即授权
                    </Button>
                </div>
                <div className="mt-10 flex w-[900px] max-w-full items-center gap-8 rounded-2xl bg-(--table-zebra-bg) p-8">
                    <div className="flex-1">
                        <div className="text-[15px] font-bold text-(--foreground)">收票宝亮点：</div>
                        <div className="mt-4 flex flex-col gap-3 text-[13px] text-(--foreground)">
                            {["多方案采集，自动核验", "一键交票，告别粘贴", "关联凭证，高效利用", "智能归档，无忧存储"].map((t) => (
                                <span key={t} className="flex items-center gap-2">
                                    <span className="flex h-3.5 w-3.5 items-center justify-center rounded-md bg-(--success) text-[10px] text-white">✓</span>
                                    {t}
                                </span>
                            ))}
                        </div>
                    </div>
                    <div className="flex gap-4">
                        <PhoneMock title="收票宝" rows={["差旅费 · 电子发票", "餐饮 · 增值税专票", "打车 · 电子普通发票"]} />
                        <PhoneMock title="待审批" rows={["张伟提交的报销单", "李娜提交的发票", "王强提交的差旅单"]} />
                    </div>
                </div>
            </div>
            <Modal
                open={authOpen}
                title="收票宝授权"
                okText="知道了"
                cancelButtonProps={{ style: { display: "none" } }}
                onOk={() => setAuthOpen(false)}
                onCancel={() => setAuthOpen(false)}
            >
                <div className="text-[13px] leading-6 text-(--foreground)">
                    收票宝通过微信小程序收票，需要先在小程序内完成企业绑定后才能授权到本账套。
                    <br />
                    当前环境未接入微信小程序服务，暂时无法生成授权小程序码。
                </div>
            </Modal>
        </Page>
    );
}

/** 手机样机：展示收票宝小程序的样子（纯静态示意）。 */
function PhoneMock({ title, rows }: { title: string; rows: string[] }) {
    return (
        <div className="h-[200px] w-[104px] overflow-hidden rounded-[14px] border-4 border-(--border) bg-(--card)">
            <div className="rounded bg-(--success) px-2 py-1 text-center text-[10px] text-white">{title}</div>
            <div className="flex flex-col gap-1.5 p-1.5">
                {rows.map((r) => (
                    <div key={r} className="rounded bg-(--muted) p-1 text-[8px] leading-3 text-(--muted-foreground)">
                        {r}
                    </div>
                ))}
            </div>
        </div>
    );
}

/** 银企互联落地页（建设中：银行页签可切换，表单为示意，不接后端）。 */
const BANK_TABS = ["工商银行", "中国银行", "招商银行", "邮储银行", "交通银行", "中信银行", "浦发银行", "微众银行", "平安银行", "光大银行", "民生银行", "广发银行"];

export function BankLink() {
    const [bank, setBank] = useState(1);
    const [manualOpen, setManualOpen] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    return (
        <>
            <PageHeader tabs={<SubTabs tabs={BANK_TABS} active={bank} onChange={setBank} />} />
            <Page>
            <WipNotice text="银企互联需对接银行直连服务，后端尚未提供端点，本页为签约流程示意（建设中），表单内容不会提交。" />
            <div
                className="mx-auto my-6 w-[1220px] rounded-2xl border border-(--border) bg-(--card) p-8"
                style={{ maxWidth: "calc(100% - 32px)" }}
            >
                <div className="flex justify-end">
                    <button
                        type="button"
                        onClick={() => setManualOpen(true)}
                        className="flex cursor-pointer items-center gap-1 text-[13px] text-(--brand) hover:underline"
                    >
                        <span className="flex h-5 w-5 items-center justify-center rounded-full bg-(--brand-fill) text-[11px] text-white">?</span>
                        点此查看操作手册
                    </button>
                </div>
                <div className="mt-4 flex flex-wrap gap-10">
                    <div className="flex flex-1 flex-col gap-5">
                        <div className="flex items-center">
                            <span className="w-[170px] text-right text-[13px] text-(--foreground)"><span className="text-(--danger)">*</span> 公司名称：</span>
                            <FakeInput className={FORM_CONTROL_W} />
                        </div>
                        <div className="flex items-center">
                            <span className="w-[170px] text-right text-[13px] text-(--foreground)"><span className="text-(--danger)">*</span> 统一社会信用代码：</span>
                            <FakeInput className={FORM_CONTROL_W} />
                        </div>
                        <div className="flex items-center">
                            <span className="w-[170px] text-right text-[13px] text-(--foreground)"><span className="text-(--danger)">*</span> 银行账户：</span>
                            <FakeSelect text="" className={FORM_CONTROL_W} />
                        </div>
                        <div className="flex items-center">
                            <span className="w-[170px] text-right text-[13px] text-(--foreground)"><span className="text-(--danger)">*</span> 银行账号：</span>
                            <FakeInput className={FORM_CONTROL_W} />
                        </div>
                        <div className="flex items-center">
                            <span className="w-[170px] text-right text-[13px] text-(--foreground)">企业客户号：</span>
                            <span className={`${FORM_CONTROL_W} inline-flex h-8 items-center rounded-lg border border-(--border) px-2.5 text-[13px] text-(--muted-foreground)`}>
                                若集团账号签约，请输入企业客户号
                            </span>
                            <HelpTip
                                className="ml-1"
                                title="集团客户与银行统一签约时，由银行分配的企业客户号；单独签约的企业无需填写。"
                            />
                        </div>
                    </div>
                    <div className="w-[370px] max-w-full shrink-0 self-start rounded-xl bg-(--table-zebra-bg) p-5 text-[13px] leading-6">
                        <div className="font-medium text-(--danger)">提示：</div>
                        <div className="text-(--foreground)">1、请确认公司名称和统一社会信用代码</div>
                        <div className="text-(--foreground)">2、选择对应的银行账户，并确认银行账号和名称正确</div>
                        <div className="text-(--foreground)">3、在电脑上插入“{BANK_TABS[bank]}飞盾”</div>
                        <div className="text-(--foreground)">4、点击立即授权</div>
                    </div>
                </div>
                <div className="mt-8 flex justify-center">
                    <WipBtn title="银企互联建设中，后端未提供授权端点">立即授权</WipBtn>
                </div>
                <div className="mt-5 text-center text-[13px] text-(--muted-foreground)">
                    如有疑问，请{" "}
                    <button
                        type="button"
                        onClick={() => setToast("在线客服服务时间：周一至周日 8:30-12:00、13:30-20:30。当前版本暂未接入在线会话，请通过服务商渠道联系客服。")}
                        className="cursor-pointer text-(--brand) hover:underline"
                    >
                        咨询客服
                    </button>{" "}
                    ，咨询时间：周一至周日 8:30-12:00,13:30-20:30
                </div>
            </div>
            <div
                className="mx-auto mb-8 mt-8 flex h-[85px] w-[990px] items-center justify-between rounded-2xl bg-(--brand-soft) px-10"
                style={{ maxWidth: "calc(100% - 32px)" }}
            >
                <span className="text-[20px] font-bold">
                    <span className="text-(--foreground)">云财与各大银行 </span>
                    <span className="text-(--brand)">携手研发</span>
                </span>
                <span className="text-[13px] text-(--muted-foreground)">实时同步对账单，自动生成凭证，银行级加密，安全可靠</span>
                <span className="text-[26px]">🏦</span>
            </div>
            {manualOpen && (
                <Dialog
                    title="银企互联操作手册"
                    width={560}
                    onClose={() => setManualOpen(false)}
                    footer={
                        <Btn variant="primary" onClick={() => setManualOpen(false)}>
                            我知道了
                        </Btn>
                    }
                >
                    <ol className="m-0 flex list-decimal flex-col gap-2 pl-5 text-[13px] leading-6 text-(--foreground)">
                        <li>在上方选择要签约的银行页签，填写公司名称、统一社会信用代码、银行账户与银行账号。</li>
                        <li>集团客户与银行统一签约时，填写银行分配的企业客户号；单独签约的企业无需填写。</li>
                        <li>在电脑上插入对应银行的「飞盾」（U 盾）并安装驱动，点击「立即授权」按银行提示完成签约。</li>
                        <li>授权成功后，系统可按日同步该账户的对账单并批量生成凭证；当前版本尚未接入银行直连，页面仅演示签约流程。</li>
                    </ol>
                    <div className="mt-4 rounded-lg bg-(--table-zebra-bg) px-3 py-2 text-[12px] leading-5 text-(--muted-foreground)">
                        授权前请确认银行账户与账号、账户名称一致；换账户或换银行需要重新授权。客服服务时间：周一至周日
                        8:30-12:00、13:30-20:30。
                    </div>
                </Dialog>
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
        </>
    );
}
