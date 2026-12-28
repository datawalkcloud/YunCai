/**
 * 资产模块页面。
 * 资产列表、变更记录、月度折旧与凭证设置。
 * 折旧摊销明细表、资产汇总表（部门/类别双页签）、资产类别设置、资产核对总账，
 * 以及折旧凭证 / 变更凭证生成、资产导入导出与批量操作。
 * 视觉遵循全站云财蓝：主色 #273cf3、直角卡片、白卡 + slate 灰阶文字。
 */
import { useCallback, useEffect, useRef, useState } from "react";
import { Link, matchPath, useLocation, useNavigate, useSearchParams } from "react-router";
import { fromUrlId, setPath } from "@/accountSets/url-id";
import { faV2Api } from "@/api/fixed-assets-v2";
import { usePermissions } from "@/accountSets/PermissionsContext";
import { AssetOpening, AssetWorkbench } from "./assets-v2";
import { DatePicker, Dropdown, Form, Input, InputNumber, Table as AntTable, Select as AntSelect } from "antd";
import { ChevronDownIcon } from "tdesign-icons-react";
import dayjs from "dayjs";

import { HelpTip } from "@/components/page/help-tip";
import { ImportDialog } from "@/components/import-dialog";
import { ICON_STYLE, FORM_CONTROL_W, FORM_LABEL_W } from "@/components/page/styles";

import {
    Btn,
    ExportBtn,
    PrintBtn,
    CheckBox,
    Dialog,
    EmptyTip,
    HintBox,
    Page,
    Pager,
    PeriodStepper,
    RefreshIcon,
    Select,
    StateBar,
    Table,
    TextInput,
    Toast,
    ToolRow,
} from "./components/ui";
import type { Col, Row } from "./components/ui";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import type { AccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { usePeriodStepper } from "./components/usePeriodStepper";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { printPdf } from "@/lib/print-pdf";
import { fmtAmount } from "@/lib/format";
import {
    AccountsApi,
    FixedAssetsApi,
    type AccountDto,
    type AssetChangeLedgerRowDto,
    type AssetInventoryDto,
    type AssetInventoryLineDto,
    type ChangeVoucherPreviewDto,
    type DepreciationSummaryRowDto,
    type DepreciationVoucherInfoDto,
    type FixedAssetCategoryDto,
    type FixedAssetChangeDto,
    type FixedAssetCheckRowDto,
    type FixedAssetDto,
    type FixedAssetImportResultDto,
    type FixedAssetVoucherSettingDto,
    type DepreciationLedgerRowDto,
    type FixedAssetSummaryRowDto,
} from "@/apis-gen";

/** 折旧方法枚举值 → 名称（与后端 DepreciationMethod 对齐）。 */
const METHOD_LABELS: Record<number, string> = { 1: "平均年限法", 2: "工作量法", 3: "双倍余额递减法", 4: "年数总和法" };
/** 盘点实盘结果枚举值 → 名称（与后端 InventoryResult 对齐）。 */
const INV_RESULT_LABELS: Record<number, string> = { 1: "未盘", 2: "正常", 3: "盘亏", 4: "盘盈" };

/** 期间对象 → 「2026年10月」。 */
function periodLabel(p: AccountingPeriod): string {
    return `${p.year}年${p.month}月`;
}

/** 日期（Date 或字符串）→ yyyy-MM-dd。 */
function toDateInput(d: Date | string | null | undefined): string {
    return d ? new Date(d).toISOString().substring(0, 10) : "";
}

/** 资产属性展示文本 → 枚举。 */
const attrOf = (t?: string | null) => (t === "无形资产" ? 2 : t === "长期待摊费用" ? 3 : 1);

/** 资产模块接口前缀。 */
const assetBase = (accountSetId: string) => `/api/accountsets/${accountSetId}/fixedassets`;

/**
 * 打印资产表格：后端渲染 PDF 并在新窗口预览，前端只拼路径。
 * 失败时把可展示的中文文案交给页面的 toast（与导出按钮同样的提示位置）。
 */
async function printAssetSheet(
    token: string | null | undefined,
    accountSetId: string,
    path: string,
    setToast: (text: string) => void,
) {
    if (!token || !accountSetId) {
        return;
    }
    try {
        await printPdf(`${assetBase(accountSetId)}${path}`, token);
    } catch (e) {
        setToast(e instanceof Error ? e.message : "生成打印稿失败，请重试。");
    }
}

/** 二进制下载（xlsx）：fetch + blob + a[download]，返回错误文案（成功返回 null）。 */
async function downloadBlob(url: string, token: string, fallbackName: string): Promise<string | null> {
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

/** 上传 .xlsx 到导入端点，返回解析后的结果或错误文案。 */
async function uploadFile<T>(url: string, token: string, file: File): Promise<{ data?: T; error?: string }> {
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

/** 确认对话框（删除/清理）。 */
function ConfirmDialog({
    title,
    text,
    confirmText = "确定",
    busy,
    onClose,
    onConfirm,
}: {
    title: string;
    text: string;
    confirmText?: string;
    busy?: boolean;
    onClose: () => void;
    onConfirm: () => void;
}) {
    return (
        <Dialog
            title={title}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={onConfirm}>
                        {confirmText}
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="text-center text-[13px] leading-6 text-(--foreground)">{text}</div>
        </Dialog>
    );
}

/** 导入结果弹窗：成功条数 + 失败明细。 */
function ImportResultDialog({
    result,
    onClose,
}: {
    result: FixedAssetImportResultDto;
    onClose: () => void;
}) {
    const failures = result.failures ?? [];
    return (
        <Dialog
            title="导入结果"
            onClose={onClose}
            footer={
                <div className="flex justify-center">
                    <Btn variant="primary" onClick={onClose}>
                        知道了
                    </Btn>
                </div>
            }
        >
            <div className="px-1 text-[13px] leading-6 text-(--foreground)">
                <div>
                    新增 <b className="text-(--brand)">{result.imported ?? 0}</b> 条，更新{" "}
                    <b className="text-(--brand)">{result.updated ?? 0}</b> 条，失败{" "}
                    <b className={failures.length ? "text-(--danger)" : ""}>{failures.length}</b> 条。
                </div>
                {failures.length > 0 && (
                    // 纵向交给外层 max-h 滚动，横向交给 antd（scroll.x）；overflow-y-auto + overflow-x-hidden
                    // 避免外层 overflow-auto 把 overflow-x 也算成 auto，凭空多出一条横向滚动条。
                    <div className="mt-2 max-h-[240px] overflow-y-auto overflow-x-hidden rounded-lg border border-(--border)">
                        <AntTable
                            pagination={false}
                            scroll={{ x: "max-content" }}
                            columns={[
                                { title: "行号", dataIndex: "row", key: "row", width: 70, render: (v) => <span className="text-(--foreground)">{v}</span> },
                                { title: "失败原因", dataIndex: "reason", key: "reason", render: (v) => <span className="text-(--foreground)">{v}</span> },
                            ]}
                            dataSource={failures.map((f, i) => ({ key: i, row: f.row, reason: f.reason }))}
                        />
                    </div>
                )}
            </div>
        </Dialog>
    );
}

/** 账套上下文。 */
function useAccountContext() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    return { accountSetId, token };
}

/** 固定资产数据 Hook（类别不随期间；卡片传 period 时按该期间回算折旧，不传取当前口径）。 */
function useFixedAssetData(period?: number) {
    const { accountSetId, token } = useAccountContext();
    const [categories, setCategories] = useState<FixedAssetCategoryDto[]>([]);
    const [assets, setAssets] = useState<FixedAssetDto[]>([]);
    const [initialAssets, setInitialAssets] = useState<FixedAssetDto[]>([]);
    const [check, setCheck] = useState<FixedAssetCheckRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [loadedScope, setLoadedScope] = useState<{ accountSetId: string; period?: number; token: string | null }>();
    const requestSequence = useRef(0);
    const [error, setError] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        const request = ++requestSequence.current;
        setLoading(true);
        const api = new FixedAssetsApi(apiConfig(token));
        try {
            const [cats, cards, initials, chk] = await Promise.all([
                api.accountsetsAccountSetIdFixedassetsCategoriesGet({ accountSetId }),
                api.accountsetsAccountSetIdFixedassetsAssetsGet({ accountSetId, period }),
                api.accountsetsAccountSetIdFixedassetsInitialAssetsGet({ accountSetId, period }),
                api.accountsetsAccountSetIdFixedassetsCheckGet({ accountSetId }),
            ]);
            if (request !== requestSequence.current) return;
            setCategories(cats ?? []);
            setAssets(cards ?? []);
            setInitialAssets(initials ?? []);
            setCheck(chk ?? []);
            setLoadedScope({ accountSetId, period, token });
            setError(null);
        } catch (err) {
            const message = await apiErrorMessage(err, "加载资产数据失败。");
            if (request === requestSequence.current) setError(message);
        } finally {
            if (request === requestSequence.current) setLoading(false);
        }
    }, [accountSetId, token, period]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const loaded = loadedScope?.accountSetId === accountSetId && loadedScope.period === period && loadedScope.token === token;
    return { categories, assets, initialAssets, check, loading, loaded, error, reload };
}

/** 末级会计科目（凭证科目下拉共用）。 */
function useLeafAccounts() {
    const { token, accountSetId } = useAccountContext();
    const [accounts, setAccounts] = useState<AccountDto[]>([]);
    useEffect(() => {
        if (!token || !accountSetId) {
            return;
        }
        new AccountsApi(apiConfig(token))
            .accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true })
            .then((list) => setAccounts(list ?? []))
            .catch(() => setAccounts([]));
    }, [token, accountSetId]);
    return accounts;
}

/* ---------- 折旧 / 摊销凭证科目设置 ---------- */

function AssetVoucherSettingDialog({ onClose }: { onClose: () => void }) {
    const { token, accountSetId } = useAccountContext();
    const accounts = useLeafAccounts();
    const [setting, setSetting] = useState<FixedAssetVoucherSettingDto | null>(null);
    const [form, setForm] = useState({
        depreciationExpenseAccountId: "",
        depreciationAccountId: "",
        amortizationExpenseAccountId: "",
        amortizationAccountId: "",
        disposalAccountId: "",
        depreciationAssistDimension: 0,
    });
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        if (!token || !accountSetId) {
            return;
        }
        new FixedAssetsApi(apiConfig(token))
            .accountsetsAccountSetIdFixedassetsVoucherSettingGet({ accountSetId })
            .then((dto) => {
                setSetting(dto);
                setForm({
                    depreciationExpenseAccountId: dto.depreciationExpenseAccountId ?? "",
                    depreciationAccountId: dto.depreciationAccountId ?? "",
                    amortizationExpenseAccountId: dto.amortizationExpenseAccountId ?? "",
                    amortizationAccountId: dto.amortizationAccountId ?? "",
                    disposalAccountId: dto.disposalAccountId ?? "",
                    depreciationAssistDimension: dto.depreciationAssistDimension ?? 0,
                });
            })
            .catch(async (e) => setToast(await apiErrorMessage(e, "加载凭证设置失败")));
    }, [token, accountSetId]);

    const save = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsVoucherSettingPut({
                accountSetId,
                saveFixedAssetVoucherSettingRequest: {
                    depreciationExpenseAccountId: form.depreciationExpenseAccountId || null,
                    depreciationAccountId: form.depreciationAccountId || null,
                    amortizationExpenseAccountId: form.amortizationExpenseAccountId || null,
                    amortizationAccountId: form.amortizationAccountId || null,
                    disposalAccountId: form.disposalAccountId || null,
                    depreciationAssistDimension: form.depreciationAssistDimension,
                },
            });
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "保存失败"));
        } finally {
            setBusy(false);
        }
    };

    const accountOptions = [
        { value: "", label: "（留空自动识别）" },
        ...accounts.map((a) => ({ value: a.id ?? "", label: `${a.code ?? ""} ${a.name ?? ""}` })),
    ];
    const accountKeys = {
        depreciationExpenseAccountId: "",
        depreciationAccountId: "",
        amortizationExpenseAccountId: "",
        amortizationAccountId: "",
        disposalAccountId: "",
    } as const;
    type AccountKey = keyof typeof accountKeys;
    const rows: Array<[string, AccountKey, string?]> = [
        ["折旧费用科目：", "depreciationExpenseAccountId", setting?.depreciationExpenseAccountText ?? undefined],
        ["累计折旧科目：", "depreciationAccountId", setting?.depreciationAccountText ?? undefined],
        ["摊销费用科目：", "amortizationExpenseAccountId", setting?.amortizationExpenseAccountText ?? undefined],
        ["累计摊销科目：", "amortizationAccountId", setting?.amortizationAccountText ?? undefined],
        ["固定资产清理科目：", "disposalAccountId", setting?.disposalAccountText ?? undefined],
    ];
    return (
        <Dialog
            title="折旧 / 摊销凭证设置"
            width={560}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void save()}>
                        保存
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                <div className="rounded-lg bg-(--brand-soft) px-3 py-2 text-[12.5px] leading-5 text-(--brand)">
                    留空的项由系统按科目编码自动识别（1602 累计折旧 / 1702 累计摊销 / 6602 折旧摊销费用 / 1606 固定资产清理）。
                </div>
                {rows.map(([label, key, autoText]) => (
                    <label key={String(key)} className="flex flex-col gap-1">
                        <span className="flex items-center gap-3">
                            <span className="w-[130px] shrink-0 text-right">{label}</span>
                            <Select
                                className={FORM_CONTROL_W}
                                value={form[key] as string}
                                onChange={(v) => setForm({ ...form, [key]: v })}
                                options={accountOptions}
                            />
                        </span>
                        {!form[key] && autoText && (
                            <span className="pl-[142px] text-[12.5px] text-(--muted-foreground)">自动：{autoText}</span>
                        )}
                    </label>
                ))}
                <label className="flex flex-col gap-1">
                    <span className="flex items-center gap-3">
                        <span className="w-[130px] shrink-0 text-right">折旧归集维度：</span>
                        <Select
                            className={FORM_CONTROL_W}
                            value={String(form.depreciationAssistDimension)}
                            onChange={(v) => setForm({ ...form, depreciationAssistDimension: Number(v) })}
                            options={[
                                { value: "0", label: "不按部门 / 项目" },
                                { value: "4", label: "按部门辅助核算" },
                                { value: "5", label: "按项目辅助核算" },
                            ]}
                        />
                    </span>
                    <span className="pl-[142px] text-[12.5px] text-(--muted-foreground)">
                        选择后，折旧凭证借方按卡片所属部门 / 项目的辅助核算档案拆分明细行（费用科目需已挂对应辅助核算）。
                    </span>
                </label>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

/* ---------- 变更记录生成凭证 ---------- */

interface ChangeEntryRow {
    summary: string;
    accountId: string;
    debit: string;
    credit: string;
}

function ChangeVoucherDialog({
    change,
    onClose,
    onSaved,
}: {
    change: FixedAssetChangeDto;
    onClose: () => void;
    onSaved: () => void;
}) {
    const { token, accountSetId } = useAccountContext();
    const accounts = useLeafAccounts();
    const [preview, setPreview] = useState<ChangeVoucherPreviewDto | null>(null);
    const [rows, setRows] = useState<ChangeEntryRow[]>([]);
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);

    useEffect(() => {
        if (!token || !accountSetId || !change.id) {
            return;
        }
        new FixedAssetsApi(apiConfig(token))
            .accountsetsAccountSetIdFixedassetsChangesIdVoucherPreviewGet({ accountSetId, id: change.id })
            .then((dto) => {
                setPreview(dto);
                setRows(
                    (dto.entries ?? []).map((e) => ({
                        summary: e.summary ?? `${change.kindText ?? ""}`,
                        accountId: e.accountId ?? "",
                        debit: e.debit ? String(e.debit) : "",
                        credit: e.credit ? String(e.credit) : "",
                    })),
                );
            })
            .catch(async (e) => setToast(await apiErrorMessage(e, "加载建议分录失败")));
    }, [token, accountSetId, change.id, change.kindText]);

    const accountOptions = [
        { value: "", label: "（请选择科目）" },
        ...accounts.map((a) => ({ value: a.id ?? "", label: `${a.code ?? ""} ${a.name ?? ""}` })),
    ];
    const debitTotal = rows.reduce((s, r) => s + (Number(r.debit) || 0), 0);
    const creditTotal = rows.reduce((s, r) => s + (Number(r.credit) || 0), 0);

    const submit = async () => {
        if (!token || !accountSetId || !change.id || busy) {
            return;
        }
        if (rows.some((r) => !r.accountId)) {
            setToast("请为每一条分录选择会计科目");
            return;
        }
        if (Math.abs(debitTotal - creditTotal) > 0.005) {
            setToast("借贷不平衡，请检查金额");
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsChangesIdVoucherPost({
                accountSetId,
                id: change.id,
                generateChangeVoucherRequest: {
                    entries: rows.map((r) => ({
                        summary: r.summary,
                        accountId: r.accountId,
                        debit: Number(r.debit) || 0,
                        credit: Number(r.credit) || 0,
                    })),
                },
            });
            onSaved();
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "生成凭证失败"));
        } finally {
            setBusy(false);
        }
    };

    const setRow = (i: number, patch: Partial<ChangeEntryRow>) =>
        setRows((prev) => prev.map((r, j) => (j === i ? { ...r, ...patch } : r)));

    return (
        <Dialog
            title={`生成凭证 · ${change.kindText ?? ""} · ${change.assetCode ?? ""} ${change.assetName ?? ""}`}
            width={720}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void submit()}>
                        生成凭证
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-2 px-1 text-[13px] text-(--foreground)">
                {preview?.hint && <HintBox>{preview.hint}</HintBox>}
                <AntTable<ChangeEntryRow & { __i: number }>
                    pagination={false}
                    rowKey={(_, i) => String(i)}
                    columns={[
                        {
                            title: "摘要",
                            dataIndex: "summary",
                            key: "summary",
                            render: (_, r) => (
                                <TextInput value={r.summary} onChange={(v) => setRow(r.__i, { summary: v })} />
                            ),
                        },
                        {
                            title: "会计科目",
                            dataIndex: "accountId",
                            key: "accountId",
                            render: (_, r) => (
                                <Select
                                    className="w-full"
                                    value={r.accountId}
                                    onChange={(v) => setRow(r.__i, { accountId: v })}
                                    options={accountOptions}
                                />
                            ),
                        },
                        {
                            title: "借方金额",
                            dataIndex: "debit",
                            key: "debit",
                            width: 120,
                            align: "right",
                            render: (_, r) => (
                                <TextInput
                                    className="text-right"
                                    value={r.debit}
                                    onChange={(v) => setRow(r.__i, { debit: v.replace(/[^\d.]/g, ""), credit: "" })}
                                />
                            ),
                        },
                        {
                            title: "贷方金额",
                            dataIndex: "credit",
                            key: "credit",
                            width: 120,
                            align: "right",
                            render: (_, r) => (
                                <TextInput
                                    className="text-right"
                                    value={r.credit}
                                    onChange={(v) => setRow(r.__i, { credit: v.replace(/[^\d.]/g, ""), debit: "" })}
                                />
                            ),
                        },
                    ]}
                    dataSource={rows.map((r, i) => ({ ...r, __i: i }))}
                />
                <div className="flex justify-end gap-6 pr-1 text-[12.5px] text-(--muted-foreground)">
                    <span>借方合计：{debitTotal.toFixed(2)}</span>
                    <span>贷方合计：{creditTotal.toFixed(2)}</span>
                </div>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

/* ---------- 复制资产 ---------- */

function CopyAssetDialog({
    assets,
    preset,
    onClose,
    onSaved,
}: {
    assets: FixedAssetDto[];
    preset: FixedAssetDto | null;
    onClose: () => void;
    onSaved: () => void;
}) {
    const { token, accountSetId } = useAccountContext();
    const [sourceId, setSourceId] = useState(preset?.id ?? assets[0]?.id ?? "");
    const [form, setForm] = useState({ code: "", name: "" });
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    const source = assets.find((a) => a.id === sourceId);

    useEffect(() => {
        setForm({ code: "", name: source?.name ?? "" });
    }, [sourceId, source?.name]);

    const submit = async () => {
        if (!token || !accountSetId || !sourceId || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsAssetsIdCopyPost({
                accountSetId,
                id: sourceId,
                copyFixedAssetRequest: { code: form.code.trim() || null, name: form.name.trim() || null },
            });
            onSaved();
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "复制资产失败"));
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title="复制资产"
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void submit()}>
                        保存
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-3 px-1 text-[13px] text-(--foreground)">
                <label className="flex items-center gap-3">
                    <span className={`${FORM_LABEL_W} text-right`}>原资产：</span>
                    <Select
                        className={FORM_CONTROL_W}
                        value={sourceId}
                        onChange={setSourceId}
                        options={assets.map((a) => ({ value: a.id ?? "", label: `${a.code ?? ""} ${a.name ?? ""}` }))}
                    />
                </label>
                <label className="flex items-center gap-3">
                    <span className={`${FORM_LABEL_W} text-right`}>新资产编号：</span>
                    <TextInput
                        className={FORM_CONTROL_W}
                        value={form.code}
                        onChange={(v) => setForm({ ...form, code: v })}
                        placeholder="留空自动追加序号"
                    />
                </label>
                <label className="flex items-center gap-3">
                    <span className={`${FORM_LABEL_W} text-right`}>新资产名称：</span>
                    <TextInput className={FORM_CONTROL_W} value={form.name} onChange={(v) => setForm({ ...form, name: v })} />
                </label>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

/* ---------- 资产管理（四页签） ---------- */

const ASSET_MANAGE_TABS = [
    { value: "opening", label: "资产初始化" },
    { value: 1, label: "资产列表" },
    { value: 2, label: "资产变更" },
    { value: 3, label: "折旧与凭证" },
] as const;

/** 只调整卡片口径与实物归属、后端拒绝生成凭证的变动类型；这些行不给「生成凭证」入口。 */
const NO_VOUCHER_KINDS = new Set([
    "部门调拨",
    "存放地点调拨",
    "使用人变更",
    "使用年限变更",
    "折旧方法变更",
    "停用",
    "启用",
    "工作量调整",
    "卡片要素调整",
]);

/** 变更记录列定义。 */
const CHANGE_COLS: Col[] = [
    { key: "kind", title: "变动单类别", width: "130px" },
    { key: "code", title: "资产编号", width: "120px" },
    { key: "name", title: "资产名称", width: "160px" },
    { key: "before", title: "变动前内容", width: "140px" },
    { key: "after", title: "变动后内容", width: "140px" },
    { key: "period", title: "变动期间", width: "120px" },
    { key: "ops", title: "关联凭证", width: "150px" },
];

function AssetOpeningPrompt({ accountSetId, token, canEditAccounts }: {
    accountSetId: string;
    token: string;
    canEditAccounts: boolean;
}) {
    const { pathname } = useLocation();
    const navigate = useNavigate();
    const active = fromUrlId(matchPath("/:accountSetId/assets/manage", pathname)?.params.accountSetId) === accountSetId;
    const sessionKey = `kuaiji.assets.openingPrompt.${accountSetId}`;
    const [dismissed, setDismissed] = useState(false);
    const [opening, setOpening] = useState<{ startPeriod: number; canWriteGl: boolean }>();

    useEffect(() => {
        if (!active || dismissed) return;
        try {
            if (sessionStorage.getItem(sessionKey)) return;
        } catch {
            // 无会话存储时，在本次页面打开期间记住关闭状态。
        }

        const controller = new AbortController();
        void faV2Api(token).accountsetsAccountSetIdFixedassetsV2OpeningsPreviewGet(
            { accountSetId }, { signal: controller.signal },
        ).then((preview) => {
            if (!controller.signal.aborted && !preview.confirmed && !preview.batchId) setOpening(preview);
        }).catch(() => {
            // 取数失败时仍可从资产列表手动打开资产期初。
        });
        return () => controller.abort();
    }, [accountSetId, active, dismissed, sessionKey, token]);

    function dismiss() {
        setDismissed(true);
        try {
            sessionStorage.setItem(sessionKey, "1");
        } catch {
            // 组件状态已经记录关闭。
        }
    }

    if (!active || dismissed || !opening) return null;
    const month = `${Math.floor(opening.startPeriod / 100)}年${opening.startPeriod % 100}月`;
    const goToGl = canEditAccounts && opening.canWriteGl;

    return (
        <Dialog title="需要录入资产期初吗？" onClose={dismiss} footer={
            <div className="flex justify-end gap-2">
                <Btn onClick={dismiss}>暂不处理</Btn>
                <Btn variant="primary" onClick={() => {
                    dismiss();
                    navigate(setPath(accountSetId, goToGl ? "/settings/opening-balances?from=asset-opening" : "/assets/manage?tab=opening"));
                }}>{goToGl ? "去设置科目期初" : "去资产初始化"}</Btn>
            </div>
        }>
            <p>如果在 {month}（资产启用月）之前已有在用资产，请承接它们的原值和累计折旧。</p>
            <p className="mt-2">{goToGl
                ? "先核对或录入科目期初余额，再返回资产初始化，导入或录入资产卡片。"
                : "进入资产初始化，按启用月核对总账余额，并导入或录入资产卡片。"}</p>
        </Dialog>
    );
}

export function AssetManage() {
    const [searchParams] = useSearchParams();
    const [tab, setTab] = useState<number | "opening">(() => searchParams.get("tab") === "opening" ? "opening" : 1);
    const { period, stepper } = usePeriodStepper();
    const data = useFixedAssetData(period.period);
    const { token, accountSetId } = useAccountContext();
    const { has } = usePermissions();
    const canOpenInitialization = has("assets.configure") && has("accounts.view");
    const availableTabs = canOpenInitialization ? ASSET_MANAGE_TABS : ASSET_MANAGE_TABS.slice(1);
    const tabs = availableTabs.map(({ label }) => label);
    const activeTab = Math.max(0, availableTabs.findIndex(({ value }) => value === tab));
    function changeTab(index: number) {
        const next = availableTabs[index];
        if (!next) return;
        if (tab === "opening" && next.value !== tab) void data.reload();
        setTab(next.value);
    }

    const [originCheck, setOriginCheck] = useState<{ period: number; shortfall: number | null } | null>(null);
    useEffect(() => {
        if (tab !== 3 || !token || !accountSetId) return;
        let active = true;
        setOriginCheck(null);
        new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsCheckGet({
            accountSetId, startPeriod: period.period, endPeriod: period.period,
        }).then((rows) => {
            if (!active) return;
            // 使用核对总账的固定资产原值差异，不以累计折旧或其他资产类别的差异代替。
            const start = rows.findIndex((row) => row.item === "▼ 固定资产");
            const difference = start < 0 ? undefined : rows.slice(start + 1, start + 4).find((row) => row.isDiff);
            setOriginCheck({ period: period.period, shortfall: difference ? Math.max(0, -(difference.balance ?? 0)) : null });
        }).catch(() => {
            if (active) setOriginCheck({ period: period.period, shortfall: null });
        });
        return () => { active = false; };
    }, [tab, token, accountSetId, period.period]);

    const [initDialog, setInitDialog] = useState(false);
    const [showAdd, setShowAdd] = useState(false);
    const [addInitial, setAddInitial] = useState(false);
    const [addForm] = Form.useForm();
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    /** 显示所有信息：把部门、累计折旧、状态、清理日期等完整字段一并展开。 */
    const [showAll, setShowAll] = useState(false);

    // 勾选 / 批量 / 导入导出 / 复制 / 凭证设置
    const [selected, setSelected] = useState<Set<string>>(new Set());
    const [importOpen, setImportOpen] = useState(false);
    const [importResult, setImportResult] = useState<FixedAssetImportResultDto | null>(null);
    const [copyOpen, setCopyOpen] = useState<{ preset: FixedAssetDto | null } | null>(null);
    const [voucherSettingOpen, setVoucherSettingOpen] = useState(false);
    const [bulkClearOpen, setBulkClearOpen] = useState(false);
    const [bulkDeleteOpen, setBulkDeleteOpen] = useState(false);
    const [changeVoucher, setChangeVoucher] = useState<FixedAssetChangeDto | null>(null);

    // 折旧凭证状态（tab3）。
    const [depVoucher, setDepVoucher] = useState<DepreciationVoucherInfoDto | null>(null);
    const loadDepVoucher = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        try {
            setDepVoucher(
                await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsDepreciationVoucherGet({
                    accountSetId,
                    period: period.period,
                }),
            );
        } catch {
            setDepVoucher(null);
        }
    }, [accountSetId, token, period.period]);

    useEffect(() => {
        if (tab === 3) {
            void loadDepVoucher();
        }
    }, [tab, loadDepVoucher]);

    // 变更记录（tab2）按需拉取。
    const [changes, setChanges] = useState<FixedAssetChangeDto[]>([]);
    const [changesLoading, setChangesLoading] = useState(false);
    const loadChanges = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setChangesLoading(true);
        try {
            setChanges(await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsChangesGet({
                accountSetId,
                startPeriod: period.period,
                endPeriod: period.period,
            }));
        } catch (e) {
            setToast(await apiErrorMessage(e, "加载变更记录失败"));
        } finally {
            setChangesLoading(false);
        }
    }, [accountSetId, token, period.period]);
    useEffect(() => {
        if (tab === 2 || tab === 3) {
            void loadChanges();
        }
    }, [tab, loadChanges]);

    // 卡片操作：清理 / 删除。
    const [clearing, setClearing] = useState<FixedAssetDto | null>(null);
    const [deleting, setDeleting] = useState<FixedAssetDto | null>(null);

    // 卡片编辑 / 变动单 / 录入工作量 / 停用启用。
    const [editingCard, setEditingCard] = useState<FixedAssetDto | null>(null);
    const [changeOrder, setChangeOrder] = useState<FixedAssetDto | null>(null);
    const [workloadRow, setWorkloadRow] = useState<FixedAssetDto | null>(null);
    const [labelBusy, setLabelBusy] = useState(false);

    const createAsset = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        const v = await addForm.validateFields().catch(() => null);
        if (!v) {
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            const num = (x: unknown): number | null => (x === "" || x === null || x === undefined ? null : Number(x));
            // 编辑期：仅期初卡片且用户实际改动了「期初累计折旧」才提交，避免历史期间回算值误触发调整。
            const initialAccum = editingCard
                ? editingCard.isInitial && Number(v.initialAccumulatedDepreciation) !== Number(editingCard.accumulatedDepreciation ?? 0)
                    ? Number(v.initialAccumulatedDepreciation)
                    : null
                : Number(v.initialAccumulatedDepreciation) || 0;
            const body = {
                saveFixedAssetRequest: {
                    name: String(v.name).trim(),
                    categoryId: v.categoryId,
                    model: String(v.model ?? "").trim() || null,
                    dept: String(v.dept ?? "").trim() || null,
                    location: String(v.location ?? "").trim() || null,
                    manager: String(v.manager ?? "").trim() || null,
                    occupant: String(v.occupant ?? "").trim() || null,
                    startDate: new Date(v.startDate.format("YYYY-MM-DD")),
                    originValue: Number(v.originValue) || 0,
                    initialAccumulatedDepreciation: initialAccum,
                    methodOverride: num(v.methodOverride),
                    monthsOverride: num(v.monthsOverride),
                    residualRateOverride: num(v.residualRateOverride),
                    totalWorkload: num(v.totalWorkload),
                    // 编辑弹窗不展示编号字段，必须原样带回，否则后端按空编号校验 400。
                    code: editingCard?.code ?? "",
                },
            };
            if (editingCard?.id) {
                await api.accountsetsAccountSetIdFixedassetsAssetsIdPut({ accountSetId, id: editingCard.id, ...body });
                setToast("资产卡片已更新。");
            } else if (addInitial) {
                await api.accountsetsAccountSetIdFixedassetsInitialAssetsPost({ accountSetId, ...body });
                setToast("期初资产卡片已增加，请核对科目期初。");
            } else {
                await api.accountsetsAccountSetIdFixedassetsAssetsPost({ accountSetId, ...body });
                setToast("资产卡片已增加，未生成取得凭证；请核对总账后按需入账。");
            }
            setShowAdd(false);
            setAddInitial(false);
            setEditingCard(null);
            addForm.resetFields();
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, editingCard ? "更新资产失败" : "增加资产失败"));
        } finally {
            setBusy(false);
        }
    };

    /** 打开编辑卡片弹窗：回填现有卡片全部可编辑字段。 */
    const openEdit = (a: FixedAssetDto) => {
        setEditingCard(a);
        setAddInitial(false);
        addForm.setFieldsValue({
            categoryId: a.categoryId ?? "",
            name: a.name ?? "",
            model: a.model ?? "",
            dept: a.dept ?? "",
            location: a.location ?? "",
            manager: a.manager ?? "",
            occupant: a.occupant ?? "",
            startDate: a.startDate ? dayjs(toDateInput(a.startDate)) : null,
            originValue: a.originValue ?? 0,
            initialAccumulatedDepreciation: a.accumulatedDepreciation ?? 0,
            methodOverride: a.method ?? null,
            monthsOverride: a.months ?? null,
            residualRateOverride: a.residualRate ?? null,
            totalWorkload: a.totalWorkload ?? null,
        });
        setShowAdd(true);
    };

    const printLabels = async () => {
        if (!token || !accountSetId || selected.size === 0 || labelBusy) {
            return;
        }
        setLabelBusy(true);
        try {
            await printPdf(`${assetBase(accountSetId)}/assets/labels/pdf`, token, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ ids: [...selected] }),
            });
        } catch (e) {
            setToast(e instanceof Error ? e.message : "打印标签失败，请重试。");
        } finally {
            setLabelBusy(false);
        }
    };

    const doClear = async () => {
        if (!token || !accountSetId || !clearing?.id || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsAssetsIdClearPost({
                accountSetId,
                id: clearing.id,
                clearAssetRequest: { clearedDate: new Date(period.endDate) },
            });
            setToast(`已清理资产「${clearing.name ?? ""}」`);
            setClearing(null);
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "资产清理失败"));
            setClearing(null);
        } finally {
            setBusy(false);
        }
    };

    const doDelete = async () => {
        if (!token || !accountSetId || !deleting?.id || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsAssetsIdDelete({ accountSetId, id: deleting.id });
            setToast("资产已删除");
            setDeleting(null);
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "删除失败"));
            setDeleting(null);
        } finally {
            setBusy(false);
        }
    };

    const depreciate = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            const result = await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsDepreciatePost({
                accountSetId,
                depreciatePeriodRequest: { period: period.period },
            });
            const skipped = result.skipped ?? [];
            setToast(
                `「${periodLabel(period)}」计提折旧 ${result.depreciatedCount ?? 0} 项` +
                    (skipped.length ? `，${skipped.length} 项跳过：${skipped[0]}` : ""),
            );
            await data.reload();
            await loadDepVoucher();
        } catch (e) {
            setToast(await apiErrorMessage(e, "计提折旧失败"));
        } finally {
            setBusy(false);
        }
    };

    const generateDepVoucher = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            const result = await api.accountsetsAccountSetIdFixedassetsDepreciationVoucherPost({
                accountSetId,
                generateDepreciationVoucherRequest: { period: period.period },
            });
            setDepVoucher(result);
            setToast(`已生成折旧凭证 ${result.voucherText ?? ""}，合计 ${(result.totalAmount ?? 0).toFixed(2)} 元`);
            await loadChanges();
        } catch (e) {
            setToast(await apiErrorMessage(e, "生成折旧凭证失败"));
        } finally {
            setBusy(false);
        }
    };

    const exportAssets = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(`${assetBase(accountSetId)}/assets/export`, token, "资产清单.xlsx");
        if (err) {
            setToast(err);
        }
    };

    const downloadTemplate = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(`${assetBase(accountSetId)}/assets/import-template`, token, "资产导入模板.xlsx");
        if (err) {
            setToast(err);
        }
    };

    const importAssets = async (file: File) => {
        if (!token || !accountSetId) {
            return;
        }
        setBusy(true);
        try {
            const { data: result, error } = await uploadFile<FixedAssetImportResultDto>(
                `${assetBase(accountSetId)}/assets/import`,
                token,
                file,
            );
            if (error || !result) {
                setToast(error ?? "导入失败");
                return;
            }
            setImportResult(result);
            await data.reload();
        } finally {
            setBusy(false);
        }
    };

    const bulkDelete = async () => {
        if (!token || !accountSetId || selected.size === 0 || busy) {
            return;
        }
        setBusy(true);
        try {
            const r = await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsAssetsBulkDeletePost({
                accountSetId,
                fixedAssetBulkIdsRequest: { ids: [...selected] },
            });
            setToast(
                `已删除 ${r.affected ?? 0} 项` +
                    (r.skipped ? `，跳过 ${r.skipped} 项${r.messages?.length ? `：${r.messages[0]}` : ""}` : ""),
            );
            setSelected(new Set());
            setBulkDeleteOpen(false);
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "批量删除失败"));
        } finally {
            setBusy(false);
        }
    };

    const bulkClear = async () => {
        if (!token || !accountSetId || selected.size === 0 || busy) {
            return;
        }
        setBusy(true);
        try {
            const r = await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsAssetsBulkClearPost({
                accountSetId,
                bulkClearAssetsRequest: { ids: [...selected], clearedDate: new Date(period.endDate) },
            });
            setToast(
                `已清理 ${r.affected ?? 0} 项` +
                    (r.skipped ? `，跳过 ${r.skipped} 项${r.messages?.length ? `：${r.messages[0]}` : ""}` : ""),
            );
            setSelected(new Set());
            setBulkClearOpen(false);
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "批量清理失败"));
        } finally {
            setBusy(false);
        }
    };

    const toggleAll = (checked: boolean) =>
        setSelected(checked ? new Set(data.assets.map((a) => a.id ?? "").filter(Boolean)) : new Set());

    const openAdd = (initial: boolean) => {
        setAddInitial(initial);
        setEditingCard(null);
        addForm.resetFields();
        setShowAdd(true);
    };

    const addAssetBtn = (initial: boolean) => (
        <Btn variant="primary" onClick={() => openAdd(initial)}>增加资产</Btn>
    );

    const importExportBtns = (
        <>
            <Btn onClick={() => setCopyOpen({ preset: null })} title="以现有卡片为模板新建一张资产">
                复制资产
            </Btn>
            <Btn onClick={() => setImportOpen(true)} title="先下载导入模板，填好后上传（按资产编号匹配）">
                导入
            </Btn>
            <ExportBtn onClick={() => void exportAssets()} title="导出资产清单（列与导入模板一致，可改完原样导回）">
                导出
            </ExportBtn>
        </>
    );

    if (tab === "opening" && canOpenInitialization) {
        return <AssetOpening tabs={tabs} activeTab={activeTab} onTabChange={changeTab} />;
    }

    /* 历史期初卡片页面保留，现行入口使用资产初始化页签。 */
    if (tab === 0)
        return (
            <Page>
                <ToolRow left={<Btn onClick={() => setTab(1)}>返回资产列表</Btn>} />
                <ToolRow
                    left={<span className="text-[13px] text-(--muted-foreground)">资产启用期间：{periodLabel(period)}</span>}
                    right={
                        <>
                            <Btn variant="primary" onClick={() => setInitDialog(true)}>
                                录入期初资产
                            </Btn>
                            <CheckBox label="显示所有信息" checked={showAll} onChange={setShowAll} />
                            {addAssetBtn(true)}
                            {importExportBtns}
                            <PrintBtn title="打印资产初始化清单（后端生成 PDF）" onClick={() => void printAssetSheet(token, accountSetId, `/initial-assets/pdf?period=${period.period}`, setToast)}>打印</PrintBtn>
                            <Btn dropdown onClick={() => setVoucherSettingOpen(true)} title="配置折旧 / 摊销 / 清理凭证科目">
                                折旧凭证设置
                            </Btn>
                            <span className="cursor-pointer" onClick={() => void data.reload()} title="刷新">
                                <RefreshIcon />
                            </span>
                        </>
                    }
                />
                <div className="flex-1 px-4">
                    <Table
                        cols={[
                            { key: "no", title: "资产编号", width: "120px" },
                            { key: "type", title: "资产类别", width: "130px" },
                            { key: "attr", title: "资产属性", width: "110px" },
                            { key: "name", title: "资产名称", width: "160px" },
                            { key: "model", title: "规格型号", width: "110px" },
                            // 与「资产列表」口径一致：存放地点、使用人默认展示。
                            { key: "location", title: "存放地点", width: "120px" },
                            { key: "occupant", title: "使用人", width: "90px" },
                            { key: "date", title: "开始使用日期", width: "130px" },
                            ...(showAll
                                ? ([
                                      { key: "dept", title: "使用部门", width: "110px" },
                                      { key: "status", title: "状态", width: "90px" },
                                  ] as Col[])
                                : []),
                            { key: "origin", title: "资产原值", align: "right" },
                            { key: "dep", title: "累计折旧", align: "right" },
                            { key: "net", title: "资产净值", align: "right" },
                            { key: "ops", title: "操作", fixed: "right", width: "110px" },
                        ]}
                        rows={data.initialAssets.map((a) => ({
                            no: a.code,
                            type: a.categoryName,
                            attr: a.attrText,
                            name: a.name,
                            model: a.model,
                            location: a.location ?? "",
                            occupant: a.occupant ?? "",
                            date: toDateInput(a.startDate),
                            dept: a.dept ?? "",
                            status: a.statusText,
                            origin: fmtAmount(a.originValue),
                            dep: fmtAmount(a.accumulatedDepreciation),
                            net: fmtAmount(a.netValue ?? (a.originValue ?? 0) - (a.accumulatedDepreciation ?? 0)),
                            ops: (
                                <span className="flex gap-x-2">
                                    <span
                                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                        onClick={() => openEdit(a)}
                                    >
                                        编辑
                                    </span>
                                    <span
                                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                        onClick={() => setDeleting(a)}
                                    >
                                        删除
                                    </span>
                                </span>
                            ),
                        }))}
                        empty={<EmptyTip text="还没有期初资产，点击上方「增加资产」录入期初卡片。" />}
                    />
                </div>
                <Pager total={data.initialAssets.length} />
                {initDialog && (
                    <InitDialog
                        onClose={() => setInitDialog(false)}
                        onConfirm={() => {
                            setInitDialog(false);
                            openAdd(true);
                        }}
                    />
                )}
                {showAdd && renderAddDialog()}
                {copyOpen && (
                    <CopyAssetDialog
                        assets={data.initialAssets}
                        preset={copyOpen.preset}
                        onClose={() => setCopyOpen(null)}
                        onSaved={() => void data.reload()}
                    />
                )}
                {voucherSettingOpen && <AssetVoucherSettingDialog onClose={() => setVoucherSettingOpen(false)} />}
                {deleting && (
                    <ConfirmDialog
                        title="删除资产"
                        text={`确定删除期初资产「${deleting.name ?? ""}」吗？该资产的变更记录会一并删除，此操作不可恢复。`}
                        busy={busy}
                        onClose={() => setDeleting(null)}
                        onConfirm={() => void doDelete()}
                    />
                )}
                {importResult && <ImportResultDialog result={importResult} onClose={() => setImportResult(null)} />}
                {importOpen && (
                    <ImportDialog
                        title="导入资产"
                        description="按「资产编号」匹配：编号已存在则更新该卡片，不存在则新增。模板列与「导出」一致，可导出后修改再导回。"
                        busy={busy}
                        onDownloadTemplate={() => void downloadTemplate()}
                        onImport={(file) => {
                            setImportOpen(false);
                            void importAssets(file);
                        }}
                        onClose={() => setImportOpen(false)}
                    />
                )}
                {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            </Page>
        );

    /* tab === 2 变更记录及生成凭证 */
    if (tab === 2)
        return (
            <Page tabs={tabs} active={activeTab} onTabChange={changeTab}>
                <ToolRow
                    left={<PeriodStepper {...stepper} />}
                    right={
                        <>
                            <Btn onClick={() => setVoucherSettingOpen(true)} title="配置折旧 / 摊销 / 清理凭证科目">
                                折旧凭证设置
                            </Btn>
                            <span className="cursor-pointer" onClick={() => void loadChanges()} title="刷新">
                                <RefreshIcon />
                            </span>
                        </>
                    }
                />
                <StateBar loading={changesLoading} />
                <div className="flex-1 px-4">
                    <Table
                        cols={CHANGE_COLS}
                        rows={changes.map((c) => ({
                            kind: c.kindText,
                            code: c.assetCode,
                            name: c.assetName,
                            before: c.before,
                            after: c.after,
                            period: c.period,
                            ops: c.voucherText ? (
                                <span className="text-(--brand)">{c.voucherText}</span>
                            ) : c.kindText === "新增" || NO_VOUCHER_KINDS.has(c.kindText ?? "") ? (
                                <span className="text-(--muted-foreground)">—</span>
                            ) : (
                                <Btn onClick={() => setChangeVoucher(c)}>生成凭证</Btn>
                            ),
                        }))}
                        empty={<EmptyTip />}
                    />
                </div>
                <Pager total={changes.length} />
                {changeVoucher && (
                    <ChangeVoucherDialog
                        change={changeVoucher}
                        onClose={() => setChangeVoucher(null)}
                        onSaved={() => {
                            setToast("凭证已生成");
                            void loadChanges();
                        }}
                    />
                )}
                {voucherSettingOpen && <AssetVoucherSettingDialog onClose={() => setVoucherSettingOpen(false)} />}
                {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            </Page>
        );

    /* tab === 3 计提折旧及生成凭证 */
    if (tab === 3) {
        const newAssetCount = data.assets.filter((a) => {
            if (!a.startDate) {
                return false;
            }
            const start = new Date(a.startDate as unknown as string);
            return start.getFullYear() * 100 + start.getMonth() + 1 === period.period;
        }).length;
        return (
            <AssetWorkbench tabs={tabs} activeTab={activeTab} onTabChange={changeTab} legacyContent={<>
                <div className="mx-4 mt-2 rounded-lg bg-(--brand-soft) px-4 py-2.5 text-[13px] leading-5 text-(--brand)">
                    计提折旧先生成当期明细，再由「生成凭证」汇总入账。资产卡片不会自动登记取得凭证；计提前请核对原值是否已入账。
                    <Link to={setPath(accountSetId, "/assets/check")} className="ml-2 text-(--brand) underline">资产核对总账</Link>
                    {originCheck?.period === period.period && (originCheck.shortfall === null ? (
                        <div className="mt-2 text-(--warn-text)">暂未能核对固定资产原值，请确认已入账后再计提折旧或生成凭证。</div>
                    ) : originCheck.shortfall > 0 ? (
                        <div role="alert" className="mt-2 font-medium text-(--warn-text)">
                            本期末总账固定资产原值比卡片少 {fmtAmount(originCheck.shortfall)} 元。请先核对取得凭证或科目期初，勿重复入账。
                        </div>
                    ) : null)}
                </div>
                <div className="flex-1 px-4 pt-3">
                    <Table
                        cols={[
                            {
                                key: "period",
                                title: "会计期间",
                                render: () => (
                                    <PeriodStepper {...stepper} />
                                ),
                            },
                            {
                                key: "newAssets",
                                title: "新增资产",
                                render: () => `${newAssetCount} 项`,
                            },
                            {
                                key: "changes",
                                title: "变更记录",
                                render: () => `${changes.length} 项`,
                            },
                            {
                                key: "dep",
                                title: "计提折旧",
                                render: () =>
                                    depVoucher && depVoucher.changeCount ? (
                                        <span className="text-(--foreground)">
                                            已计提 {depVoucher.changeCount} 项，合计 {(depVoucher.totalAmount ?? 0).toFixed(2)} 元
                                        </span>
                                    ) : (
                                        <span className="text-(--muted-foreground)">{busy ? "计提中…" : "待计提"}</span>
                                    ),
                            },
                            {
                                key: "voucher",
                                title: "折旧凭证",
                                render: () =>
                                    depVoucher?.voucherText ? (
                                        <span className="text-(--brand)">{depVoucher.voucherText}</span>
                                    ) : (
                                        <span className="text-(--muted-foreground)">未生成</span>
                                    ),
                            },
                            {
                                key: "ops",
                                title: "操作", fixed: "right",
                                render: () => (
                                    <span className="inline-flex items-center gap-2">
                                        <Btn variant={busy ? "disabled" : "primary"} onClick={() => void depreciate()}>
                                            计提折旧
                                        </Btn>
                                        <Btn
                                            variant={busy || !depVoucher?.changeCount || depVoucher?.generated ? "disabled" : "primary"}
                                            onClick={() => void generateDepVoucher()}
                                            title={
                                                depVoucher?.generated
                                                    ? "本期折旧凭证已生成"
                                                    : "按当期计提记录生成折旧 / 摊销凭证"
                                            }
                                        >
                                            生成凭证
                                        </Btn>
                                        <span
                                            className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                            onClick={() => setVoucherSettingOpen(true)}
                                        >
                                            凭证设置
                                        </span>
                                        <HelpTip title="折旧凭证按资产属性汇总：固定资产走折旧费用与累计折旧，无形资产走摊销费用与累计摊销。" />
                                    </span>
                                ),
                            },
                        ]}
                        rows={[{}]}
                    />
                </div>
                {voucherSettingOpen && <AssetVoucherSettingDialog onClose={() => setVoucherSettingOpen(false)} />}
                {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            </>} />
        );
    }

/** 工作量法资产：录入本期工作量（计提折旧前填写）。 */
function WorkloadDialog(props: {
    asset: FixedAssetDto;
    defaultPeriod: number;
    onClose: () => void;
    onSaved: () => void;
}) {
    const { asset, defaultPeriod, onClose, onSaved } = props;
    const { token, accountSetId } = useAccountContext();
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<{ kind: "ok" | "err"; text: string } | null>(null);
    const [period, setPeriod] = useState(String(defaultPeriod));
    const [workload, setWorkload] = useState("");

    const save = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        const p = Number(period);
        if (!Number.isInteger(p) || p < 200001 || p % 100 < 1 || p % 100 > 12) {
            setToast({ kind: "err", text: "会计期间格式应为 yyyyMM（如 202601）。" });
            return;
        }
        const w = Number(workload);
        if (!workload || !Number.isFinite(w) || w < 0) {
            setToast({ kind: "err", text: "请填写本期工作量（非负数字）。" });
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            await api.accountsetsAccountSetIdFixedassetsAssetsIdWorkloadPost({
                accountSetId,
                id: asset.id ?? "",
                recordAssetWorkloadRequest: { period: p, workload: w },
            });
            onSaved();
            onClose();
        } catch (e) {
            setToast({ kind: "err", text: await apiErrorMessage(e, "录入工作量失败") });
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title={`录入本期工作量 · ${asset.name ?? ""}`}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void save()}>
                        保存
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-4 py-2">
                <p className="text-[12.5px] text-(--muted-foreground)">
                    工作量法资产每月按「本期工作量 ÷ 预计工作量总额 × 应折旧总额」计提；累计已提 {asset.workload ?? 0}，预计总额{" "}
                    {asset.totalWorkload ?? "未设置"}。
                </p>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">会计期间：</span>
                    <TextInput value={period} onChange={setPeriod} placeholder="202601" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">本期工作量：</span>
                    <TextInput value={workload} onChange={setWorkload} placeholder="0" />
                </label>
            </div>
            {toast && <Toast text={toast.text} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

/** 资产变动单：原值 / 累计折旧 / 部门调拨 / 使用年限 / 折旧方法 / 停用 / 启用。 */
function AssetChangeDialog(props: {
    asset: FixedAssetDto;
    defaultPeriod: number;
    onClose: () => void;
    onSaved: () => void;
}) {
    const { asset, defaultPeriod, onClose, onSaved } = props;
    const { token, accountSetId } = useAccountContext();
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<{ kind: "ok" | "err"; text: string } | null>(null);
    const [form] = Form.useForm();

    const disabled = asset.statusText === "已停用";
    const options = [
        { value: "1", label: "原值调整" },
        { value: "2", label: "累计折旧调整" },
        { value: "6", label: "部门调拨" },
        { value: "13", label: "存放地点调拨" },
        { value: "14", label: "使用人变更" },
        { value: "7", label: "使用年限调整" },
        { value: "8", label: "折旧方法调整" },
        ...(disabled ? [{ value: "10", label: "停用后启用" }] : [{ value: "9", label: "停止计提（停用）" }]),
    ];

    const submit = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        const v = await form.validateFields().catch(() => null);
        if (!v) {
            return;
        }
        const num = (x: unknown): number | null => (x === undefined || x === null || x === "" ? null : Number(x));
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            await api.accountsetsAccountSetIdFixedassetsChangesPost({
                accountSetId,
                createAssetChangeRequest: {
                    assetId: asset.id ?? "",
                    kind: Number(v.kind),
                    period: Number(v.period),
                    initiator: String(v.initiator ?? "").trim() || null,
                    newOriginValue: Number(v.kind) === 1 ? num(v.value) : null,
                    newAccumulatedDepreciation: Number(v.kind) === 2 ? num(v.value) : null,
                    newMonths: Number(v.kind) === 7 ? num(v.value) : null,
                    newMethod: Number(v.kind) === 8 ? num(v.value) : null,
                    newDept: Number(v.kind) === 6 ? String(v.text ?? "").trim() || null : null,
                    newLocation: Number(v.kind) === 13 ? String(v.text ?? "").trim() || null : null,
                    newOccupant: Number(v.kind) === 14 ? String(v.text ?? "").trim() || null : null,
                    newTotalWorkload: Number(v.kind) === 8 ? num(v.totalWorkload) : null,
                },
            });
            onSaved();
            onClose();
        } catch (e) {
            setToast({ kind: "err", text: await apiErrorMessage(e, "登记变动失败") });
        } finally {
            setBusy(false);
        }
    };

    const kind = Form.useWatch("kind", form);
    const needsValue = kind === "1" || kind === "2" || kind === "7" || kind === "8";

    return (
        <Dialog
            title={`资产变动 · ${asset.name ?? ""}（${asset.code ?? ""}）`}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void submit()}>
                        登记变动
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <Form
                form={form}
                layout="horizontal"
                labelCol={{ flex: '110px' }}
                className="py-2 text-[13px]"
                initialValues={{ kind: "1", period: String(defaultPeriod) }}
            >
                <Form.Item label="变动类别" name="kind" rules={[{ required: true }]}>
                    <AntSelect className={FORM_CONTROL_W} options={options} />
                </Form.Item>
                <Form.Item label="变动期间" name="period" rules={[{ required: true, pattern: /^\d{6}$/, message: "格式 yyyyMM" }]}>
                    <Input className={FORM_CONTROL_W} placeholder="202601" />
                </Form.Item>
                {needsValue && (
                    <Form.Item
                        label={kind === "1" ? "新资产原值" : kind === "2" ? "新累计折旧" : kind === "7" ? "新使用年限(月)" : "新折旧方法"}
                        name="value"
                        rules={[{ required: true, message: "必填" }]}
                    >
                        {kind === "8" ? (
                            <AntSelect
                                className={FORM_CONTROL_W}
                                options={[
                                    { value: 1, label: "平均年限法" },
                                    { value: 2, label: "工作量法" },
                                    { value: 3, label: "双倍余额递减法" },
                                    { value: 4, label: "年数总和法" },
                                ]}
                            />
                        ) : (
                            <Input className={FORM_CONTROL_W} placeholder={kind === "7" ? "如 36" : "0.00"} />
                        )}
                    </Form.Item>
                )}
                {kind === "8" && (
                    <Form.Item label="预计总工作量" name="totalWorkload" extra="切到工作量法时填写">
                        <Input className={FORM_CONTROL_W} placeholder="选填，如 4800" />
                    </Form.Item>
                )}
                {kind === "6" && (
                    <Form.Item label="新使用部门" name="text" rules={[{ required: true, message: "必填" }]}>
                        <Input className={FORM_CONTROL_W} placeholder="如 研发部" />
                    </Form.Item>
                )}
                {kind === "13" && (
                    <Form.Item
                        label="新存放地点"
                        name="text"
                        rules={[{ required: true, message: "必填" }]}
                        extra={asset.location ? `当前：${asset.location}` : "当前为空"}
                    >
                        <Input className={FORM_CONTROL_W} placeholder="如 3楼财务室" />
                    </Form.Item>
                )}
                {kind === "14" && (
                    <Form.Item
                        label="新使用人"
                        name="text"
                        rules={[{ required: true, message: "必填" }]}
                        extra={asset.occupant ? `当前：${asset.occupant}` : "当前为空"}
                    >
                        <Input className={FORM_CONTROL_W} placeholder="如 李四" />
                    </Form.Item>
                )}
                <Form.Item label="变动经办人" name="initiator">
                    <Input className={FORM_CONTROL_W} placeholder="选填" />
                </Form.Item>
                <p className="pl-[110px] text-[12.5px] text-(--muted-foreground)">
                    变动即时生效并写入变更记录；已结账期间不允许变动。清理与月度计提请用各自的专用入口。
                </p>
            </Form>
            {toast && <Toast text={toast.text} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

    /* tab === 1 资产列表 */
    const allChecked = data.assets.length > 0 && data.assets.every((a) => selected.has(a.id ?? ""));
    const assetTotals = data.assets.reduce(
        (acc, a) => {
            acc.origin += a.originValue ?? 0;
            acc.dep += a.currentPeriodDepreciation ?? 0;
            acc.net += a.netValue ?? (a.originValue ?? 0) - (a.accumulatedDepreciation ?? 0);
            return acc;
        },
        { origin: 0, dep: 0, net: 0 },
    );
    const cols: Col[] = [
        {
            key: "ck",
            title: <CheckBox label="" checked={allChecked} onChange={toggleAll} />,
            width: "36px",
        },
        { key: "no", title: "资产编号", width: "120px" },
        { key: "type", title: "资产类别", width: "130px" },
        { key: "attr", title: "资产属性", width: "110px" },
        { key: "name", title: "资产名称", width: "160px" },
        { key: "model", title: "规格型号", width: "110px" },
        // 存放地点、使用人是实物管理的基本字段，与导出列一致，默认展示（不依赖「显示所有信息」）。
        { key: "location", title: "存放地点", width: "120px" },
        { key: "occupant", title: "使用人", width: "90px" },
        { key: "date", title: "开始使用日期", width: "130px" },
        ...(showAll
            ? ([
                  { key: "dept", title: "使用部门", width: "110px" },
                  { key: "method", title: "折旧方法", width: "120px" },
                  { key: "months", title: "使用期间", align: "right", width: "90px" },
                  { key: "residual", title: "净残值率", align: "right", width: "90px" },
                  { key: "accum", title: "累计折旧", align: "right" },
                  { key: "manager", title: "管理员", width: "90px" },
                  { key: "status", title: "状态", width: "90px" },
                  { key: "cleared", title: "清理日期", width: "110px" },
              ] as Col[])
            : []),
        { key: "origin", title: "资产原值", align: "right" },
        // 原值 / 本期折旧 / 资产净值（累计折旧与状态不单列）
        { key: "dep", title: "本期折旧", align: "right" },
        { key: "net", title: "资产净值", align: "right" },
        { key: "ops", title: "操作", fixed: "right", width: "220px" },
    ];
    return (
        <Page tabs={tabs} active={activeTab} onTabChange={changeTab}>
            <ToolRow
                left={
                    <>
                        <PeriodStepper {...stepper} />
                        <CheckBox label="显示所有信息" checked={showAll} onChange={setShowAll} />
                    </>
                }
                right={
                    <>
                        {addAssetBtn(false)}
                        {has("vouchers.edit") && (
                            <Link to={setPath(accountSetId, "/vouchers/new")} className="text-(--brand) underline"
                                title="仅在尚未入账时，按实际取得方式录入凭证">
                                录入取得凭证
                            </Link>
                        )}
                        {importExportBtns}
                        <PrintBtn title="打印固定资产清单（后端生成 PDF）" onClick={() => void printAssetSheet(token, accountSetId, `/assets/pdf?period=${period.period}`, setToast)}>打印</PrintBtn>
                        <Dropdown
                            trigger={["click"]}
                            menu={{
                                items: [
                                    { key: "clear", label: `批量清理（已选 ${selected.size} 项）`, disabled: selected.size === 0 },
                                    { key: "delete", label: `批量删除（已选 ${selected.size} 项）`, disabled: selected.size === 0 },
                                    { key: "label", label: `打印资产标签（已选 ${selected.size} 项）`, disabled: selected.size === 0 || labelBusy },
                                    { key: "setting", label: "折旧凭证设置" },
                                ],
                                onClick: ({ key }) => {
                                    if (key === "clear") {
                                        setBulkClearOpen(true);
                                    } else if (key === "delete") {
                                        setBulkDeleteOpen(true);
                                    } else if (key === "label") {
                                        void printLabels();
                                    } else {
                                        setVoucherSettingOpen(true);
                                    }
                                },
                            }}
                        >
                            <span>
                                <Btn dropdown title="批量清理 / 批量删除 / 凭证设置">
                                    批量操作
                                </Btn>
                            </span>
                        </Dropdown>
                        <span className="cursor-pointer" onClick={() => void data.reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <div className="flex-1 px-4">
                <StateBar loading={data.loading} error={data.error} />
                {data.assets.length > 0 && (
                    <div className="mb-3 flex flex-wrap items-center gap-x-8 gap-y-2 rounded-lg bg-(--table-zebra-bg) px-4 py-2.5 text-[13px]">
                        <span className="text-(--muted-foreground)">
                            资产{" "}
                            <span className="ml-1 font-medium tabular-nums text-(--foreground)">{data.assets.length}</span> 项
                        </span>
                        <span className="text-(--muted-foreground)">
                            原值合计{" "}
                            <span className="ml-1 font-medium tabular-nums text-(--foreground)">¥{fmtAmount(assetTotals.origin, true)}</span>
                        </span>
                        <span className="text-(--muted-foreground)">
                            本期折旧{" "}
                            <span className="ml-1 font-medium tabular-nums text-(--foreground)">¥{fmtAmount(assetTotals.dep, true)}</span>
                        </span>
                        <span className="text-(--muted-foreground)">
                            净值合计{" "}
                            <span className="ml-1 text-[14px] font-semibold tabular-nums text-(--foreground)">¥{fmtAmount(assetTotals.net, true)}</span>
                        </span>
                    </div>
                )}
                <Table
                    cols={cols}
                    rows={data.assets.map((a) => ({
                        ck: (
                            <CheckBox
                                label=""
                                checked={selected.has(a.id ?? "")}
                                onChange={(c) =>
                                    setSelected((prev) => {
                                        const next = new Set(prev);
                                        if (c) {
                                            next.add(a.id ?? "");
                                        } else {
                                            next.delete(a.id ?? "");
                                        }
                                        return next;
                                    })
                                }
                            />
                        ),
                        no: a.code,
                        type: a.categoryName,
                        attr: a.attrText,
                        name: a.name,
                        model: a.model,
                        date: toDateInput(a.startDate),
                        dept: a.dept ?? "",
                        method: a.methodText ?? METHOD_LABELS[a.method ?? 1] ?? "",
                        months: a.months != null ? `${a.months}` : "",
                        residual: a.residualRate != null ? `${a.residualRate}%` : "",
                        accum: fmtAmount(a.accumulatedDepreciation),
                        location: a.location ?? "",
            manager: a.manager ?? "",
            occupant: a.occupant ?? "",
                        status: a.statusText,
                        cleared: toDateInput(a.clearedDate),
                        origin: fmtAmount(a.originValue),
                        // 本期折旧（后端取最近一次计提期间的折旧额）
                        dep: fmtAmount(a.currentPeriodDepreciation),
                        net: fmtAmount(a.netValue ?? (a.originValue ?? 0) - (a.accumulatedDepreciation ?? 0)),
                        ops: (
                            <span className="flex flex-wrap gap-x-2 gap-y-0.5">
                                <span
                                    className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                    onClick={() => openEdit(a)}
                                >
                                    编辑
                                </span>
                                <span
                                    className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                    onClick={() => setChangeOrder(a)}
                                    title="登记原值 / 累计折旧 / 部门 / 存放地点 / 使用人 / 使用年限 / 方法变更或停用启用"
                                >
                                    变动
                                </span>
                                {a.method === 2 && (
                                    <span
                                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                        onClick={() => setWorkloadRow(a)}
                                        title="工作量法资产录入本期工作量"
                                    >
                                        工作量
                                    </span>
                                )}
                                <span
                                    className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                    onClick={() => setCopyOpen({ preset: a })}
                                >
                                    复制
                                </span>
                                <span
                                    className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                    onClick={() => setClearing(a)}
                                >
                                    清理
                                </span>
                                <span
                                    className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                                    onClick={() => setDeleting(a)}
                                >
                                    删除
                                </span>
                            </span>
                        ),
                    }))}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={data.assets.length} />
            {accountSetId && token && data.loaded && !data.loading && !data.error
                && data.assets.length === 0 && data.initialAssets.length === 0
                && has("assets.configure") && has("accounts.view") && (
                    <AssetOpeningPrompt key={accountSetId} accountSetId={accountSetId} token={token}
                        canEditAccounts={has("accounts.edit")} />
                )}
            {showAdd && renderAddDialog()}
            {copyOpen && (
                <CopyAssetDialog
                    assets={data.assets}
                    preset={copyOpen.preset}
                    onClose={() => setCopyOpen(null)}
                    onSaved={() => void data.reload()}
                />
            )}
            {clearing && (
                <ConfirmDialog
                    title="资产清理"
                    text={`确定将资产「${clearing.name ?? ""}」按 ${periodLabel(period)} 清理吗？清理后终止计提并登记清理变更。`}
                    confirmText="清理"
                    busy={busy}
                    onClose={() => setClearing(null)}
                    onConfirm={() => void doClear()}
                />
            )}
            {deleting && (
                <ConfirmDialog
                    title="删除资产"
                    text={`确定删除资产「${deleting.name ?? ""}」吗？该资产的变更记录会一并删除，此操作不可恢复。`}
                    busy={busy}
                    onClose={() => setDeleting(null)}
                    onConfirm={() => void doDelete()}
                />
            )}
            {bulkClearOpen && (
                <ConfirmDialog
                    title="批量清理资产"
                    text={`确定按 ${periodLabel(period)} 清理已选的 ${selected.size} 项资产吗？`}
                    confirmText="清理"
                    busy={busy}
                    onClose={() => setBulkClearOpen(false)}
                    onConfirm={() => void bulkClear()}
                />
            )}
            {bulkDeleteOpen && (
                <ConfirmDialog
                    title="批量删除资产"
                    text={`确定删除已选的 ${selected.size} 项资产吗？已生成凭证的资产会被跳过。`}
                    busy={busy}
                    onClose={() => setBulkDeleteOpen(false)}
                    onConfirm={() => void bulkDelete()}
                />
            )}
            {voucherSettingOpen && <AssetVoucherSettingDialog onClose={() => setVoucherSettingOpen(false)} />}
            {workloadRow && (
                <WorkloadDialog
                    asset={workloadRow}
                    defaultPeriod={period.period}
                    onClose={() => setWorkloadRow(null)}
                    onSaved={() => void data.reload()}
                />
            )}
            {changeOrder && (
                <AssetChangeDialog
                    asset={changeOrder}
                    defaultPeriod={period.period}
                    onClose={() => setChangeOrder(null)}
                    onSaved={() => void data.reload()}
                />
            )}
            {importResult && <ImportResultDialog result={importResult} onClose={() => setImportResult(null)} />}
            {importOpen && (
                <ImportDialog
                    title="导入资产"
                    description="按「资产编号」匹配：编号已存在则更新该卡片，不存在则新增。模板列与「导出」一致，可导出后修改再导回。"
                    busy={busy}
                    onDownloadTemplate={() => void downloadTemplate()}
                    onImport={(file) => {
                        setImportOpen(false);
                        void importAssets(file);
                    }}
                    onClose={() => setImportOpen(false)}
                />
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );

    function renderAddDialog() {
        const close = () => {
            setShowAdd(false);
            setAddInitial(false);
            setEditingCard(null);
        };
        return (
            <Dialog
                title={editingCard ? "编辑资产卡片" : addInitial ? "增加期初资产" : "增加资产"}
                onClose={close}
                footer={
                    <div className="flex justify-center gap-3">
                        <Btn variant={busy ? "disabled" : "primary"} onClick={() => void createAsset()}>
                            保存
                        </Btn>
                        <Btn onClick={close}>取消</Btn>
                    </div>
                }
            >
                <HintBox className="mb-3">
                    {addInitial ? "期初卡片只登记资产明细，请与科目期初核对。"
                        : "保存只登记资产卡片，不会生成取得凭证；若尚未入账，请按实际取得方式制证，已入账请勿重复登记。"}
                </HintBox>
                <Form
                    form={addForm}
                    layout="horizontal"
                    labelAlign="right"
                    labelCol={{ style: { width: 110 } }}
                    wrapperCol={{ style: { width: 240 } }}
                    className="px-1 text-[13px] text-(--foreground)"
                    initialValues={{ categoryId: "", name: "", model: "", dept: "", location: "", manager: "", occupant: "", startDate: null, originValue: "", initialAccumulatedDepreciation: "", methodOverride: null, monthsOverride: null, residualRateOverride: null, totalWorkload: null }}
                >
                    <Form.Item label="资产类别" name="categoryId" rules={[{ required: true, message: "请选择资产类别" }]}>
                        <AntSelect
                            options={[
                                { value: "", label: "（请选择）" },
                                ...(data.categories ?? []).map((c) => ({ value: c.id ?? "", label: `${c.code ?? ""} ${c.name ?? ""}` })),
                            ]}
                        />
                    </Form.Item>
                    <Form.Item label="资产名称" name="name" rules={[{ required: true, whitespace: true, message: "请填写资产名称" }]}>
                        <Input />
                    </Form.Item>
                    <Form.Item label="规格型号" name="model">
                        <Input />
                    </Form.Item>
                    <Form.Item label="使用部门" name="dept">
                        <Input />
                    </Form.Item>
                    <Form.Item label="存放地点" name="location">
                        <Input placeholder="如：3楼财务室" />
                    </Form.Item>
                    <Form.Item label="管理员" name="manager">
                        <Input />
                    </Form.Item>
                    <Form.Item label="使用人" name="occupant" tooltip="实际使用该资产的人，可与管理员不同">
                        <Input />
                    </Form.Item>
                    <Form.Item label="开始使用日期" name="startDate" rules={[{ required: true, message: "请选择开始使用日期" }]}>
                        <DatePicker className="w-full" placeholder="请选择" />
                    </Form.Item>
                    <Form.Item label="资产原值" name="originValue">
                        <InputNumber className="w-full" min={0} controls={false} />
                    </Form.Item>
                    {(!editingCard || editingCard.isInitial) && (
                        <Form.Item
                            label="期初累计折旧"
                            name="initialAccumulatedDepreciation"
                            tooltip={editingCard ? "期初卡片可直接修正；已计提折旧后请改用「变动」登记。" : undefined}
                        >
                            <InputNumber className="w-full" min={0} controls={false} />
                        </Form.Item>
                    )}
                    <Form.Item label="折旧方法" name="methodOverride" tooltip="留空则沿用资产类别的折旧方法">
                        <AntSelect
                            allowClear
                            placeholder="（沿用类别）"
                            options={Object.entries(METHOD_LABELS).map(([v, label]) => ({ value: Number(v), label }))}
                        />
                    </Form.Item>
                    <Form.Item label="使用期间(月)" name="monthsOverride" tooltip="留空则沿用资产类别预计使用期间数">
                        <InputNumber className="w-full" min={1} precision={0} controls={false} />
                    </Form.Item>
                    <Form.Item label="净残值率(%)" name="residualRateOverride" tooltip="留空则沿用资产类别净残值率">
                        <InputNumber className="w-full" min={0} max={100} controls={false} />
                    </Form.Item>
                    <Form.Item
                        noStyle
                        shouldUpdate={(prev, cur) =>
                            prev.methodOverride !== cur.methodOverride ||
                            (cur.methodOverride === 2 ? prev.totalWorkload !== cur.totalWorkload : false)
                        }
                    >
                        {({ getFieldValue }) =>
                            getFieldValue("methodOverride") === 2 ? (
                                <Form.Item label="预计工作量" name="totalWorkload" rules={[{ required: true, message: "工作量法须填写预计工作量总额" }]}>
                                    <InputNumber className="w-full" min={0} controls={false} placeholder="如：行驶里程 / 机器工时" />
                                </Form.Item>
                            ) : null
                        }
                    </Form.Item>
                    <Form.Item label=" " colon={false}>
                        <span className="text-[12.5px] text-(--muted-foreground)">
                            {editingCard
                                ? editingCard.isInitial
                                    ? "期初卡片可直接修改各要素；改原值会登记「原值调整」留痕，期初累计折旧仅在未计提折旧前可直接修正。"
                                    : "改原值 / 累计折旧请用「变动」登记，留痕更清晰；此处主要维护名称、地点、管理员等卡片要素。"
                                : "资产编号由系统按类别自动生成，可导入后统一调整。"}
                        </span>
                    </Form.Item>
                </Form>
            </Dialog>
        );
    }
}

/** 历史期初卡片录入确认。 */
function InitDialog({
    onClose,
    onConfirm,
}: {
    onClose: () => void;
    onConfirm: () => void;
}) {
    return (
        <Dialog
            title="提示"
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant="primary" onClick={onConfirm}>
                        去录入
                    </Btn>
                    <Btn onClick={onClose}>
                        关闭
                    </Btn>
                </div>
            }
        >
            <div className="text-center text-[13px] leading-6 text-(--foreground)">
                请确定是否存在资产的期初数据？如有期初，请点击「去录入」
                <br />
                确认后打开期初卡片录入表单。
            </div>
        </Dialog>
    );
}

/* ---------- 折旧摊销明细表 ---------- */

export function AssetDepreciation() {
    const { token, accountSetId } = useAccountContext();
    const { period, stepper } = usePeriodStepper();
    const [ledger, setLedger] = useState<DepreciationLedgerRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setLedger(
                await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsDepreciationLedgerGet({
                    accountSetId,
                    period: period.period,
                }),
            );
            setError(null);
        } catch (e) {
            setLedger([]);
            setError(await apiErrorMessage(e, "加载折旧明细失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, period.period]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const exportLedger = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(
            `${assetBase(accountSetId)}/depreciation-ledger/export?period=${period.period}`,
            token,
            `折旧摊销明细表_${period.period}.xlsx`,
        );
        if (err) {
            setToast(err);
        }
    };

    const cols: Col[] = [
        { key: "period", title: "会计期间", width: "100px" },
        { key: "no", title: "资产编号", width: "110px" },
        { key: "type", title: "资产类别", width: "120px" },
        { key: "attr", title: "资产属性", width: "110px" },
        { key: "name", title: "资产名称", width: "150px" },
        { key: "model", title: "规格型号", width: "100px" },
        { key: "dept", title: "使用部门", width: "100px" },
        { key: "origin", title: "资产原值", align: "right" },
        { key: "dep", title: "本期折旧", align: "right" },
        { key: "yearDep", title: "本年累计折旧", align: "right" },
        { key: "totalDep", title: "累计折旧", align: "right" },
        { key: "net", title: "资产净值", align: "right" },
    ];
    const label = periodLabel(period);
    return (
        <Page>
            <ToolRow
                left={<PeriodStepper {...stepper} />}
                right={
                    <>
                        <ExportBtn onClick={() => void exportLedger()} title="导出当期折旧摊销明细为 .xlsx">
                            导出
                        </ExportBtn>
                        <PrintBtn onClick={() => void printAssetSheet(token, accountSetId, `/depreciation-ledger/pdf?period=${period.period}`, setToast)} title="打印当期折旧摊销明细表（后端生成 PDF）">
                            打印
                        </PrintBtn>
                        <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={ledger.map((r) => ({
                        period: label,
                        no: r.assetCode,
                        type: r.categoryName,
                        attr: r.attrText,
                        name: r.assetName,
                        model: r.model,
                        dept: r.dept,
                        origin: fmtAmount(r.originValue),
                        dep: fmtAmount(r.periodDepreciation),
                        yearDep: fmtAmount(r.yearAccumulated),
                        totalDep: fmtAmount(r.totalAccumulated),
                        net: fmtAmount(r.netValue),
                    }))}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={ledger.length} />
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 资产汇总表（部门/类别双页签） ---------- */

export function AssetSummary() {
    const { token, accountSetId } = useAccountContext();
    const { period, stepper } = usePeriodStepper();
    const [tab, setTab] = useState(0);
    const [rows, setRows] = useState<FixedAssetSummaryRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setRows(
                await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsSummaryGet({
                    accountSetId,
                    startPeriod: period.period,
                    endPeriod: period.period,
                    byCategory: tab === 1,
                }),
            );
            setError(null);
        } catch (e) {
            setRows([]);
            setError(await apiErrorMessage(e, "加载资产汇总表失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, period.period, tab]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const exportSummary = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(
            `${assetBase(accountSetId)}/summary/export?startPeriod=${period.period}&endPeriod=${period.period}&byCategory=${tab === 1}`,
            token,
            `资产汇总表_${period.period}.xlsx`,
        );
        if (err) {
            setToast(err);
        }
    };

    const fmt = (v: number | null | undefined) => fmtAmount(v);
    const sub = ["期初数", "本期增加", "本期减少", "期末数"];
    const groupDefs: Array<{ title: string; keys: Array<keyof FixedAssetSummaryRowDto> }> = [
        { title: "资产原值", keys: ["originOpening", "originIncrease", "originDecrease", "originClosing"] },
        { title: "累计折旧", keys: ["depOpening", "depIncrease", "depDecrease", "depClosing"] },
        // 减值准备四列暂不输出（后端模型未启用、恒为 0）；「资产净值」不单独成列（原值 - 累计折旧即可推得）

    ];
    const cols: Col[] = [
        { key: "groupName", title: tab === 0 ? "部门名称" : "资产类别", width: "140px" },
        ...groupDefs.flatMap((g) =>
            g.keys.map((k, j) => ({
                key: k as string,
                title: sub[j],
                align: "right" as const,
                group: g.title,
                width: "90px",
            })),
        ),
    ];
    const tableRows: Row[] = rows.map((r) => {
        const row: Row = { groupName: r.groupName };
        for (const g of groupDefs) {
            for (const k of g.keys) row[k as string] = fmt(r[k] as number | null | undefined);
        }
        return row;
    });
    return (
        <Page tabs={["按使用部门汇总", "按资产类别汇总"]} active={tab} onTabChange={setTab}>
            <ToolRow
                left={
                    <>
                        <span className="text-[13px] text-(--muted-foreground)">会计期间:</span>
                        <PeriodStepper {...stepper} />
                    </>
                }
                right={
                    <>
                        <ExportBtn onClick={() => void exportSummary()} title="导出当前分组的资产汇总表为 .xlsx">
                            导出
                        </ExportBtn>
                        <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <Table cols={cols} rows={tableRows} empty={<EmptyTip />} />
            </div>
            <Pager total={rows.length} />
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 资产类别设置 ---------- */

const CATEGORY_METHOD_OPTIONS = [{ value: "1", label: "平均年限法" }];
const CATEGORY_ATTR_OPTIONS = [
    { value: "1", label: "固定资产" },
    { value: "2", label: "无形资产" },
    { value: "3", label: "长期待摊费用" },
];

/** 资产类别编辑/新增对话框：走 POST / PUT 端点。 */
function CategoryEditDialog({
    category,
    accounts,
    onClose,
    onSaved,
}: {
    category: FixedAssetCategoryDto | null;
    accounts: AccountDto[];
    onClose: () => void;
    onSaved: () => void;
}) {
    const { token, accountSetId } = useAccountContext();
    const [form] = Form.useForm();
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);

    const save = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        const v = await form.validateFields().catch(() => null);
        if (!v) {
            return;
        }
        const body = {
            code: String(v.code).trim(),
            name: String(v.name).trim(),
            method: Number(v.method),
            attr: Number(v.attr),
            subjectAccountId: v.subjectAccountId,
            months: Number(v.months) || 0,
            residualRate: Number(v.residualRate) || 0,
        };
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            if (category?.id) {
                await api.accountsetsAccountSetIdFixedassetsCategoriesIdPut({ accountSetId, id: category.id, saveFixedAssetCategoryRequest: body });
            } else {
                await api.accountsetsAccountSetIdFixedassetsCategoriesPost({ accountSetId, saveFixedAssetCategoryRequest: body });
            }
            onSaved();
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "保存失败"));
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title={category ? "编辑资产类别" : "新增资产类别"}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void save()}>
                        保存
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <Form
                form={form}
                layout="horizontal"
                labelAlign="right"
                labelCol={{ style: { width: 110 } }}
                wrapperCol={{ style: { width: 240 } }}
                className="px-1 text-[13px] text-(--foreground)"
                initialValues={{
                    code: category?.code ?? "",
                    name: category?.name ?? "",
                    method: String(category?.method ?? 1),
                    attr: String(attrOf(category?.attrText)),
                    subjectAccountId: category?.subjectAccountId ?? "",
                    months: category?.months ?? "",
                    residualRate: category?.residualRate ?? "",
                }}
            >
                <Form.Item label="类别编码" name="code" rules={[{ required: true, whitespace: true, message: "请填写类别编码" }]}>
                    <Input />
                </Form.Item>
                <Form.Item label="类别名称" name="name" rules={[{ required: true, whitespace: true, message: "请填写类别名称" }]}>
                    <Input />
                </Form.Item>
                <Form.Item label="折旧方法" name="method">
                    <AntSelect options={CATEGORY_METHOD_OPTIONS} />
                </Form.Item>
                <Form.Item label="资产属性" name="attr">
                    <AntSelect options={CATEGORY_ATTR_OPTIONS} />
                </Form.Item>
                <Form.Item label="资产科目" name="subjectAccountId" rules={[{ required: true, message: "请选择资产科目" }]}>
                    <AntSelect
                        options={[
                            { value: "", label: "（请选择）" },
                            ...accounts.map((acc) => ({ value: acc.id ?? "", label: `${acc.code ?? ""} ${acc.name ?? ""}` })),
                        ]}
                    />
                </Form.Item>
                <Form.Item label="使用月数" name="months">
                    <InputNumber className="w-full" min={0} controls={false} />
                </Form.Item>
                <Form.Item label="净残值率(%)" name="residualRate">
                    <InputNumber className="w-full" min={0} max={100} controls={false} />
                </Form.Item>
            </Form>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

export function AssetCategory() {
    const data = useFixedAssetData();
    const { token, accountSetId } = useAccountContext();
    const [editing, setEditing] = useState<FixedAssetCategoryDto | null | "new">(null);
    const [deleting, setDeleting] = useState<FixedAssetCategoryDto | null>(null);
    const [toast, setToast] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    const [keyword, setKeyword] = useState("");
    const [categoryAccounts, setCategoryAccounts] = useState<AccountDto[]>([]);

    useEffect(() => {
        if (!token || !accountSetId) {
            return;
        }
        new AccountsApi(apiConfig(token))
            .accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true })
            .then((list) => setCategoryAccounts(list ?? []))
            .catch(() => setCategoryAccounts([]));
    }, [token, accountSetId]);

    const remove = async () => {
        if (!token || !accountSetId || !deleting?.id || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsCategoriesIdDelete({ accountSetId, id: deleting.id });
            setToast("类别已删除");
            setDeleting(null);
            await data.reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "删除失败（类别下有资产时不可删）"));
            setDeleting(null);
        } finally {
            setBusy(false);
        }
    };

    const exportCategories = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(`${assetBase(accountSetId)}/categories/export`, token, "资产类别.xlsx");
        if (err) {
            setToast(err);
        }
    };

    const cols: Col[] = [
        { key: "code", title: "资产类别编码", width: "130px" },
        { key: "name", title: "资产类别名称", width: "180px" },
        { key: "method", title: "折旧方法", width: "130px" },
        { key: "attr", title: "资产属性", width: "130px" },
        { key: "subject", title: "资产科目", width: "130px" },
        { key: "months", title: "使用月份", align: "right", width: "100px" },
        { key: "residual", title: "预计净残值率", align: "right", width: "120px" },
        { key: "remark", title: "备注" },
        {
            key: "ops",
            title: "操作", fixed: "right",
            width: "110px",
            render: (row: Row) => (
                <span className="flex gap-2">
                    <span
                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                        onClick={() => setEditing(row.__cat as FixedAssetCategoryDto)}
                    >
                        编辑
                    </span>
                    <span
                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                        onClick={() => setDeleting(row.__cat as FixedAssetCategoryDto)}
                    >
                        删除
                    </span>
                </span>
            ),
        },
    ];
    const kw = keyword.trim().toLowerCase();
    const filtered = data.categories.filter(
        (c) => !kw || (c.code ?? "").toLowerCase().includes(kw) || (c.name ?? "").toLowerCase().includes(kw),
    );
    return (
        <Page>
            <ToolRow
                left={<Btn variant="primary" onClick={() => setEditing("new")}>新增</Btn>}
                right={
                    <>
                        <TextInput className={FORM_CONTROL_W} value={keyword} onChange={setKeyword} placeholder="输入编码或名称" />
                        <ExportBtn onClick={() => void exportCategories()} title="导出资产类别为 .xlsx">
                            导出
                        </ExportBtn>
                        <span className="cursor-pointer" onClick={() => void data.reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={data.loading} error={data.error} />
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={filtered.map((c) => ({
                        __cat: c,
                        code: c.code,
                        name: c.name,
                        method: c.methodText,
                        attr: c.attrText,
                        subject: c.subjectName,
                        months: String(c.months),
                        residual: c.residualRate + "%",
                    }))}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={filtered.length} />
            {editing && (
                <CategoryEditDialog
                    category={editing === "new" ? null : editing}
                    accounts={categoryAccounts}
                    onClose={() => setEditing(null)}
                    onSaved={() => void data.reload()}
                />
            )}
            {deleting && (
                <ConfirmDialog
                    title="删除资产类别"
                    text={`确定删除类别「${deleting.name ?? ""}」吗？类别下有资产时不可删除。`}
                    busy={busy}
                    onClose={() => setDeleting(null)}
                    onConfirm={() => void remove()}
                />
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 资产核对总账 ---------- */

export function AssetCheck() {
    const { token, accountSetId } = useAccountContext();
    const { period, stepper } = usePeriodStepper();
    const [check, setCheck] = useState<FixedAssetCheckRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    // 核对总账按期间取数（会计科目期初 + 期间内已过账发生额 vs 资产卡片回算）。
    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setCheck(await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsCheckGet({
                accountSetId,
                startPeriod: period.period,
                endPeriod: period.period,
            }));
            setError(null);
        } catch (e) {
            setCheck([]);
            setError(await apiErrorMessage(e, "加载核对总账失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, period.period]);

    useEffect(() => {
        void reload();
    }, [reload, period.period]);

    const exportCheck = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(`${assetBase(accountSetId)}/check/export?startPeriod=${period.period}&endPeriod=${period.period}`, token, "资产核对总账.xlsx");
        if (err) {
            setToast(err);
        }
    };

    /** 对账行模型：▼ 前缀为分组行，其后的明细行挂在该分组下（分组前出现的明细行按原逻辑忽略）。 */
    const checkRows = (() => {
        const rows: Array<{ key: string; kind: "group" | "item"; groupName: string; item: FixedAssetCheckRowDto }> = [];
        let groupName = "";
        check.forEach((r, i) => {
            const raw = r.item ?? "";
            if (raw.startsWith("▼ ")) {
                groupName = raw.slice(2);
                rows.push({ key: `g-${i}`, kind: "group", groupName, item: r });
            } else if (groupName) {
                rows.push({ key: `r-${i}`, kind: "item", groupName, item: r });
            }
        });
        return rows;
    })();
    return (
        <Page>
            <div style={{ marginBottom: 16 }}>
                <ToolRow
                    left={<PeriodStepper {...stepper} />}
                    right={
                        <>
                            <PrintBtn onClick={() => void printAssetSheet(token, accountSetId, `/check/pdf?period=${period.period}`, setToast)} title="打印资产核对总账（后端生成 PDF）">
                                打印
                            </PrintBtn>
                            <ExportBtn onClick={() => void exportCheck()} title="导出资产核对总账为 .xlsx">
                                导出
                            </ExportBtn>
                            <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                                <RefreshIcon />
                            </span>
                        </>
                    }
                />
            </div>
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <AntTable
                    pagination={false}
                    rowKey={(r) => r.key}
                    dataSource={checkRows}
                    scroll={{ x: "max-content" }}
                    locale={{ emptyText: "暂无数据" }}
                    rowClassName={(r) => (r.kind === "group" ? "font-bold" : "")}
                    columns={[
                        {
                            title: "项目",
                            width: 140,
                            render: (_, r) =>
                                r.kind === "group" ? (
                                    <span className="inline-flex items-center gap-1">
                                        <ChevronDownIcon className="text-[12px]" style={ICON_STYLE.muted} /> {r.groupName}
                                    </span>
                                ) : (
                                    <span className={r.item.isDiff ? "text-(--brand)" : undefined}>
                                        {r.item.isDiff ? "差异" : r.item.item}
                                    </span>
                                ),
                            onCell: (r) => (r.kind === "group" ? { colSpan: 6 } : {}),
                        },
                        {
                            title: "名称",
                            render: (_, r) => r.item.name,
                            onCell: (r) => (r.kind === "group" ? { colSpan: 0 } : {}),
                        },
                        {
                            title: "期初余额",
                            align: "right",
                            render: (_, r) => fmtAmount(r.item.opening),
                            onCell: (r) => (r.kind === "group" ? { colSpan: 0 } : {}),
                        },
                        {
                            title: "借方",
                            align: "right",
                            render: (_, r) => fmtAmount(r.item.debit),
                            onCell: (r) => (r.kind === "group" ? { colSpan: 0 } : {}),
                        },
                        {
                            title: "贷方",
                            align: "right",
                            render: (_, r) => fmtAmount(r.item.credit),
                            onCell: (r) => (r.kind === "group" ? { colSpan: 0 } : {}),
                        },
                        {
                            title: "余额",
                            align: "right",
                            render: (_, r) => fmtAmount(r.item.balance),
                            onCell: (r) => (r.kind === "group" ? { colSpan: 0 } : {}),
                        },
                    ]}
                />
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 折旧汇总表（主流软件：按部门 / 类别分组 + 合计） ---------- */

export function AssetDepSummary() {
    const { token, accountSetId } = useAccountContext();
    const { period, stepper } = usePeriodStepper();
    const [tab, setTab] = useState(0);
    const [rows, setRows] = useState<DepreciationSummaryRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);
    const byCategory = tab === 1;

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setRows(
                await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsDepreciationSummaryGet({
                    accountSetId,
                    period: period.period,
                    byCategory,
                }),
            );
            setError(null);
        } catch (e) {
            setRows([]);
            setError(await apiErrorMessage(e, "加载折旧汇总失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, period.period, byCategory]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const sum = (pick: (r: DepreciationSummaryRowDto) => number | undefined) => rows.reduce((acc, r) => acc + (pick(r) ?? 0), 0);
    const exportXlsx = async () => {
        if (!token || !accountSetId) {
            return;
        }
        const err = await downloadBlob(
            `${assetBase(accountSetId)}/depreciation-summary/export?period=${period.period}&byCategory=${byCategory}`,
            token,
            `折旧汇总表_${period.period}.xlsx`,
        );
        if (err) {
            setToast(err);
        }
    };

    const cols: Col[] = [
        { key: "group", title: byCategory ? "资产类别" : "使用部门" },
        { key: "count", title: "资产数", align: "right", width: "90px" },
        { key: "origin", title: "资产原值", align: "right" },
        { key: "dep", title: "本期折旧", align: "right" },
        { key: "year", title: "本年累计折旧", align: "right" },
        { key: "total", title: "累计折旧", align: "right" },
        { key: "net", title: "资产净值", align: "right" },
    ];
    const dataRows = rows.map((r) => ({
        group: r.groupName ?? "",
        count: `${r.assetCount ?? 0}`,
        origin: fmtAmount(r.originValue),
        dep: fmtAmount(r.periodDepreciation),
        year: fmtAmount(r.yearAccumulated),
        total: fmtAmount(r.totalAccumulated),
        net: fmtAmount(r.netValue),
    }));
    if (rows.length > 0) {
        dataRows.push({
            group: "合计",
            count: `${sum((r) => r.assetCount)}`,
            origin: fmtAmount(sum((r) => r.originValue)),
            dep: fmtAmount(sum((r) => r.periodDepreciation)),
            year: fmtAmount(sum((r) => r.yearAccumulated)),
            total: fmtAmount(sum((r) => r.totalAccumulated)),
            net: fmtAmount(sum((r) => r.netValue)),
        });
    }
    return (
        <Page tabs={["按使用部门汇总", "按资产类别汇总"]} active={tab} onTabChange={setTab}>
            <ToolRow
                left={<PeriodStepper {...stepper} />}
                right={
                    <>
                        <ExportBtn onClick={() => void exportXlsx()} title="导出折旧汇总表为 .xlsx">
                            导出
                        </ExportBtn>
                        <PrintBtn
                            onClick={() => void printAssetSheet(token, accountSetId, `/depreciation-summary/pdf?period=${period.period}&byCategory=${byCategory}`, setToast)}
                            title="打印折旧汇总表（后端生成 PDF）"
                        >
                            打印
                        </PrintBtn>
                        <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={dataRows}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={rows.length} />
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 资产变动表（跨资产全类型变动，主流记账软件「资产变动表」） ---------- */

export function AssetChangeLedgerPage() {
    const { token, accountSetId } = useAccountContext();
    const { period } = usePeriodStepper();
    const [range, setRange] = useState({ start: "", end: "" });
    const [rows, setRows] = useState<AssetChangeLedgerRowDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    // 默认查本年前 12 个月（主流软件口径：变动表按起止期间查询）。
    const startPeriod = Number(range.start) || period.year * 100 + 1;
    const endPeriod = Number(range.end) || period.period;

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setRows(
                await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsChangeLedgerGet({
                    accountSetId,
                    startPeriod,
                    endPeriod,
                }),
            );
            setError(null);
        } catch (e) {
            setRows([]);
            setError(await apiErrorMessage(e, "加载资产变动表失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, startPeriod, endPeriod]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const cols: Col[] = [
        { key: "period", title: "会计期间", width: "100px" },
        { key: "code", title: "资产编号", width: "110px" },
        { key: "name", title: "资产名称", width: "160px" },
        { key: "category", title: "资产类别", width: "130px" },
        { key: "kind", title: "变动类型", width: "110px" },
        { key: "before", title: "变更前", width: "140px" },
        { key: "after", title: "变更后", width: "140px" },
        { key: "amount", title: "变动金额", align: "right", width: "120px" },
        { key: "voucher", title: "关联凭证", width: "110px" },
    ];
    return (
        <Page>
            <ToolRow
                left={
                    <span className="flex items-center gap-2 text-[13px]">
                        <TextInput value={range.start} onChange={(v) => setRange({ ...range, start: v })} placeholder="202601" className="w-[90px]" />
                        <span className="text-(--muted-foreground)">至</span>
                        <TextInput value={range.end} onChange={(v) => setRange({ ...range, end: v })} placeholder={String(period.period)} className="w-[90px]" />
                    </span>
                }
                right={
                    <>
                        <ExportBtn
                            onClick={() =>
                                void (async () => {
                                    if (!token || !accountSetId) {
                                        return;
                                    }
                                    const err = await downloadBlob(
                                        `${assetBase(accountSetId)}/change-ledger/export?startPeriod=${startPeriod}&endPeriod=${endPeriod}`,
                                        token,
                                        `资产变动表_${startPeriod}-${endPeriod}.xlsx`,
                                    );
                                    if (err) {
                                        setToast(err);
                                    }
                                })()
                            }
                            title="导出资产变动表为 .xlsx"
                        >
                            导出
                        </ExportBtn>
                        <PrintBtn
                            onClick={() => void printAssetSheet(token, accountSetId, `/change-ledger/pdf?startPeriod=${startPeriod}&endPeriod=${endPeriod}`, setToast)}
                            title="打印资产变动表（后端生成 PDF）"
                        >
                            打印
                        </PrintBtn>
                        <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={rows.map((r) => ({
                        period: r.period ?? "",
                        code: r.assetCode,
                        name: r.assetName,
                        category: r.categoryName,
                        kind: r.kindText,
                        before: r.before ?? "",
                        after: r.after ?? "",
                        amount: r.amount != null ? fmtAmount(r.amount) : "",
                        voucher: r.voucherText ?? "",
                    }))}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={rows.length} />
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 资产盘点（主流软件：盘点单列表 + 明细录入 + 差异处理） ---------- */

export function AssetInventoryPage() {
    const { token, accountSetId } = useAccountContext();
    const { period } = usePeriodStepper();
    const [list, setList] = useState<AssetInventoryDto[]>([]);
    const [detail, setDetail] = useState<AssetInventoryDto | null>(null);
    const [loading, setLoading] = useState(false);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);
    const [createOpen, setCreateOpen] = useState(false);
    const [gainOpen, setGainOpen] = useState(false);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            return;
        }
        setLoading(true);
        try {
            setList(await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsInventoriesGet({ accountSetId }));
            setError(null);
        } catch (e) {
            setList([]);
            setError(await apiErrorMessage(e, "加载盘点单失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const openDetail = async (id: string) => {
        if (!token || !accountSetId) {
            return;
        }
        try {
            setDetail(await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsInventoriesIdGet({ accountSetId, id }));
        } catch (e) {
            setToast(await apiErrorMessage(e, "加载盘点明细失败。"));
        }
    };

    const recordLine = async (line: AssetInventoryLineDto, result: number) => {
        if (!token || !accountSetId || !detail?.id || busy) {
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            await api.accountsetsAccountSetIdFixedassetsInventoriesIdLinesLineIdPut({
                accountSetId,
                id: detail.id,
                lineId: line.id ?? "",
                updateInventoryLineRequest: { result, note: line.note ?? null },
            });
            await openDetail(detail.id);
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "录入盘点结果失败。"));
        } finally {
            setBusy(false);
        }
    };

    const processDiffs = async () => {
        if (!token || !accountSetId || !detail?.id || busy) {
            return;
        }
        const pending = (detail.lines ?? []).filter((l) => (l.result === 3 || l.result === 4) && !l.processed);
        if (pending.length === 0) {
            setToast("没有待处理的盘盈 / 盘亏明细。");
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            const r = await api.accountsetsAccountSetIdFixedassetsInventoriesIdProcessPost({
                accountSetId,
                id: detail.id,
                processInventoryDiffRequest: { lineIds: pending.map((l) => l.id ?? "") },
            });
            setToast(`已处理 ${r.handled ?? 0} 条差异${r.messages?.length ? "：" + r.messages.join("；") : "。"}`);
            await openDetail(detail.id);
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "差异处理失败。"));
        } finally {
            setBusy(false);
        }
    };

    const finish = async () => {
        if (!token || !accountSetId || !detail?.id || busy) {
            return;
        }
        setBusy(true);
        try {
            const api = new FixedAssetsApi(apiConfig(token));
            await api.accountsetsAccountSetIdFixedassetsInventoriesIdFinishPost({ accountSetId, id: detail.id });
            await openDetail(detail.id);
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "完成盘点失败。"));
        } finally {
            setBusy(false);
        }
    };

    const remove = async (id: string) => {
        if (!token || !accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsInventoriesIdDelete({ accountSetId, id });
            if (detail?.id === id) {
                setDetail(null);
            }
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "删除盘点单失败。"));
        } finally {
            setBusy(false);
        }
    };

    if (detail) {
        const lines = detail.lines ?? [];
        const finished = detail.status === 2;
        const pendingDiff = lines.filter((l) => (l.result === 3 || l.result === 4) && !l.processed).length;
        return (
            <Page>
                <ToolRow
                    left={
                        <span className="flex items-center gap-3 text-[13px]">
                            <span
                                className="cursor-pointer text-(--brand) hover:underline"
                                onClick={() => setDetail(null)}
                            >
                                ← 返回列表
                            </span>
                            <span className="font-medium">{detail.title}</span>
                            <span className="text-(--muted-foreground)">{detail.period}</span>
                            <span className="text-(--muted-foreground)">{detail.statusText}</span>
                        </span>
                    }
                    right={
                        <>
                            {!finished && (
                                <>
                                    <Btn onClick={() => setGainOpen(true)}>登记盘盈</Btn>
                                    <Btn onClick={() => void processDiffs()} variant={busy || pendingDiff === 0 ? "disabled" : "plain"}>
                                        处理差异{pendingDiff > 0 ? `（${pendingDiff}）` : ""}
                                    </Btn>
                                    <Btn onClick={() => void finish()} variant={busy ? "disabled" : "primary"}>
                                        完成盘点
                                    </Btn>
                                </>
                            )}
                            <ExportBtn
                                onClick={() =>
                                    void (async () => {
                                        if (!token || !accountSetId) {
                                            return;
                                        }
                                        const err = await downloadBlob(
                                            `${assetBase(accountSetId)}/inventories/${detail.id}/export`,
                                            token,
                                            `${detail.title ?? "盘点单"}.xlsx`,
                                        );
                                        if (err) {
                                            setToast(err);
                                        }
                                    })()
                                }
                                title="导出盘点单为 .xlsx"
                            >
                                导出
                            </ExportBtn>
                        </>
                    }
                />
                <div className="flex-1 px-4">
                    <Table
                        cols={[
                            { key: "code", title: "资产编号", width: "110px" },
                            { key: "name", title: "资产名称", width: "160px" },
                            { key: "model", title: "规格型号", width: "120px" },
                            { key: "dept", title: "使用部门", width: "110px" },
                            { key: "location", title: "存放地点", width: "120px" },
                            { key: "book", title: "账面状态", width: "90px" },
                            { key: "result", title: "实盘结果", width: "90px" },
                            { key: "note", title: "备注" },
                            { key: "ops", title: "操作", width: "150px" },
                        ]}
                        rows={lines.map((l) => ({
                            code: l.code ?? "",
                            name: l.name,
                            model: l.model ?? "",
                            dept: l.dept ?? "",
                            location: l.location ?? "",
                            book: l.bookStatusText,
                            result: (
                                <span className={l.result === 3 || l.result === 4 ? "text-(--danger)" : ""}>
                                    {l.resultText ?? INV_RESULT_LABELS[l.result ?? 1]}
                                    {l.processed ? "（已处理）" : ""}
                                </span>
                            ),
                            note: l.note ?? "",
                            ops: finished ? (
                                <span className="text-(--muted-foreground)">—</span>
                            ) : (
                                <span className="flex gap-2">
                                    <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => void recordLine(l, 2)}>
                                        正常
                                    </span>
                                    <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => void recordLine(l, 3)}>
                                        盘亏
                                    </span>
                                    {l.assetId == null && (
                                        <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => void recordLine(l, 4)}>
                                            盘盈确认
                                        </span>
                                    )}
                                </span>
                            ),
                        }))}
                        empty={<EmptyTip />}
                    />
                </div>
                <Pager total={lines.length} />
                {gainOpen && (
                    <InventoryGainDialog
                        onClose={() => setGainOpen(false)}
                        onSubmit={async (payload) => {
                            if (!token || !accountSetId || !detail.id) {
                                return;
                            }
                            await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsInventoriesIdGainsPost({
                                accountSetId,
                                id: detail.id,
                                addInventoryGainCandidateRequest: payload,
                            });
                            await openDetail(detail.id);
                            await reload();
                        }}
                    />
                )}
                {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            </Page>
        );
    }

    const cols: Col[] = [
        { key: "title", title: "盘点单名称" },
        { key: "period", title: "盘点期间", width: "110px" },
        { key: "status", title: "状态", width: "100px" },
        { key: "initiator", title: "盘点人", width: "100px" },
        { key: "lines", title: "明细数", align: "right", width: "90px" },
        { key: "diff", title: "差异数", align: "right", width: "90px" },
        { key: "created", title: "创建时间", width: "160px" },
        { key: "ops", title: "操作", width: "140px" },
    ];
    return (
        <Page>
            <ToolRow
                left={<span className="text-[15px] font-medium">资产盘点</span>}
                right={
                    <>
                        <Btn variant="primary" onClick={() => setCreateOpen(true)}>
                            新建盘点
                        </Btn>
                        <span className="cursor-pointer" onClick={() => void reload()} title="刷新">
                            <RefreshIcon />
                        </span>
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={list.map((s) => ({
                        title: s.title,
                        period: `${s.period ?? ""}`,
                        status: s.statusText,
                        initiator: s.initiator ?? "",
                        lines: `${s.lineCount ?? 0}`,
                        diff: <span className={s.diffCount ? "text-(--danger)" : ""}>{s.diffCount ?? 0}</span>,
                        created: s.createdAt ? new Date(s.createdAt).toLocaleString("zh-CN", { hour12: false }) : "",
                        ops: (
                            <span className="flex gap-2">
                                <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => void openDetail(s.id ?? "")}>
                                    {s.status === 2 ? "查看" : "进入盘点"}
                                </span>
                                <span className="cursor-pointer text-[13px] text-(--danger) hover:underline" onClick={() => void remove(s.id ?? "")}>
                                    删除
                                </span>
                            </span>
                        ),
                    }))}
                    empty={<EmptyTip />}
                />
            </div>
            <Pager total={list.length} />
            {createOpen && accountSetId && (
                <InventoryCreateDialog
                    defaultPeriod={period.period}
                    onClose={() => setCreateOpen(false)}
                    onSubmit={async (payload) => {
                        if (!token || !accountSetId) {
                            return;
                        }
                        await new FixedAssetsApi(apiConfig(token)).accountsetsAccountSetIdFixedassetsInventoriesPost({
                            accountSetId,
                            createAssetInventoryRequest: payload,
                        });
                        await reload();
                    }}
                />
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/** 新建盘点单：标题 + 期间 + 可选部门 / 地点筛选。 */
function InventoryCreateDialog(props: {
    defaultPeriod: number;
    onClose: () => void;
    onSubmit: (payload: { title: string; period: number; deptFilter?: string | null; locationFilter?: string | null; remark?: string | null; initiator?: string | null }) => Promise<void>;
}) {
    const { defaultPeriod, onClose, onSubmit } = props;
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [title, setTitle] = useState(`${defaultPeriod} 资产盘点`);
    const [period, setPeriod] = useState(String(defaultPeriod));
    const [dept, setDept] = useState("");
    const [location, setLocation] = useState("");

    const submit = async () => {
        if (busy) {
            return;
        }
        if (!title.trim()) {
            setToast("请填写盘点单名称。");
            return;
        }
        setBusy(true);
        try {
            await onSubmit({
                title: title.trim(),
                period: Number(period),
                deptFilter: dept.trim() || null,
                locationFilter: location.trim() || null,
            });
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "创建盘点单失败"));
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title="新建盘点"
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void submit()}>
                        创建
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-4 py-2">
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">盘点单名称：</span>
                    <TextInput value={title} onChange={setTitle} placeholder="如 202601 全面盘点" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">盘点期间：</span>
                    <TextInput value={period} onChange={setPeriod} placeholder="202601" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">按部门筛选：</span>
                    <TextInput value={dept} onChange={setDept} placeholder="选填，仅盘点该部门资产" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">按存放地点：</span>
                    <TextInput value={location} onChange={setLocation} placeholder="选填" />
                </label>
                <p className="pl-[118px] text-[12.5px] text-(--muted-foreground)">创建后自动按筛选生成在册资产明细，进入盘点单逐台录入实盘结果。</p>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}

/** 登记盘盈候选（先入账外资产，处理差异时建卡）。 */
function InventoryGainDialog(props: {
    onClose: () => void;
    onSubmit: (payload: { name: string; model?: string | null; dept?: string | null; location?: string | null }) => Promise<void>;
}) {
    const { onClose, onSubmit } = props;
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [name, setName] = useState("");
    const [model, setModel] = useState("");
    const [dept, setDept] = useState("");
    const [location, setLocation] = useState("");

    const submit = async () => {
        if (busy) {
            return;
        }
        if (!name.trim()) {
            setToast("请填写盘盈资产名称。");
            return;
        }
        setBusy(true);
        try {
            await onSubmit({ name: name.trim(), model: model.trim() || null, dept: dept.trim() || null, location: location.trim() || null });
            onClose();
        } catch (e) {
            setToast(await apiErrorMessage(e, "登记盘盈失败"));
        } finally {
            setBusy(false);
        }
    };

    return (
        <Dialog
            title="登记盘盈资产"
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Btn variant={busy ? "disabled" : "primary"} onClick={() => void submit()}>
                        登记
                    </Btn>
                    <Btn onClick={onClose}>取消</Btn>
                </div>
            }
        >
            <div className="flex flex-col gap-4 py-2">
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">资产名称：</span>
                    <TextInput value={name} onChange={setName} placeholder="必填" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text(--muted-foreground)">规格型号：</span>
                    <TextInput value={model} onChange={setModel} placeholder="选填" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">使用部门：</span>
                    <TextInput value={dept} onChange={setDept} placeholder="选填" />
                </label>
                <label className="flex items-center gap-3 text-[13px]">
                    <span className="w-[110px] shrink-0 text-right text-(--muted-foreground)">存放地点：</span>
                    <TextInput value={location} onChange={setLocation} placeholder="选填" />
                </label>
                <p className="pl-[118px] text-[12.5px] text-(--muted-foreground)">登记后在「处理差异」时建卡并写入「新增资产」变更记录。</p>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Dialog>
    );
}
