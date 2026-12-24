/**
 * 复刻区设置模块：
 * - 币别 / 凭证字 / 凭证模板：已接真实后端（CRUD，弹窗为真输入控件）。
 * - 操作日志：已接查询接口（日期/关键字筛选生效）。重新初始化：已接清空接口（高危，勾选风险确认后按账套名执行）。
 * - 权限设置：已接后端（账套成员与角色，创建者保护 / 启停用 / 增删改）。
 * - 老板看账：已接后端财务概要（本期 / 本年累计 / 同比 / 环比 + 经营解读）。
 * - 旧账导入：科目余额表导入已接后端（模板下载 / 借贷两列或单列余额 + 方向 / 试算平衡）。
 * - 关联云发票 / 关联进销存 / 在线导账 / 导账工具：外部平台对接能力，保留复刻占位。
 * - 备份恢复：备份数据包（整账套 JSON 导出 + 恢复）、归档Excel / 归档PDF（PaperSharp）、
 *   审计对接一键提取（多页签取数包）均已接后端；文件下载中心暂未接入文件存储，保留占位。
 * - 账套 / 科目 / 期初 / 辅助核算：能力引导页（真实管理走既有页面或后续迭代）。
 * 视觉遵循全站统一「云财蓝」：主色 #273cf3、slate 灰阶文字、白卡，控件一律用 ./components/ui 基元。
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, AutoComplete, Checkbox, Drawer, Dropdown, Form, Input, InputNumber, Select as AntSelect, Table as AntTable } from "antd";
import { ChevronRightIcon, ErrorCircleFilledIcon, LockOnIcon } from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet, useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { usePermissions } from "@/accountSets/PermissionsContext";
import {
    AccountsApi,
    CurrenciesApi,
    MembersApi,
    OperationLogsApi,
    InvitationsApi,
    ReinitApi,
    ReportsApi,
    RolesApi,
    VoucherTemplatesApi,
    VoucherWordsApi,
    type AccountDto,
    type AccountSetMemberDto,
    type AccountSetRoleDto,
    type AccountSetInvitationDto,
    type CreateInvitationRequest,
    type BackupRestoreResultDto,
    type CurrencyDto,
    type FinancialSummaryDto,
    type OpeningBalanceImportResultDto,
    type OperationLogDto,
    type PermissionModuleDto,
    type SaveAccountSetMemberRequest,
    type SaveAccountSetRoleRequest,
    type SaveCurrencyRequest,
    type SaveVoucherTemplateLineRequest,
    type SaveVoucherWordRequest,
    type VoucherTemplateDto,
    type VoucherTemplateImportResultDto,
    type VoucherWordDto,
} from "@/apis-gen";
import { StatusPill } from "@/components/page/status-pill";
import { apiConfig, apiConfigWithHeaders, apiErrorMessage } from "@/lib/api-client";
import { fetchPeriodRates } from "@/api/currency-rates";
import { useStepUp } from "@/lib/step-up";

import {
    Btn,

    ExportBtn,
    CheckBox,
    DateInput,
    Dialog,
    EmptyTip,
    LinkAction,
    Page,
    Pager,
    PeriodStepper,
    Select,
    RefreshIcon,
    Table,
    TextInput,
    Toast,
    ToolRow,
    WipBtn,
    WipNotice,
    WipTag,
} from "./components/ui";
import type { Col, Row } from "./components/ui";

/** 账套上下文：id / token。 */
function useAccountContext() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    return { accountSetId, token };
}

/* ---------- 币别（已接后端） ---------- */

/** 常用币别字典：新增时从下拉里选，选中自动带出名称；也允许直接录入表外代码。 */
const CURRENCY_PRESETS: Array<{ code: string; name: string }> = [
    { code: "USD", name: "美元" },
    { code: "EUR", name: "欧元" },
    { code: "JPY", name: "日元" },
    { code: "HKD", name: "港币" },
    { code: "GBP", name: "英镑" },
    { code: "AUD", name: "澳大利亚元" },
    { code: "NZD", name: "新西兰元" },
    { code: "SGD", name: "新加坡元" },
    { code: "CHF", name: "瑞士法郎" },
    { code: "CAD", name: "加拿大元" },
    { code: "KRW", name: "韩元" },
    { code: "RUB", name: "俄罗斯卢布" },
    { code: "THB", name: "泰铢" },
    { code: "MYR", name: "马来西亚林吉特" },
    { code: "IDR", name: "印度尼西亚卢比" },
    { code: "INR", name: "印度卢比" },
    { code: "PHP", name: "菲律宾比索" },
    { code: "VND", name: "越南盾" },
    { code: "TWD", name: "新台币" },
    { code: "MOP", name: "澳门元" },
    { code: "SEK", name: "瑞典克朗" },
    { code: "DKK", name: "丹麦克朗" },
    { code: "NOK", name: "挪威克朗" },
    { code: "PLN", name: "波兰兹罗提" },
    { code: "HUF", name: "匈牙利福林" },
    { code: "TRY", name: "新土耳其里拉" },
    { code: "AED", name: "阿联酋迪拉姆" },
    { code: "SAR", name: "沙特里亚尔" },
    { code: "ZAR", name: "南非兰特" },
    { code: "BRL", name: "巴西雷亚尔" },
    { code: "MXN", name: "墨西哥比索" },
    { code: "EGP", name: "埃及镑" },
];

/** 折算方式取值，与后端 CurrencyConvertType 一致。 */
const CONVERT_TYPES = [
    { value: "1", label: "原币*汇率=本位币" },
    { value: "2", label: "原币/汇率=本位币" },
];

/** 汇率行情来源提示（弹窗底部）。 */
function RateSourceHint() {
    return (
        <div className="flex items-start gap-2 pt-1 text-[12.5px] leading-5 text-(--muted-foreground)">
            <ErrorCircleFilledIcon style={{ color: "var(--warn-icon)" }} className="mt-[3px] shrink-0 text-[13px]" />
            <span>
                1.中国外汇交易中心：
                <a
                    className="ml-1 text-(--brand) hover:underline"
                    href="https://www.chinamoney.com.cn/chinese/bkccpr/?tab=2"
                    target="_blank"
                    rel="noreferrer"
                >
                    https://www.chinamoney.com.cn/chinese/bkccpr/?tab=2
                </a>
            </span>
        </div>
    );
}

export function Currency() {
    const { accountSetId, token } = useAccountContext();
    const [rows, setRows] = useState<CurrencyDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [editing, setEditing] = useState<CurrencyDto | null>(null);
    const [formOpen, setFormOpen] = useState(false);
    const [form] = Form.useForm();
    const [pendingDelete, setPendingDelete] = useState<CurrencyDto | null>(null);
    const [fetching, setFetching] = useState(false);
    const period = useDefaultAccountingPeriod();

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        setError(null);
        try {
            setRows(await new CurrenciesApi(apiConfig(token)).accountsetsAccountSetIdCurrenciesGet({ accountSetId }));
        } catch (err) {
            setError(await apiErrorMessage(err, "加载币别失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void load();
    }, [load]);

    /** 取当期央行中间价并覆盖写入各外币汇率，完成后刷新列表。 */
    async function fetchRates() {
        if (!accountSetId || fetching) return;
        setFetching(true);
        try {
            const res = await fetchPeriodRates(accountSetId, period.year * 100 + period.month, token);
            const updated = res.updated.length;
            const skipped = res.skipped.length;
            setToast(`已取 ${res.quoteDate} 中间价：更新 ${updated} 个币别${skipped ? `，跳过 ${skipped} 个（中间价未覆盖）` : ""}。`);
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "获取央行中间价失败，请稍后重试或手工录入汇率。"));
        } finally {
            setFetching(false);
        }
    }

    function openCreate() {
        setEditing(null);
        form.setFieldsValue({ code: "", name: "", rate: 1, convertType: 1, isBase: false });
        setFormOpen(true);
    }

    function openEdit(c: CurrencyDto) {
        setEditing(c);
        form.setFieldsValue({ code: c.code, name: c.name, rate: c.rate, convertType: c.convertType ?? 1, isBase: c.isBase });
        setFormOpen(true);
    }

    /** 选币别代码：命中字典时顺手带出中文名称，用户仍可再改。 */
    function setCode(code: string) {
        const preset = CURRENCY_PRESETS.find((p) => p.code === code.toUpperCase());
        const prevName = String(form.getFieldValue("name") ?? "");
        form.setFieldsValue({ code: code.toUpperCase(), name: preset && !prevName ? preset.name : prevName });
    }

    async function submit() {
        const v = await form.validateFields().catch(() => null);
        if (!v) return;
        const payload: SaveCurrencyRequest = {
            code: String(v.code).trim(),
            name: String(v.name).trim(),
            rate: Number(v.rate),
            convertType: Number(v.convertType),
            isBase: !!v.isBase,
        };
        try {
            const api = new CurrenciesApi(apiConfig(token));
            if (editing) await api.accountsetsAccountSetIdCurrenciesIdPut({ accountSetId, id: editing.id ?? "", saveCurrencyRequest: payload });
            else await api.accountsetsAccountSetIdCurrenciesPost({ accountSetId, saveCurrencyRequest: payload });
            setFormOpen(false);
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存币别失败。"));
        }
    }

    /** 删除前先弹确认对话框（替代原生 window.confirm），确认后才调用删除接口。 */
    function remove(c: CurrencyDto) {
        setPendingDelete(c);
    }

    async function confirmRemove() {
        if (!pendingDelete) return;
        try {
            await new CurrenciesApi(apiConfig(token)).accountsetsAccountSetIdCurrenciesIdDelete({ accountSetId, id: pendingDelete.id ?? "" });
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "删除币别失败。"));
        } finally {
            setPendingDelete(null);
        }
    }

    const cols: Col[] = [
        { key: "code", title: "币别", width: "120px" },
        { key: "name", title: "币别名称", width: "160px" },
        { key: "convertText", title: "折算方式", width: "180px", render: (r) => (r.convertText as string) || CONVERT_TYPES[0].label },
        { key: "rate", title: "汇率", width: "100px", align: "right" },
        { key: "local", title: "是否本位币", width: "120px", render: (_, i) => (rows[i]?.isBase ? "是" : "否") },
        {
            key: "ops",
            title: "操作", fixed: "right",
            width: "120px",
            render: (_, i) => {
                const c = rows[i];
                return (
                    <span className="flex gap-2">
                        <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => openEdit(c)}>编辑</span>
                        <LinkAction danger onClick={() => remove(c)}>删除</LinkAction>
                    </span>
                );
            },
        },
    ];
    return (
        <Page>
            <div className="mx-auto max-w-[1090px] w-full px-4">
                <ToolRow
                    left={
                        <span className="flex gap-2">
                            <Btn variant="primary" onClick={openCreate}>新增</Btn>
                            <Btn onClick={() => void fetchRates()} disabled={fetching}>{fetching ? "取数中…" : "取当期中间价"}</Btn>
                        </span>
                    }
                    right={<RefreshIcon onClick={() => void load()} />}
                />
                {error && <div className="px-3 py-2 text-[13px] text-(--danger)">{error}</div>}
                <Table cols={cols} rows={rows as unknown as Row[]} empty={loading ? undefined : <EmptyTip />} />
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            {formOpen && (
                <Dialog
                    title={editing ? "修改币别" : "新增币别"}
                    width={560}
                    onClose={() => setFormOpen(false)}
                    footer={
                        <>
                            <Btn variant="primary" onClick={() => void submit()}>确定</Btn>
                            <Btn onClick={() => setFormOpen(false)}>取消</Btn>
                        </>
                    }
                >
                    <Form form={form} layout="vertical" className="py-2">
                        <Form.Item label="币别" name="code" rules={[{ required: true, whitespace: true, message: "请填写币别代码" }]}>
                            <AutoComplete
                                placeholder="选择/录入币别编码"
                                onChange={setCode}
                                options={CURRENCY_PRESETS.map((p) => ({ value: p.code, label: `${p.code}（${p.name}）` }))}
                            />
                        </Form.Item>
                        <Form.Item label="名称" name="name" rules={[{ required: true, whitespace: true, message: "请填写币别名称" }]}>
                            <Input placeholder="示例：美元" />
                        </Form.Item>
                        <Form.Item label="折算方式" name="convertType">
                            <AntSelect options={CONVERT_TYPES.map((o) => ({ value: Number(o.value), label: o.label }))} />
                        </Form.Item>
                        <Form.Item label="汇率" name="rate" rules={[{ required: true, message: "请填写汇率" }, { validator: (_, v) => (Number(v) > 0 ? Promise.resolve() : Promise.reject(new Error("汇率必须大于零"))) }]}>
                            <InputNumber className="w-full" min={0} placeholder="示例：7.1800" />
                        </Form.Item>
                        <Form.Item name="isBase" valuePropName="checked" noStyle>
                            <Checkbox>设为本位币</Checkbox>
                        </Form.Item>
                        <RateSourceHint />
                    </Form>
                </Dialog>
            )}
            {pendingDelete && (
                <Dialog
                    title="删除币别"
                    onClose={() => setPendingDelete(null)}
                    footer={
                        <>
                            <Btn variant="primary" onClick={() => void confirmRemove()}>确定</Btn>
                            <Btn onClick={() => setPendingDelete(null)}>取消</Btn>
                        </>
                    }
                >
                    <div className="py-1 text-[13px] text-(--foreground)">确定删除币别「{pendingDelete.name}」吗？</div>
                </Dialog>
            )}
        </Page>
    );
}

/* ---------- 凭证字（已接后端） ---------- */

export function VoucherWord() {
    const { accountSetId, token } = useAccountContext();
    const [rows, setRows] = useState<VoucherWordDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [editing, setEditing] = useState<VoucherWordDto | null>(null);
    const [formOpen, setFormOpen] = useState(false);
    const [form] = Form.useForm();

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        setError(null);
        try {
            setRows(await new VoucherWordsApi(apiConfig(token)).accountsetsAccountSetIdVoucherwordsGet({ accountSetId }));
        } catch (err) {
            setError(await apiErrorMessage(err, "加载凭证字失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void load();
    }, [load]);

    function openCreate() {
        setEditing(null);
        form.setFieldsValue({ word: "", printTitle: "", isDefault: false });
        setFormOpen(true);
    }

    function openEdit(w: VoucherWordDto) {
        setEditing(w);
        form.setFieldsValue({ word: w.word, printTitle: w.printTitle, isDefault: w.isDefault });
        setFormOpen(true);
    }

    async function submit() {
        const v = await form.validateFields().catch(() => null);
        if (!v) return;
        const payload: SaveVoucherWordRequest = { word: String(v.word).trim(), printTitle: String(v.printTitle ?? "").trim(), isDefault: !!v.isDefault };
        try {
            const api = new VoucherWordsApi(apiConfig(token));
            if (editing) await api.accountsetsAccountSetIdVoucherwordsIdPut({ accountSetId, id: editing.id ?? "", saveVoucherWordRequest: payload });
            else await api.accountsetsAccountSetIdVoucherwordsPost({ accountSetId, saveVoucherWordRequest: payload });
            setFormOpen(false);
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存凭证字失败。"));
        }
    }

    async function remove(w: VoucherWordDto) {
        if (!window.confirm(`确定删除凭证字「${w.word}」吗？`)) return;
        try {
            await new VoucherWordsApi(apiConfig(token)).accountsetsAccountSetIdVoucherwordsIdDelete({ accountSetId, id: w.id ?? "" });
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "删除凭证字失败。"));
        }
    }

    const cols: Col[] = [
        { key: "word", title: "凭证字", width: "120px" },
        { key: "title", title: "打印标题", width: "160px" },
        { key: "def", title: "是否默认", width: "120px" },
        {
            key: "ops",
            title: "操作", fixed: "right",
            width: "120px",
            render: (_, i) => {
                const w = rows[i];
                return (
                    <span className="flex gap-2">
                        <span className="cursor-pointer text-[13px] text-(--brand) hover:underline" onClick={() => openEdit(w)}>编辑</span>
                        <LinkAction danger onClick={() => void remove(w)}>删除</LinkAction>
                    </span>
                );
            },
        },
    ];
    return (
        <Page>
            <div className="mx-auto max-w-[1090px] w-full px-4">
                <ToolRow left={<Btn variant="primary" onClick={openCreate}>新增</Btn>} right={<RefreshIcon />} />
                {error && <div className="px-3 py-2 text-[13px] text-(--danger)">{error}</div>}
                <Table
                    cols={cols}
                    rows={rows.map((w) => ({ word: w.word, title: w.printTitle, def: w.isDefault ? "是" : "否" }))}
                    empty={loading ? undefined : <EmptyTip />}
                />
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            {formOpen && (
                <Dialog
                    title={editing ? "修改凭证字" : "新增凭证字"}
                    onClose={() => setFormOpen(false)}
                    footer={
                        <>
                            <Btn variant="primary"  onClick={() => void submit()}>保存</Btn>
                            <Btn  onClick={() => setFormOpen(false)}>取消</Btn>
                        </>
                    }
                >
                    <Form form={form} layout="horizontal" labelAlign="right" labelCol={{ style: { width: 120 } }} wrapperCol={{ style: { width: 240 } }}>
                        <Form.Item label="凭证字" name="word" rules={[{ required: true, whitespace: true, message: "凭证字不能为空" }]}>
                            <Input placeholder="如 记、收、付" />
                        </Form.Item>
                        <Form.Item label="打印标题" name="printTitle" rules={[{ required: true, whitespace: true, message: "请填写打印标题" }]}>
                            <Input placeholder="打印凭证时显示的标题" />
                        </Form.Item>
                        <Form.Item name="isDefault" valuePropName="checked" noStyle>
                            <Checkbox className="ml-[120px]">设为默认凭证字</Checkbox>
                        </Form.Item>
                    </Form>
                </Dialog>
            )}
        </Page>
    );
}

/* ---------- 凭证模板（已接后端：CRUD + xlsx 导入导出） ---------- */

/** 金额分位刻度（亿…分），对应 11 位金额栏。 */
const AMOUNT_SCALE = ["亿", "千", "百", "十", "万", "千", "百", "十", "元", "角", "分"];

/** 11 位金额分位占位格（凭证模板预览用，金额录入尚未开放）。 */
function AmountSlots() {
    return (
        <div className="flex overflow-hidden rounded border border-(--border)">
            {AMOUNT_SCALE.map((_, i) => (
                <span key={i} className="h-[28px] w-[20px] border-r border-(--border) last:border-r-0" />
            ))}
        </div>
    );
}

/** 金额列表头：标题 + 11 位刻度。 */
function AmountHeader({ title }: { title: string }) {
    return (
        <span className="flex flex-col items-center leading-tight">
            <span>{title}</span>
            <span className="text-[10px] font-normal text-(--muted-foreground)">{AMOUNT_SCALE.join("")}</span>
        </span>
    );
}

/** 模板列表扁平化后的行模型：模板首行带模板名，末尾追加合计行。 */
type TemplateRow = {
    key: string;
    kind: "line" | "total";
    showTemplate: boolean;
    template: VoucherTemplateDto;
    templateName: string;
    templateType: string;
    summary: string;
    account: string;
    direction: string;
};

/** 模板类型选项（与后端 VoucherTemplateType 枚举一致：1 日常支出 / 2 采购 / 3 销售 / 4 其他）。 */
const TEMPLATE_TYPE_OPTIONS = [
    { value: "1", label: "日常支出" },
    { value: "2", label: "采购" },
    { value: "3", label: "销售" },
    { value: "4", label: "其他" },
];

export function VoucherTemplate() {
    const { accountSetId, token } = useAccountContext();
    const [templates, setTemplates] = useState<VoucherTemplateDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [accounts, setAccounts] = useState<AccountDto[]>([]);
    const [editor, setEditor] = useState<{ id: string | null; original: VoucherTemplateDto | null } | null>(null);
    const [tplForm] = Form.useForm();
    const lineValues = (Form.useWatch("lines", tplForm) as { summary?: string; accountId?: string; isDebit?: boolean }[] | undefined) ?? [];
    const [saving, setSaving] = useState(false);
    const [busy, setBusy] = useState(false);
    const [importResult, setImportResult] = useState<VoucherTemplateImportResultDto | null>(null);
    const importRef = useRef<HTMLInputElement>(null);

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        try {
            setTemplates(await new VoucherTemplatesApi(apiConfig(token)).accountsetsAccountSetIdVouchertemplatesGet({ accountSetId }));
        } catch (err) {
            setToast(await apiErrorMessage(err, "加载凭证模板失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void load();
    }, [load]);

    /** 科目选项：启用科目即可（模板允许非末级，制单时再落到末级）；补上已停用引用保住回显。 */
    const accountOptions = (() => {
        const opts = accounts
            .filter((a) => a.isEnabled !== false)
            .map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` }));
        const known = new Set(opts.map((o) => o.value));
        for (const l of lineValues) {
            if (l.accountId && !known.has(l.accountId)) {
                const a = accounts.find((x) => x.id === l.accountId);
                opts.push({ value: l.accountId, label: a ? `${a.code} ${a.name}（已停用）` : l.accountId });
                known.add(l.accountId);
            }
        }
        return opts;
    })();

    async function openCreate() {
        setAccounts(
            await new AccountsApi(apiConfig(token))
                .accountsetsAccountSetIdAccountsGet({ accountSetId })
                .catch(() => []),
        );
        setEditor({ id: null, original: null });
        tplForm.setFieldsValue({ name: "", type: "1", lines: [{ summary: "", accountId: "", isDebit: true }] });
    }

    async function openEdit(t: VoucherTemplateDto) {
        setAccounts(
            await new AccountsApi(apiConfig(token))
                .accountsetsAccountSetIdAccountsGet({ accountSetId })
                .catch(() => []),
        );
        setEditor({ id: t.id ?? null, original: t });
        tplForm.setFieldsValue({
            name: t.name ?? "",
            type: String(t.type ?? 1),
            lines: (t.lines ?? []).map((l) => ({
                summary: l.summary ?? "",
                accountId: l.accountId ?? "",
                isDebit: l.isDebit !== false,
            })),
        });
    }

    async function saveTemplate() {
        if (!editor || saving || busy) return;
        const v = await tplForm.validateFields().catch(() => null);
        if (!v) return;
        const name = String(v.name).trim();
        // 本页只编辑「名称 / 类型 / 行摘要 / 科目 / 方向」；智能匹配字段（摘要、方向、关键字、优先级、启用）
        // 与行的「取值来源 / 比例」必须从原模板带过来，否则保存会把发票 / 日记账智能匹配配置清空。
        const original = editor.original;
        const originalLines = original?.lines ?? [];
        const lines: SaveVoucherTemplateLineRequest[] = ((v.lines as { summary: string; accountId: string; isDebit: boolean }[]) ?? []).map((l, i) => ({
            summary: String(l.summary).trim(),
            accountId: l.accountId,
            isDebit: !!l.isDebit,
            valueSource: (originalLines[i]?.valueSource ?? 1) as SaveVoucherTemplateLineRequest["valueSource"],
            ratio: originalLines[i]?.ratio ?? 100,
        }));

        setSaving(true);
        try {
            const request = {
                name,
                type: Number(v.type) || 1,
                summary: original?.summary ?? null,
                direction: original?.direction ?? 0,
                summaryKeywords: original?.summaryKeywords ?? null,
                goodsKeywords: original?.goodsKeywords ?? null,
                partnerKeywords: original?.partnerKeywords ?? null,
                typeKeywords: original?.typeKeywords ?? null,
                priority: original?.priority ?? 100,
                isEnabled: original?.isEnabled ?? true,
                lines,
            };
            if (editor.id) {
                await new VoucherTemplatesApi(apiConfig(token)).accountsetsAccountSetIdVouchertemplatesIdPut({
                    accountSetId,
                    id: editor.id,
                    saveVoucherTemplateRequest: request,
                });
            } else {
                await new VoucherTemplatesApi(apiConfig(token)).accountsetsAccountSetIdVouchertemplatesPost({
                    accountSetId,
                    saveVoucherTemplateRequest: request,
                });
            }
            setEditor(null);
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存凭证模板失败。"));
        } finally {
            setSaving(false);
        }
    }

    async function remove(t: VoucherTemplateDto) {
        if (!window.confirm(`确定删除凭证模板「${t.name}」吗？`)) return;
        try {
            await new VoucherTemplatesApi(apiConfig(token)).accountsetsAccountSetIdVouchertemplatesIdDelete({ accountSetId, id: t.id ?? "" });
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "删除凭证模板失败。"));
        }
    }

    /** 导出全部凭证模板（一模板多行，可改完再导回）。 */
    async function exportTemplates() {
        if (!token || !accountSetId || busy) return;
        setBusy(true);
        try {
            const err = await settingsDownload(`/api/accountsets/${accountSetId}/vouchertemplates/export`, token, "凭证模板.xlsx");
            if (err) setToast(err);
        } finally {
            setBusy(false);
        }
    }

    /** 导入凭证模板：按模板名称分组，同名跳过。 */
    async function submitImport(file: File) {
        if (!token || !accountSetId || busy) return;
        setBusy(true);
        try {
            const res = await settingsUpload<VoucherTemplateImportResultDto>(`/api/accountsets/${accountSetId}/vouchertemplates/import`, token, file);
            if (res.error) setToast(res.error);
            else {
                setImportResult(res.data ?? null);
                await load();
            }
        } finally {
            setBusy(false);
        }
    }

    /** 模板列表扁平化：每个模板首行显示模板名与删除操作，末尾追加「合计」行。 */
    const templateRows: TemplateRow[] = templates.flatMap((t) => {
        const lines = t.lines ?? [];
        const rows: TemplateRow[] = lines.map((l, i) => ({
            key: `${t.id ?? "t"}-${l.id ?? i}`,
            kind: "line",
            showTemplate: i === 0,
            template: t,
            templateName: t.name ?? "",
            templateType: t.typeText ?? "",
            summary: l.summary ?? "",
            account: `${l.accountCode ?? ""} ${l.accountName ?? ""}`.trim(),
            direction: l.directionText ?? "",
        }));
        if (rows.length > 0) {
            rows.push({
                key: `${t.id ?? "t"}-total`,
                kind: "total",
                showTemplate: false,
                template: t,
                templateName: t.name ?? "",
                templateType: t.typeText ?? "",
                summary: "合计",
                account: "零元整",
                direction: "",
            });
        }
        return rows;
    });
    if (editor) {
        return (
            <Page>
                <Form form={tplForm} component={false}>
                    <ToolRow
                        left={
                            <>
                                <span className="text-[13px] text-(--foreground)">模板名称：</span>
                                <Form.Item name="name" rules={[{ required: true, whitespace: true, message: "请填写模板名称" }]} noStyle>
                                    <Input placeholder="请输入模板名称" maxLength={100} style={{ width: 180 }} />
                                </Form.Item>
                                <span className="text-[13px] text-(--foreground)">模板类型：</span>
                                <Form.Item name="type" noStyle>
                                    <AntSelect options={TEMPLATE_TYPE_OPTIONS} style={{ width: 130 }} />
                                </Form.Item>
                            </>
                        }
                        right={
                            <>
                                <Btn variant="primary" disabled={saving} onClick={() => void saveTemplate()}>
                                    保存
                                </Btn>
                                <Btn onClick={() => setEditor(null)}>取消</Btn>
                            </>
                        }
                    />
                    <div className="mx-auto max-w-[1200px] w-full flex-1 px-4 py-4">
                        <Form.List
                            name="lines"
                            rules={[{ validator: async (_, lines) => (lines && lines.length > 0 ? Promise.resolve() : Promise.reject(new Error("模板至少要有一行分录"))) }]}
                        >
                            {(fields, { add, remove }, { errors }) => (
                                <>
                                    <div className="overflow-hidden rounded-lg border border-(--border)">
                                        <div
                                            className="grid items-center gap-2 border-b border-(--border) bg-(--table-zebra-bg) px-3 py-2 text-[13px] text-(--muted-foreground)"
                                            style={{ gridTemplateColumns: "48px 200px minmax(200px,1fr) 90px 260px 260px 76px" }}
                                        >
                                            <span className="whitespace-nowrap">序号</span>
                                            <span>摘要</span>
                                            <span>会计科目</span>
                                            <span>借贷方向</span>
                                            <AmountHeader title="借方金额" />
                                            <AmountHeader title="贷方金额" />
                                            <span>操作</span>
                                        </div>
                                        {fields.map((field, index) => (
                                            <div
                                                key={field.key}
                                                className="grid items-start gap-2 border-b border-(--border) px-3 py-2 last:border-b-0"
                                                style={{ gridTemplateColumns: "48px 200px minmax(200px,1fr) 90px 260px 260px 76px" }}
                                            >
                                                <span className="pt-1 text-[13px] text-(--foreground)">{index + 1}</span>
                                                <Form.Item name={[field.name, "summary"]} rules={[{ required: true, whitespace: true, message: "请填写摘要" }]} className="mb-0">
                                                    <Input placeholder="请输入摘要" maxLength={200} />
                                                </Form.Item>
                                                <Form.Item name={[field.name, "accountId"]} rules={[{ required: true, message: "请选择会计科目" }]} className="mb-0">
                                                    <AntSelect options={accountOptions} placeholder="请选择会计科目" />
                                                </Form.Item>
                                                <Form.Item name={[field.name, "isDebit"]} className="mb-0">
                                                    <AntSelect options={[{ value: true, label: "借" }, { value: false, label: "贷" }]} style={{ width: 72 }} />
                                                </Form.Item>
                                                <AmountSlots />
                                                <AmountSlots />
                                                <LinkAction danger className="pt-1" onClick={() => remove(field.name)}>
                                                    删除
                                                </LinkAction>
                                            </div>
                                        ))}
                                    </div>
                                    <div className="flex items-center gap-4 py-3">
                                        <Btn onClick={() => add({ summary: "", accountId: "", isDebit: true })}>添加行</Btn>
                                        <span className="text-[13px] text-(--foreground)">合计：零元整</span>
                                        {errors.length > 0 && <span className="text-[12.5px] text-(--danger)">{errors[0]}</span>}
                                    </div>
                                </>
                            )}
                        </Form.List>
                        <div className="py-4 text-[12px] leading-5 text-(--muted-foreground)">
                            提示：模板只保存摘要、科目与借贷方向，金额在套用模板录凭证时按业务填写；允许选择非末级科目，制单时再落到末级。
                        </div>
                    </div>
                </Form>
            </Page>
        );
    }
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <Btn variant="primary" onClick={() => void openCreate()}>新建</Btn>
                        <ExportBtn
                            disabled={busy}
                            title="导出全部凭证模板为 .xlsx（导出后可直接修改再导回）"
                            onClick={() => void exportTemplates()}
                        >
                            导出
                        </ExportBtn>
                        <Btn disabled={busy} title="从 .xlsx 导入凭证模板（同名模板跳过）" onClick={() => importRef.current?.click()}>
                            导入
                        </Btn>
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
                    </>
                }
                right={<RefreshIcon onClick={() => void load()} />}
            />
            <div className="flex-1 px-4">
                <AntTable
                    pagination={false}
                    rowKey={(r) => r.key}
                    dataSource={templateRows}
                    scroll={{ x: "max-content" }}
                    locale={{ emptyText: loading ? "加载中…" : "暂无数据" }}
                    rowClassName={(r) => (r.kind === "total" ? "bg-(--table-zebra-bg)" : "")}
                    columns={[
                        {
                            title: "模板名称",
                            render: (_, r) =>
                                r.showTemplate ? (
                                    <span className="text-[13px] text-(--foreground)">
                                        <span className="font-bold">{r.templateName}</span>
                                        <span className="ml-4 font-bold">模板类型:</span> {r.templateType}
                                        <span className="ml-4 inline-flex align-middle">
                                            <LinkAction onClick={() => void openEdit(r.template)}>编辑</LinkAction>
                                        </span>
                                        <span className="ml-2 inline-flex align-middle">
                                            <LinkAction danger onClick={() => void remove(r.template)}>删除</LinkAction>
                                        </span>
                                    </span>
                                ) : null,
                        },
                        { title: "摘要", render: (_, r) => r.summary },
                        { title: "科目", render: (_, r) => r.account },
                        { title: "借贷方向", align: "center", render: (_, r) => r.direction },
                        { title: "借方金额", align: "right", render: () => null },
                        { title: "贷方金额", align: "right", render: () => null },
                    ]}
                />
            </div>
            <Pager total={templates.length} />
            {/* 导入结果：成功 / 跳过模板数与失败明细 */}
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
                            新增 <b>{importResult.imported ?? 0}</b> 个模板，跳过同名 <b>{importResult.skipped ?? 0}</b> 个。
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
                        <LinkAction
                            title="下载凭证模板导入模板 .xlsx"
                            onClick={() => void settingsDownload(`/api/accountsets/${accountSetId}/vouchertemplates/import-template`, token ?? "", "凭证模板导入模板.xlsx")}
                        >
                            下载导入模板
                        </LinkAction>
                    </div>
                </Dialog>
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 权限设置（已接后端：账套角色 + 成员） ---------- */

/** 核心业务模块：权限汇总时排在最前，只勾「查看」的合并成一段。 */
const CORE_MODULE_KEYS = new Set(["vouchers", "funds", "invoices", "salary", "assets", "tax", "closing", "ledgers", "reports"]);

/** 与后端 RolePermissionCatalog.BuildSummary 同口径，用于角色编辑弹窗的实时预览。 */
function summarizePermissions(modules: PermissionModuleDto[], permissions: string[]): string {
    const granted = new Set(permissions);
    if (granted.size === 0) return "无权限";

    const parts: string[] = [];
    const viewOnly: string[] = [];
    for (const module of modules.filter((m) => CORE_MODULE_KEYS.has(m.key ?? ""))) {
        const actions = (module.actions ?? []).filter((a) => granted.has(`${module.key}.${a.key}`));
        if (actions.length === 0) continue;
        if ((module.actions?.length ?? 0) > 1 && actions.length === 1 && actions[0].key === "view") {
            viewOnly.push(module.name ?? "");
        } else {
            parts.push(module.name ?? "");
        }
    }
    if (viewOnly.length > 0) {
        parts.push(
            viewOnly.length === 1
                ? `查看${viewOnly[0]}`
                : `查看${viewOnly.slice(0, -1).join("、")}和${viewOnly[viewOnly.length - 1]}`,
        );
    }
    for (const module of modules.filter((m) => !CORE_MODULE_KEYS.has(m.key ?? ""))) {
        if ((module.actions ?? []).some((a) => granted.has(`${module.key}.${a.key}`))) {
            parts.push(module.name ?? "");
        }
    }
    return parts.join(" | ");
}

/* 动作列顺序与展示名：第一阶段沿用后端目录既有动作（查看/编辑/删除/导入/导出/打印/操作），不新增细分权限。 */
const ACTION_LABELS: Record<string, string> = {
    view: "查看",
    edit: "编辑",
    delete: "删除",
    import: "导入",
    export: "导出",
    print: "打印",
    execute: "操作",
    // P2 敏感操作
    unpost: "反过账",
    view_detail: "查看明细",
    close: "结账",
    reopen: "反结账",
    unreverse: "撤销结转",
    login: "税局登录",
    declare: "纳税申报",
    pay: "缴款",
    restore: "数据恢复",
};
const NORMAL_ACTION_ORDER = ["view", "edit", "delete", "import", "export", "print"];
const actionLabel = (key: string) => ACTION_LABELS[key] ?? key;
/** 模块内某敏感动作是否被「编辑」隐含（对应后端 ExtraImplies：该模块存在 edit 时，edit⇒其敏感项）。 */
const isImpliedByEdit = (module: PermissionModuleDto, actionKey: string) =>
    (module.actions ?? []).some((a) => a.key === "edit") &&
    (module.actions ?? []).some((a) => a.key === actionKey && a.sensitive);


/** 把权限键还原为「模块 · 动作」清单，按目录顺序展示，用于查看角色权限 / 变更预览。 */
function describePerms(catalog: PermissionModuleDto[], keys: string[]): string[] {
    const set = new Set(keys);
    const out: string[] = [];
    for (const m of catalog) for (const a of m.actions ?? []) if (set.has(`${m.key}.${a.key}`)) out.push(`${m.name} · ${a.name}`);
    return out;
}

const emptyMemberForm = (): SaveAccountSetMemberRequest => ({ name: "", phone: "", email: "", roleId: "", password: "" });

export function Permission() {
    const { accountSetId, token } = useAccountContext();
    const accountSet = useCurrentAccountSet();
    const { isAdmin, loading: permsLoading } = usePermissions();
    const [roles, setRoles] = useState<AccountSetRoleDto[]>([]);
    const [catalog, setCatalog] = useState<PermissionModuleDto[]>([]);
    const [members, setMembers] = useState<AccountSetMemberDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [toast, setToast] = useState<string | null>(null);

    /* 成员管理页签 */
    const [tab, setTab] = useState(0);
    const [mSearch, setMSearch] = useState("");
    const [mRole, setMRole] = useState("all");
    const [mStatus, setMStatus] = useState("all");
    const [drawerOpen, setDrawerOpen] = useState(false);
    const [editing, setEditing] = useState<AccountSetMemberDto | null>(null);
    const [memberForm] = Form.useForm();
    const [saving, setSaving] = useState(false);
    const [viewRole, setViewRole] = useState<AccountSetRoleDto | null>(null);

    /* 角色管理页签 */
    const [selectedRoleId, setSelectedRoleId] = useState("");
    const [matrix, setMatrix] = useState<Set<string>>(new Set());
    const [matrixName, setMatrixName] = useState("");
    const [matrixIsNew, setMatrixIsNew] = useState(false);
    const [permSearch, setPermSearch] = useState("");
    const [onlyGranted, setOnlyGranted] = useState(false);
    const [roleSaving, setRoleSaving] = useState(false);
    const [preview, setPreview] = useState<{ added: string[]; removed: string[] } | null>(null);
    const [invitations, setInvitations] = useState<AccountSetInvitationDto[]>([]);
    const [inviteOpen, setInviteOpen] = useState(false);
    const [inviteForm] = Form.useForm();
    const [inviteSaving, setInviteSaving] = useState(false);

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        try {
            const roleList = await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesGet({ accountSetId });
            setRoles(roleList);
            setMembers(await new MembersApi(apiConfig(token)).accountsetsAccountSetIdMembersGet({ accountSetId }));
        } catch (err) {
            setToast(await apiErrorMessage(err, "加载成员与角色失败。"));
        } finally {
            setLoading(false);
        }
        // 待接受邀请仅管理员可见；非管理员会 403，静默忽略。
        try {
            const invs = await new InvitationsApi(apiConfig(token)).accountsetsAccountSetIdInvitationsGet({ accountSetId, pendingOnly: true });
            setInvitations(invs);
        } catch {
            setInvitations([]);
        }
    }, [accountSetId, token]);

    async function submitInvite() {
        const v = await inviteForm.validateFields().catch(() => null);
        if (!v) return;
        setInviteSaving(true);
        try {
            const body: CreateInvitationRequest = { phone: String(v.phone).trim(), name: String(v.name).trim(), email: String(v.email ?? "").trim() || undefined, roleId: v.roleId };
            const created = await new InvitationsApi(apiConfig(token)).accountsetsAccountSetIdInvitationsPost({ accountSetId, createInvitationRequest: body });
            setInvitations((prev) => [created, ...prev]);
            setInviteOpen(false);
            inviteForm.resetFields();
            setToast(`已向 ${created.phone} 发出邀请，请把接受链接发给 TA。`);
        } catch (err) {
            setToast(await apiErrorMessage(err, "发送邀请失败。"));
        } finally {
            setInviteSaving(false);
        }
    }

    async function cancelInvite(id: string) {
        try {
            await new InvitationsApi(apiConfig(token)).accountsetsAccountSetIdInvitationsIdDelete({ accountSetId, id });
            setInvitations((prev) => prev.filter((i) => i.id !== id));
        } catch (err) {
            setToast(await apiErrorMessage(err, "撤销邀请失败。"));
        }
    }

    const inviteAcceptUrl = (tk?: string) => `${window.location.origin}/invite/${tk ?? ""}`;
    async function copyInviteLink(tk?: string) {
        try {
            await navigator.clipboard.writeText(inviteAcceptUrl(tk));
            setToast("接受链接已复制。");
        } catch {
            setToast("复制失败，请手动复制接受链接。");
        }
    }

    useEffect(() => {
        void load();
    }, [load]);

    useEffect(() => {
        if (!accountSetId) return;
        let cancelled = false;
        void (async () => {
            try {
                const list = await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesCatalogGet({ accountSetId });
                if (!cancelled) setCatalog(list);
            } catch (err) {
                if (!cancelled) setToast(await apiErrorMessage(err, "加载权限目录失败。"));
            }
        })();
        return () => {
            cancelled = true;
        };
    }, [accountSetId, token]);

    /* ---------- 成员管理 ---------- */

    function openAddMember() {
        setEditing(null);
        memberForm.resetFields();
        memberForm.setFieldsValue({ ...emptyMemberForm() });
        setDrawerOpen(true);
    }

    function openEditMember(m: AccountSetMemberDto) {
        setEditing(m);
        memberForm.resetFields();
        memberForm.setFieldsValue({ name: m.name ?? "", phone: m.phone ?? "", email: m.email ?? "", roleId: m.roleId ?? "", password: "" });
        setDrawerOpen(true);
    }

    async function saveMember() {
        const v = await memberForm.validateFields().catch(() => null);
        if (!v) return;
        const name = String(v.name ?? "").trim();
        const phone = String(v.phone ?? "").trim();
        const password = String(v.password ?? "").trim();
        setSaving(true);
        try {
            const api = new MembersApi(apiConfig(token));
            const body: SaveAccountSetMemberRequest = { name, phone, email: String(v.email ?? "").trim(), roleId: v.roleId };
            if (editing) {
                await api.accountsetsAccountSetIdMembersIdPut({ accountSetId, id: editing.id ?? "", saveAccountSetMemberRequest: body });
            } else {
                // 填了初始密码 → 后端按手机号开通可登录账号；留空 → 仅登记成员。
                await api.accountsetsAccountSetIdMembersPost({
                    accountSetId,
                    saveAccountSetMemberRequest: { ...body, password: password || null },
                });
            }
            setDrawerOpen(false);
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存成员失败。"));
        } finally {
            setSaving(false);
        }
    }

    async function toggleMember(m: AccountSetMemberDto) {
        try {
            await new MembersApi(apiConfig(token)).accountsetsAccountSetIdMembersIdEnabledPut({
                accountSetId,
                id: m.id ?? "",
                toggleMemberRequest: { enabled: !m.enabled },
            });
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "切换启用状态失败。"));
        }
    }

    async function removeMember(m: AccountSetMemberDto) {
        if (!window.confirm(`确定将成员「${m.name}」移出账套吗？移出后该成员不再拥有本账套权限，系统账号本身不受影响。`)) return;
        try {
            await new MembersApi(apiConfig(token)).accountsetsAccountSetIdMembersIdDelete({ accountSetId, id: m.id ?? "" });
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "移出成员失败。"));
        }
    }

    const roleOptions = roles.map((r) => ({ value: r.id ?? "", label: r.name ?? "" }));
    const filteredMembers = members.filter((m) => {
        if (mRole !== "all" && m.roleId !== mRole) return false;
        if (mStatus === "enabled" && !m.enabled) return false;
        if (mStatus === "disabled" && m.enabled) return false;
        const q = mSearch.trim();
        if (q && !((m.name ?? "").includes(q) || (m.phone ?? "").includes(q))) return false;
        return true;
    });

    /* ---------- 角色管理 ---------- */

    const cols = useMemo(() => {
        const present = new Set<string>();
        for (const m of catalog) for (const a of m.actions ?? []) if (!a.sensitive) present.add(a.key ?? "");
        const ordered = NORMAL_ACTION_ORDER.filter((k) => present.has(k));
        const extras = [...present].filter((k) => k && !NORMAL_ACTION_ORDER.includes(k));
        return [...ordered, ...extras].map((k) => ({ key: k, label: actionLabel(k) }));
    }, [catalog]);

    // 敏感操作：目录中标记 sensitive 的动作，单独成区（浅橙提示、不参与普通全选）。
    const sensitiveGroups = useMemo(() => {
        const out: { module: PermissionModuleDto; actions: { key: string; label: string }[] }[] = [];
        for (const m of catalog) {
            const acts = (m.actions ?? []).filter((a) => a.sensitive).map((a) => ({ key: a.key ?? "", label: a.name ?? actionLabel(a.key ?? "") }));
            if (acts.length) out.push({ module: m, actions: acts });
        }
        return out;
    }, [catalog]);


    const selectedRole = roles.find((r) => r.id === selectedRoleId) ?? null;
    const isAdminRole = Boolean(selectedRole?.isAdmin);

    const dirty = useMemo(() => {
        if (matrixIsNew) return matrix.size > 0 || matrixName.trim() !== "";
        if (!selectedRole) return false;
        const orig = new Set(selectedRole.permissions ?? []);
        if ((selectedRole.name ?? "") !== matrixName) return true;
        if (orig.size !== matrix.size) return true;
        for (const k of matrix) if (!orig.has(k)) return true;
        return false;
    }, [matrixIsNew, matrix, matrixName, selectedRole]);

    // 进入角色页签或角色被删除后，默认选中一个可编辑角色（管理员只读除外，仍可选中查看）。
    useEffect(() => {
        if (tab !== 1 || roles.length === 0 || matrixIsNew || selectedRoleId) return;
        const first = roles.find((r) => !r.isAdmin) ?? roles[0];
        setSelectedRoleId(first.id ?? "");
        setMatrix(new Set(first.permissions ?? []));
        setMatrixName(first.name ?? "");
    }, [tab, roles, matrixIsNew, selectedRoleId]);

    const presetRoles = roles.filter((r) => r.isSystem);
    const customRoles = roles.filter((r) => !r.isSystem);
    const memberCountOf = (roleId?: string) => members.filter((m) => m.roleId === roleId).length;

    function selectRole(role: AccountSetRoleDto) {
        const id = role.id ?? "";
        if (id === selectedRoleId) return;
        if (dirty && !window.confirm("当前角色有未保存的修改，确定切换吗？")) return;
        setSelectedRoleId(id);
        setMatrix(new Set(role.permissions ?? []));
        setMatrixName(role.name ?? "");
        setMatrixIsNew(false);
        setPermSearch("");
        setOnlyGranted(false);
    }

    function newRole() {
        if (dirty && !window.confirm("当前角色有未保存的修改，确定切换吗？")) return;
        setSelectedRoleId("");
        setMatrix(new Set());
        setMatrixName("");
        setMatrixIsNew(true);
        setPermSearch("");
        setOnlyGranted(false);
    }

    async function copyRole(role: AccountSetRoleDto) {
        if (dirty && !window.confirm("当前角色有未保存的修改，确定切换吗？")) return;
        const base = role.name ?? "角色";
        const taken = new Set(roles.map((r) => r.name));
        let name = `${base} 副本`;
        let i = 2;
        while (taken.has(name)) name = `${base} 副本${i++}`;
        setRoleSaving(true);
        try {
            const created = await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesPost({
                accountSetId,
                saveAccountSetRoleRequest: { name, permissions: role.permissions ?? [] },
            });
            await load();
            setSelectedRoleId(created.id ?? "");
            setMatrix(new Set(created.permissions ?? []));
            setMatrixName(created.name ?? name);
            setMatrixIsNew(false);
            setPermSearch("");
            setOnlyGranted(false);
        } catch (err) {
            setToast(await apiErrorMessage(err, "复制角色失败。"));
        } finally {
            setRoleSaving(false);
        }
    }

    async function deleteRole(role: AccountSetRoleDto) {
        if (role.isSystem) {
            setToast("预置角色不可删除。");
            return;
        }
        const cnt = memberCountOf(role.id);
        if (cnt > 0) {
            setToast(`该角色下还有 ${cnt} 位成员，请先调整成员角色后再删除。`);
            return;
        }
        if (!window.confirm(`确定删除角色「${role.name}」吗？`)) return;
        setRoleSaving(true);
        try {
            await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesIdDelete({ accountSetId, id: role.id ?? "" });
            if (role.id === selectedRoleId) newRole();
            await load();
        } catch (err) {
            setToast(await apiErrorMessage(err, "删除角色失败。"));
        } finally {
            setRoleSaving(false);
        }
    }

    const visibleRows = useMemo(() => {
        const q = permSearch.trim();
        return catalog.filter((m) => {
            if (onlyGranted && !(m.actions ?? []).some((a) => matrix.has(`${m.key}.${a.key}`))) return false;
            if (q && !((m.name ?? "").includes(q) || (m.key ?? "").includes(q))) return false;
            return true;
        });
    }, [catalog, permSearch, onlyGranted, matrix]);

    const toggleCell = (moduleKey: string, actionKey: string, checked: boolean) => {
        const module = catalog.find((m) => m.key === moduleKey);
        const hasView = (module?.actions ?? []).some((a) => a.key === "view");
        setMatrix((prev) => {
            const next = new Set(prev);
            const k = `${moduleKey}.${actionKey}`;
            if (checked) {
                next.add(k);
                // 依赖：授予任一写操作隐含查看。
                if (hasView && actionKey !== "view") next.add(`${moduleKey}.view`);
            } else {
                next.delete(k);
                // 取消查看：连带移除该模块其它普通动作（它们本应隐含查看）。
                if (actionKey === "view" && hasView) {
                    for (const a of module?.actions ?? []) {
                        if (!a.sensitive && a.key !== "view") next.delete(`${moduleKey}.${a.key}`);
                    }
                }
            }
            return next;
        });
    };

    const toggleRow = (moduleKey: string, checked: boolean) => {
        const module = catalog.find((m) => m.key === moduleKey);
        const keys = (module?.actions ?? []).filter((a) => !a.sensitive).map((a) => `${moduleKey}.${a.key}`);
        const hasView = (module?.actions ?? []).some((a) => a.key === "view");
        setMatrix((prev) => {
            const next = new Set(prev);
            keys.forEach((k) => (checked ? next.add(k) : next.delete(k)));
            // 敏感项随普通项整体勾选而联动（与校验层 Covers 的 edit⇒敏感 一致）。
            if (checked && (module?.actions ?? []).some((a) => a.key === "edit")) {
                for (const a of module?.actions ?? []) if (a.sensitive) next.add(`${moduleKey}.${a.key}`);
            } else if (!checked) {
                for (const a of module?.actions ?? []) if (a.sensitive) next.delete(`${moduleKey}.${a.key}`);
            }
            void hasView;
            return next;
        });
    };

    const toggleCol = (actionKey: string, checked: boolean) => {
        setMatrix((prev) => {
            const next = new Set(prev);
            visibleRows.forEach((m) => {
                if ((m.actions ?? []).some((a) => a.key === actionKey && !a.sensitive)) {
                    const k = `${m.key}.${actionKey}`;
                    const hasView = (m.actions ?? []).some((a) => a.key === "view");
                    if (checked) {
                        next.add(k);
                        if (hasView && actionKey !== "view") next.add(`${m.key}.view`);
                    } else {
                        next.delete(k);
                    }
                }
            });
            return next;
        });
    };


    function requestSaveRole() {
        if (isAdminRole) return;
        const name = matrixName.trim();
        if (matrixIsNew) {
            if (!name) {
                setToast("请填写角色名称。");
                return;
            }
            if (matrix.size === 0) {
                setToast("请至少勾选一项权限。");
                return;
            }
            void createRole(name);
            return;
        }
        if (!selectedRole) return;
        if (!dirty) {
            setToast("没有需要保存的修改。");
            return;
        }
        if (matrix.size === 0) {
            setToast("请至少勾选一项权限。");
            return;
        }
        const orig = new Set(selectedRole.permissions ?? []);
        const added = [...matrix].filter((k) => !orig.has(k));
        const removed = [...orig].filter((k) => !matrix.has(k));
        if (added.length === 0 && removed.length === 0) {
            void commitRole();
            return;
        }
        setPreview({ added: describePerms(catalog, added), removed: describePerms(catalog, removed) });
    }

    async function createRole(name: string) {
        setRoleSaving(true);
        try {
            const created = await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesPost({
                accountSetId,
                saveAccountSetRoleRequest: { name, permissions: [...matrix] },
            });
            await load();
            setSelectedRoleId(created.id ?? "");
            setMatrix(new Set(created.permissions ?? [...matrix]));
            setMatrixName(created.name ?? name);
            setMatrixIsNew(false);
            setToast(`已创建角色「${created.name ?? name}」。`);
        } catch (err) {
            setToast(await apiErrorMessage(err, "创建角色失败。"));
        } finally {
            setRoleSaving(false);
        }
    }

    async function commitRole() {
        if (!selectedRole) return;
        setRoleSaving(true);
        try {
            const body: SaveAccountSetRoleRequest = {
                name: selectedRole.isSystem ? (selectedRole.name ?? "") : matrixName.trim(),
                permissions: [...matrix],
            };
            const saved = await new RolesApi(apiConfig(token)).accountsetsAccountSetIdRolesIdPut({
                accountSetId,
                id: selectedRole.id ?? "",
                saveAccountSetRoleRequest: body,
            });
            setPreview(null);
            await load();
            setMatrix(new Set(saved.permissions ?? [...matrix]));
            setMatrixName(saved.name ?? matrixName);
            setToast(`已保存角色「${saved.name ?? matrixName}」的权限。`);
        } catch (err) {
            setToast(await apiErrorMessage(err, "保存角色失败。"));
        } finally {
            setRoleSaving(false);
        }
    }

    const affectedMembers = selectedRole ? members.filter((m) => m.roleId === selectedRole.id) : [];
    const accountSetName = accountSet?.companyName || accountSet?.name || "—";

    const rowState = (m: PermissionModuleDto) => {
        const acts = (m.actions ?? []).filter((a) => !a.sensitive).map((a) => a.key ?? "");
        const sel = acts.filter((k) => matrix.has(`${m.key}.${k}`)).length;
        return { sel, total: acts.length, all: acts.length > 0 && sel === acts.length, some: sel > 0 && sel < acts.length };
    };
    const colState = (actionKey: string) => {
        const mods = visibleRows.filter((m) => (m.actions ?? []).some((a) => a.key === actionKey && !a.sensitive));
        const sel = mods.filter((m) => matrix.has(`${m.key}.${actionKey}`)).length;
        return { sel, total: mods.length, all: mods.length > 0 && sel === mods.length, some: sel > 0 && sel < mods.length };
    };

    const drawerRoleId = (Form.useWatch("roleId", memberForm) as string | undefined) ?? "";
    const drawerRole = roles.find((r) => r.id === drawerRoleId) ?? null;

    const roleRows: { group: string; items: AccountSetRoleDto[] }[] = [];
    if (presetRoles.length) roleRows.push({ group: "预置角色", items: presetRoles });
    if (customRoles.length) roleRows.push({ group: "自定义角色", items: customRoles });

    if (!permsLoading && !isAdmin) {
        return (
            <Page>
                <div className="flex flex-col items-center justify-center gap-2 py-20 text-center">
                    <span className="text-[15px] font-medium text-(--foreground)">仅账套管理员可管理成员与角色</span>
                    <span className="text-[13px] text-(--muted-foreground)">如需调整权限，请联系本账套的账套管理员。</span>
                </div>
                {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            </Page>
        );
    }

    return (
        <Page
            tabs={[`成员管理 ${members.length}`, `角色管理 ${roles.length}`]}
            active={tab}
            onTabChange={(i) => {
                if (i !== tab && tab === 1 && dirty && !window.confirm("当前角色有未保存的修改，确定切换吗？")) return;
                setTab(i);
            }}
        >
            <div className="flex items-center justify-between px-1 py-1">
                <span className="text-[13px] text-(--muted-foreground)">
                    当前账套：<span className="text-(--foreground)">{accountSetName}</span>
                </span>
                <RefreshIcon loading={loading} onClick={() => void load()} />
            </div>

            {tab === 0 ? (
                <div className="py-2">
                    {/* 工具行 */}
                    <div className="mb-3 flex flex-wrap items-center gap-2">
                        <Input
                            allowClear
                            value={mSearch}
                            onChange={(e) => setMSearch(e.target.value)}
                            placeholder="搜索姓名、手机号"
                            className="w-[220px]"
                        />
                        <AntSelect
                            value={mRole}
                            onChange={setMRole}
                            style={{ width: 140 }}
                            options={[{ value: "all", label: "全部角色" }, ...roleOptions]}
                        />
                        <AntSelect
                            value={mStatus}
                            onChange={setMStatus}
                            style={{ width: 120 }}
                            options={[
                                { value: "all", label: "全部状态" },
                                { value: "enabled", label: "正常" },
                                { value: "disabled", label: "停用" },
                            ]}
                        />
                        <div className="flex-1" />
                        <Btn onClick={() => setInviteOpen(true)}>邀请成员</Btn>
                        <Btn variant="primary" onClick={openAddMember}>
                            + 添加成员
                        </Btn>
                    </div>

                    <AntTable<AccountSetMemberDto>
                        rowKey={(m) => m.id ?? ""}
                        loading={loading}
                        dataSource={filteredMembers}
                        scroll={{ x: 760 }}
                        pagination={{ pageSize: 10, hideOnSinglePage: true, showTotal: (t) => `共 ${t} 位成员` }}
                        locale={{ emptyText: loading ? "加载中…" : "暂无成员" }}
                        columns={[
                            {
                                title: "成员姓名",
                                width: 180,
                                render: (_, m) => (
                                    <span className="flex items-center gap-2">
                                        <span className="font-medium text-(--foreground)">{m.name}</span>
                                        {m.isOwner && (
                                            <span className="rounded bg-(--brand-soft) px-1.5 py-0.5 text-[11px] text-(--brand)">创建者</span>
                                        )}
                                    </span>
                                ),
                            },
                            { title: "手机号", width: 130, render: (_, m) => m.phone || "—" },
                            {
                                title: "角色",
                                width: 150,
                                render: (_, m) => (
                                    <LinkAction
                                        onClick={() => {
                                            const role = roles.find((r) => r.id === m.roleId);
                                            if (role) setViewRole(role);
                                        }}
                                    >
                                        {m.roleName || "—"}
                                    </LinkAction>
                                ),
                            },
                            {
                                title: "状态",
                                width: 90,
                                render: (_, m) => (
                                    <span className="flex items-center gap-1.5">
                                        <span className={`inline-block size-2 rounded-full ${m.enabled ? "bg-(--success)" : "bg-(--border)"}`} />
                                        <span className={m.enabled ? "text-(--success)" : "text-(--muted-foreground)"}>{m.enabled ? "正常" : "停用"}</span>
                                    </span>
                                ),
                            },
                            {
                                title: "操作",
                                fixed: "right",
                                width: 150,
                                render: (_, m) => {
                                    const role = roles.find((r) => r.id === m.roleId) ?? null;
                                    const moreItems = [
                                        { key: "view", label: "查看权限" },
                                        ...(m.isOwner
                                            ? []
                                            : [
                                                  { key: "toggle", label: m.enabled ? "停用" : "启用" },
                                                  { key: "remove", label: <span className="text-(--danger)">移出账套</span>, danger: true },
                                              ]),
                                    ];
                                    return (
                                        <div className="flex items-center gap-3">
                                            <LinkAction onClick={() => setViewRole(role)}>查看权限</LinkAction>
                                            {!m.isOwner && <LinkAction onClick={() => openEditMember(m)}>编辑</LinkAction>}
                                            {!m.isOwner && moreItems.length > 2 && (
                                                <Dropdown
                                                    trigger={["click"]}
                                                    menu={{
                                                        items: moreItems.slice(1).map((it) => ({ key: it.key, label: it.label })),
                                                        onClick: ({ key }) => {
                                                            if (key === "toggle") void toggleMember(m);
                                                            else if (key === "remove") void removeMember(m);
                                                        },
                                                    }}
                                                >
                                                    <LinkAction>···</LinkAction>
                                                </Dropdown>
                                            )}
                                        </div>
                                    );
                                },
                            },
                        ]}
                    />
                    <div className="mt-3 flex items-center gap-2 rounded-xl bg-(--table-zebra-bg) px-4 py-3 text-[12.5px] text-(--muted-foreground)">
                        <span className="text-(--warn-icon)">⚠</span>
                        成员按角色共享同一账套数据；创建者固定为账套管理员，不可停用或移出。
                    </div>

                    {invitations.length > 0 && (
                        <div className="mt-6">
                            <div className="mb-2 text-[13px] font-medium text-(--foreground)">待接受邀请（{invitations.length}）</div>
                            <div className="flex flex-col gap-2">
                                {invitations.map((inv) => (
                                    <div key={inv.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-lg border border-(--border) px-4 py-2.5 text-[13px]">
                                        <span className="font-medium text-(--foreground)">{inv.name}</span>
                                        <span className="text-(--muted-foreground)">{inv.phone}</span>
                                        <span className="rounded bg-(--brand-soft) px-1.5 py-0.5 text-[12px] text-(--brand)">{inv.roleName}</span>
                                        {inv.expired ? (
                                            <span className="text-[12px] text-(--danger)">已过期</span>
                                        ) : (
                                            <span className="text-[12px] text-(--muted-foreground)">
                                                {inv.expiresAt ? inv.expiresAt.toLocaleDateString("zh-CN") : "—"} 前有效
                                            </span>
                                        )}
                                        <div className="flex-1" />
                                        <LinkAction onClick={() => void copyInviteLink(inv.token)}>复制接受链接</LinkAction>
                                        <LinkAction danger onClick={() => void cancelInvite(inv.id ?? "")}>撤销</LinkAction>
                                    </div>
                                ))}
                            </div>
                            <div className="mt-2 text-[12px] text-(--muted-foreground)">被邀请人打开链接后，用该手机号验证码登录即可自助接受并设置密码，无需代设密码。</div>
                        </div>
                    )}
                </div>
            ) : (
                <div className="flex min-h-[540px] gap-0 py-1">
                    {/* 左侧角色列表 */}
                    <div className="w-[196px] shrink-0 border-r border-(--border) pr-3">
                        <Btn variant="primary" className="mb-3 w-full" onClick={newRole} disabled={matrixIsNew}>
                            + 新建角色
                        </Btn>
                        {roleRows.map((g) => (
                            <div key={g.group}>
                                <div className="mb-1 mt-2 text-[12px] text-(--muted-foreground)">{g.group}</div>
                                {g.items.map((role) => {
                                    const activeSel = role.id === selectedRoleId && !matrixIsNew;
                                    return (
                                        <div
                                            key={role.id}
                                            onClick={() => selectRole(role)}
                                            className={`mb-0.5 flex cursor-pointer items-center justify-between rounded-md px-2.5 py-1.5 text-[13px] ${
                                                activeSel ? "bg-(--brand-soft) text-(--brand)" : "text-(--foreground) hover:bg-(--muted)"
                                            }`}
                                        >
                                            <span className="flex items-center gap-1 truncate">
                                                {role.isAdmin && <LockOnIcon className="shrink-0 text-[13px] text-(--muted-foreground)" />}
                                                {activeSel && !role.isAdmin && <ChevronRightIcon className="shrink-0 text-[15px] text-(--brand)" />}
                                                {role.name}
                                            </span>
                                            <span className="text-[12px] text-(--muted-foreground)">{memberCountOf(role.id)}</span>
                                        </div>
                                    );
                                })}
                            </div>
                        ))}
                        {loading && roles.length === 0 && <div className="mt-2 text-[13px] text-(--muted-foreground)">加载中…</div>}
                    </div>

                    {/* 右侧权限矩阵 */}
                    <div className="flex min-w-0 flex-1 flex-col pl-4">
                        {matrixIsNew || selectedRole ? (
                            <>
                                <div className="flex items-center justify-between gap-3">
                                    <div className="flex items-center gap-2">
                                        {matrixIsNew || !selectedRole?.isSystem ? (
                                            <Input
                                                value={matrixName}
                                                onChange={(e) => setMatrixName(e.target.value)}
                                                placeholder={matrixIsNew ? "新角色名称" : "角色名称"}
                                                className="w-[180px]"
                                                maxLength={20}
                                            />
                                        ) : (
                                            <span className="flex items-center gap-1.5 text-[15px] font-medium text-(--foreground)">
                                                {isAdminRole && <LockOnIcon className="text-[15px] text-(--muted-foreground)" />}
                                                {matrixName || selectedRole?.name}
                                            </span>
                                        )}
                                    </div>
                                    <div className="flex items-center gap-3 text-[13px]">
                                        {selectedRole && !matrixIsNew && (
                                            <>
                                                <LinkAction
                                                    onClick={() => {
                                                        setMRole(selectedRole.id ?? "");
                                                        setTab(0);
                                                    }}
                                                >
                                                    关联成员 {memberCountOf(selectedRole.id)} 人
                                                </LinkAction>
                                                <Btn onClick={() => void copyRole(selectedRole)} disabled={roleSaving}>
                                                    复制角色
                                                </Btn>
                                            </>
                                        )}
                                    </div>
                                </div>
                                {isAdminRole && (
                                    <div className="mt-2 rounded-md bg-[#fff7e6] px-3 py-2 text-[12.5px] text-(--muted-foreground)">
                                        账套管理员拥有本账套全部权限，不可修改。
                                    </div>
                                )}
                                {selectedRole?.isSystem && !isAdminRole && (
                                    <div className="mt-2 text-[12.5px] text-(--muted-foreground)">预置角色名称不可修改，可调整权限后保存到所有关联成员。</div>
                                )}

                                <div className="mb-2 mt-3 flex items-center gap-3">
                                    <Input
                                        allowClear
                                        value={permSearch}
                                        onChange={(e) => setPermSearch(e.target.value)}
                                        placeholder="搜索权限模块"
                                        className="w-[220px]"
                                    />
                                    <Checkbox checked={onlyGranted} onChange={(e) => setOnlyGranted(e.target.checked)} disabled={isAdminRole}>
                                        <span className="text-[13px]">仅显示已授权</span>
                                    </Checkbox>
                                </div>

                                <div className="min-h-0 flex-1 overflow-auto rounded-lg border border-(--border)">
                                    <table className="w-full border-collapse text-[13px]">
                                        <thead className="sticky top-0 z-10 bg-(--card)">
                                            <tr className="border-b border-(--border)">
                                                <th className="w-[180px] px-3 py-2 text-left font-medium text-(--foreground)">功能模块</th>
                                                <th className="w-[60px] px-2 py-2 text-center font-medium text-(--muted-foreground)">全选</th>
                                                {cols.map((col) => {
                                                    const st = colState(col.key);
                                                    return (
                                                        <th key={col.key} className="min-w-[64px] px-2 py-2 text-center font-medium text-(--muted-foreground)">
                                                            <div className="flex flex-col items-center gap-1">
                                                                <Checkbox
                                                                    checked={st.all}
                                                                    indeterminate={st.some}
                                                                    disabled={isAdminRole || st.total === 0}
                                                                    onChange={(e) => toggleCol(col.key, e.target.checked)}
                                                                />
                                                                {col.label}
                                                            </div>
                                                        </th>
                                                    );
                                                })}
                                            </tr>
                                        </thead>
                                        <tbody>
                                            {visibleRows.length === 0 && (
                                                <tr>
                                                    <td colSpan={cols.length + 2} className="px-3 py-8 text-center text-(--muted-foreground)">
                                                        {loading ? "加载中…" : "没有匹配的权限模块"}
                                                    </td>
                                                </tr>
                                            )}
                                            {visibleRows.map((m) => {
                                                const st = rowState(m);
                                                const supported = new Set((m.actions ?? []).map((a) => a.key ?? ""));
                                                return (
                                                    <tr key={m.key} className="border-b border-(--border) last:border-0 hover:bg-(--muted)">
                                                        <td className="px-3 py-2 text-(--foreground)">{m.name}</td>
                                                        <td className="px-2 py-2 text-center">
                                                            <Checkbox
                                                                checked={st.all}
                                                                indeterminate={st.some}
                                                                disabled={isAdminRole || st.total === 0}
                                                                onChange={(e) => toggleRow(m.key ?? "", e.target.checked)}
                                                            />
                                                        </td>
                                                        {cols.map((col) => (
                                                            <td key={col.key} className="px-2 py-2 text-center">
                                                                {supported.has(col.key) ? (
                                                                    <Checkbox
                                                                        checked={matrix.has(`${m.key}.${col.key}`)}
                                                                        disabled={isAdminRole}
                                                                        onChange={(e) => toggleCell(m.key ?? "", col.key, e.target.checked)}
                                                                    />
                                                                ) : (
                                                                    <span className="text-(--border)">—</span>
                                                                )}
                                                            </td>
                                                        ))}
                                                    </tr>
                                                );
                                            })}
                                        </tbody>
                                    </table>
                                </div>

                                {(() => {
                                    const q = permSearch.trim();
                                    const groups = sensitiveGroups.filter(({ module, actions }) => {
                                        if (q && !((module.name ?? "").includes(q) || (module.key ?? "").includes(q))) return false;
                                        if (onlyGranted && !actions.some((a) => matrix.has(`${module.key}.${a.key}`))) return false;
                                        return true;
                                    });
                                    if (groups.length === 0) return null;
                                    return (
                                        <div className="mt-3 rounded-lg border border-(--warn-border) bg-(--warn-bg) px-3 py-2">
                                            <div className="mb-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-[13px] font-medium text-(--foreground)">
                                                <span className="text-(--warn-icon)">⚠</span>敏感操作
                                                <span className="text-[12px] font-normal text-(--warn-text)">不参与普通全选；被「编辑」隐含的项不可单独取消，如需收回请先去掉编辑权限。</span>
                                            </div>
                                            <div className="flex flex-col gap-1.5">
                                                {groups.map(({ module, actions }) => (
                                                    <div key={module.key} className="flex flex-wrap items-center gap-x-4 gap-y-1">
                                                        <span className="w-[120px] shrink-0 text-[13px] text-(--foreground)">{module.name}</span>
                                                        {actions.map((a) => {
                                                            const key = `${module.key}.${a.key}`;
                                                            const derived = isImpliedByEdit(module, a.key) && matrix.has(`${module.key}.edit`);
                                                            const checked = derived || matrix.has(key);
                                                            return (
                                                                <Checkbox
                                                                    key={key}
                                                                    className="text-[13px]"
                                                                    checked={checked}
                                                                    disabled={isAdminRole || derived}
                                                                    onChange={(e) => toggleCell(module.key ?? "", a.key, e.target.checked)}
                                                                >
                                                                    {a.label}
                                                                    {derived && <span className="ml-1 text-[11px] text-(--warn-text)">（编辑隐含）</span>}
                                                                </Checkbox>
                                                            );
                                                        })}
                                                    </div>
                                                ))}
                                            </div>
                                        </div>
                                    );
                                })()}

                                {!isAdminRole && (
                                    <div className="mt-3 flex items-center justify-between">
                                        <div>
                                            {!matrixIsNew && selectedRole && !selectedRole.isSystem && (
                                                <LinkAction danger disabled={roleSaving} onClick={() => void deleteRole(selectedRole)}>
                                                    删除角色
                                                </LinkAction>
                                            )}
                                        </div>
                                        <div className="flex items-center gap-2">
                                            {!matrixIsNew && selectedRole && (
                                                <Btn
                                                    onClick={() => {
                                                        setMatrix(new Set(selectedRole.permissions ?? []));
                                                        setMatrixName(selectedRole.name ?? "");
                                                    }}
                                                    disabled={!dirty}
                                                >
                                                    取消修改
                                                </Btn>
                                            )}
                                            <Btn variant="primary" disabled={roleSaving || (!dirty && !matrixIsNew)} onClick={() => requestSaveRole()}>
                                                {roleSaving ? "保存中…" : matrixIsNew ? "创建角色" : "保存"}
                                            </Btn>
                                        </div>
                                    </div>
                                )}
                            </>
                        ) : (
                            <div className="flex flex-1 items-center justify-center text-[13px] text-(--muted-foreground)">
                                {loading ? "加载中…" : "请从左侧选择或新建一个角色"}
                            </div>
                        )}
                    </div>
                </div>
            )}

            {/* 添加 / 编辑成员抽屉 */}
            <Drawer
                title={editing ? `编辑成员：${editing.name ?? ""}` : "添加成员"}
                placement="right"
                width={480}
                open={drawerOpen}
                onClose={() => setDrawerOpen(false)}
                destroyOnHidden
            >
                <Form form={memberForm} layout="vertical" className="text-[13px]">
                    <div className="mb-2 text-[13px] font-medium text-(--foreground)">基本信息</div>
                    <Form.Item label="成员姓名" name="name" rules={[{ required: true, whitespace: true, message: "请填写成员姓名" }]}>
                        <Input placeholder="请输入姓名" />
                    </Form.Item>
                    <Form.Item
                        label="手机号"
                        name="phone"
                        rules={[
                            { required: true, message: "请填写 11 位手机号" },
                            { validator: (_, v) => (!v || /^1\d{10}$/.test(String(v)) ? Promise.resolve() : Promise.reject(new Error("手机号需为 11 位数字且以 1 开头"))) },
                        ]}
                    >
                        <Input placeholder="请输入手机号" maxLength={11} />
                    </Form.Item>
                    <Form.Item label="邮箱" name="email">
                        <Input placeholder="选填" />
                    </Form.Item>

                    <div className="mb-2 mt-2 text-[13px] font-medium text-(--foreground)">分配角色</div>
                    <Form.Item name="roleId" rules={[{ required: true, message: "请选择角色" }]}>
                        <AntSelect placeholder="请选择角色" options={roleOptions} className="w-full" />
                    </Form.Item>
                    {drawerRole && (
                        <div className="mb-2 rounded-lg border border-(--border) bg-(--muted) px-4 py-3">
                            {drawerRole.isAdmin && (
                                <Alert
                                    type="warning"
                                    showIcon
                                    className="mb-2"
                                    message="账套管理员拥有本账套全部权限，请谨慎分配。"
                                />
                            )}
                            <div className="text-[13px] font-medium text-(--foreground)">{drawerRole.name}</div>
                            <div className="mt-1 whitespace-pre-line text-[12.5px] leading-5 text-(--muted-foreground)">
                                {drawerRole.permissionText || summarizePermissions(catalog, drawerRole.permissions ?? [])}
                            </div>
                            <div className="mt-2 text-right">
                                <LinkAction onClick={() => setViewRole(drawerRole)}>查看完整权限 →</LinkAction>
                            </div>
                        </div>
                    )}
                    {Boolean(editing?.isOwner) && (
                        <div className="mb-2 text-[12px] text-(--muted-foreground)">创建者固定为账套管理员，不能更换角色。</div>
                    )}

                    {!editing && (
                        <>
                            <div className="mb-2 mt-4 text-[13px] font-medium text-(--foreground)">登录账号</div>
                            <Form.Item
                                label="开通密码登录（选填）"
                                name="password"
                                extra="留空则仅登记成员；填写初始密码后，后端按手机号+密码开通可登录账号（8～64 位）。"
                                rules={[{ validator: (_, v) => (!v || (String(v).length >= 8 && String(v).length <= 64) ? Promise.resolve() : Promise.reject(new Error("初始密码长度需为 8～64 位"))) }]}
                            >
                                <Input.Password placeholder="选填初始密码" />
                            </Form.Item>
                        </>
                    )}
                </Form>
                <div className="flex items-center justify-end gap-2 border-t border-(--border) pt-4">
                    <Btn onClick={() => setDrawerOpen(false)}>取消</Btn>
                    <Btn variant="primary" disabled={saving} onClick={() => void saveMember()}>
                        {saving ? "保存中…" : editing ? "保存" : "确认添加"}
                    </Btn>
                </div>
            </Drawer>

            {/* 邀请成员抽屉 */}
            <Drawer
                title="邀请成员"
                placement="right"
                width={480}
                open={inviteOpen}
                onClose={() => setInviteOpen(false)}
                destroyOnHidden
            >
                <Form form={inviteForm} layout="vertical" className="text-[13px]">
                    <div className="mb-2 text-[13px] font-medium text-(--foreground)">被邀请人</div>
                    <Form.Item label="姓名" name="name" rules={[{ required: true, whitespace: true, message: "请填写姓名" }]}>
                        <Input placeholder="请输入姓名" maxLength={20} />
                    </Form.Item>
                    <Form.Item
                        label="手机号"
                        name="phone"
                        rules={[
                            { required: true, message: "请填写 11 位手机号" },
                            { validator: (_, v) => (!v || /^1\d{10}$/.test(String(v)) ? Promise.resolve() : Promise.reject(new Error("手机号需为 11 位数字且以 1 开头"))) },
                        ]}
                    >
                        <Input placeholder="被邀请人登录手机号" maxLength={11} />
                    </Form.Item>
                    <Form.Item label="邮箱" name="email">
                        <Input placeholder="选填" />
                    </Form.Item>
                    <div className="mb-2 mt-2 text-[13px] font-medium text-(--foreground)">分配角色</div>
                    <Form.Item name="roleId" rules={[{ required: true, message: "请选择角色" }]}>
                        <AntSelect placeholder="请选择角色" options={roleOptions} className="w-full" />
                    </Form.Item>
                    <div className="rounded-lg border border-(--border) bg-(--muted) px-4 py-3 text-[12.5px] leading-5 text-(--muted-foreground)">
                        被邀请人将收到接受链接，用该手机号验证码登录（未注册会自动建号）后自助接受并设置密码，无需你代为设置。邀请 7 天内有效。
                    </div>
                </Form>
                <div className="flex items-center justify-end gap-2 border-t border-(--border) pt-4">
                    <Btn onClick={() => setInviteOpen(false)}>取消</Btn>
                    <Btn variant="primary" disabled={inviteSaving} onClick={() => void submitInvite()}>
                        {inviteSaving ? "发送中…" : "发送邀请"}
                    </Btn>
                </div>
            </Drawer>


            {viewRole && (
                <Dialog
                    title={`角色权限：${viewRole.name}`}
                    width={640}
                    onClose={() => setViewRole(null)}
                    footer={<Btn onClick={() => setViewRole(null)}>关闭</Btn>}
                >
                    <div className="max-h-[60vh] space-y-3 overflow-auto">
                        {catalog
                            .map((m) => ({
                                module: m,
                                acts: (m.actions ?? []).filter((a) => (viewRole.permissions ?? []).includes(`${m.key}.${a.key}`)),
                            }))
                            .filter((x) => x.acts.length > 0)
                            .map((x) => (
                                <div key={x.module.key} className="flex items-start gap-3 text-[13px]">
                                    <span className="w-[140px] shrink-0 font-medium text-(--foreground)">{x.module.name}</span>
                                    <span className="flex flex-1 flex-wrap gap-2">
                                        {x.acts.map((a) => (
                                            <span key={a.key} className="rounded bg-(--muted) px-2 py-0.5 text-[12px] text-(--muted-foreground)">
                                                {a.name}
                                            </span>
                                        ))}
                                    </span>
                                </div>
                            ))}
                        {(viewRole.permissions ?? []).length === 0 && <div className="text-[13px] text-(--muted-foreground)">该角色暂无权限。</div>}
                    </div>
                </Dialog>
            )}

            {/* 权限变更预览 */}
            {preview && (
                <Dialog
                    title="确认修改角色权限"
                    width={520}
                    onClose={() => setPreview(null)}
                    footer={
                        <div className="flex items-center justify-end gap-2">
                            <Btn onClick={() => setPreview(null)}>取消</Btn>
                            <Btn variant="primary" disabled={roleSaving} onClick={() => void commitRole()}>
                                {roleSaving ? "保存中…" : "确认修改"}
                            </Btn>
                        </div>
                    }
                >
                    <div className="space-y-3 text-[13px]">
                        <div>
                            角色：<span className="font-medium text-(--foreground)">{selectedRole?.name}</span>
                        </div>
                        {preview.added.length > 0 && (
                            <div>
                                <div className="mb-1 text-(--muted-foreground)">新增权限</div>
                                <ul className="space-y-0.5">
                                    {preview.added.map((t) => (
                                        <li key={t} className="text-(--success)">
                                            + {t}
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        )}
                        {preview.removed.length > 0 && (
                            <div>
                                <div className="mb-1 text-(--muted-foreground)">移除权限</div>
                                <ul className="space-y-0.5">
                                    {preview.removed.map((t) => (
                                        <li key={t} className="text-(--danger)">
                                            - {t}
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        )}
                        <div className="rounded-lg bg-(--table-zebra-bg) px-3 py-2 text-[12.5px] leading-5 text-(--muted-foreground)">
                            受影响成员：{affectedMembers.filter((m) => m.enabled).length} 名启用，
                            {affectedMembers.filter((m) => !m.enabled).length} 名停用。停用成员重新启用后将使用新权限。
                        </div>
                    </div>
                </Dialog>
            )}

            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 老板看账（已接后端：财务概要本期 / 本年累计 / 同比 / 环比） ---------- */

const bossMoney = (value: number | null | undefined) =>
    (value ?? 0).toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const bossPct = (value: number | null | undefined) => {
    if (value === null || value === undefined) return "—";
    return `${value > 0 ? "+" : ""}${value.toFixed(2)}%`;
};

/** 经营成果（流量类）展示行。 */
const BOSS_PROFIT_ITEMS = ["营业收入", "营业成本", "期间费用", "利润总额", "净利润"];

/** 财务状况（存量类）展示行。 */
const BOSS_BALANCE_ITEMS = ["资产总额", "负债总额", "所有者权益", "应收款", "应付款", "应交税费"];

export function Boss() {
    const { accountSetId, token } = useAccountContext();
    const base = useDefaultAccountingPeriod();
    const [year, setYear] = useState(base.year);
    const [month, setMonth] = useState(base.month);
    const [data, setData] = useState<FinancialSummaryDto | null>(null);
    const [loading, setLoading] = useState(false);
    const [toast, setToast] = useState<string | null>(null);

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        try {
            setData(await new ReportsApi(apiConfig(token)).accountsetsAccountSetIdReportsFinancialSummaryGet({ accountSetId, year, month }));
        } catch (err) {
            setToast(await apiErrorMessage(err, "加载财务概要失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, year, month]);

    useEffect(() => {
        void load();
    }, [load]);

    function shift(delta: number) {
        const total = year * 12 + (month - 1) + delta;
        setYear(Math.floor(total / 12));
        setMonth((total % 12) + 1);
    }

    const row = (item: string) => (data?.rows ?? []).find((r) => r.item === item);
    const current = (item: string) => row(item)?.currentAmount ?? 0;
    const ytd = (item: string) => row(item)?.yearToDateAmount ?? 0;

    const revenue = current("营业收入");
    const netProfit = current("净利润");
    const cashNet = current("资金收支");
    const debtRatio = current("资产负债率(%)");
    const revenueMom = row("营业收入")?.currentMomPercent;
    const revenueYoy = row("营业收入")?.currentYoyPercent;
    const profitYtd = ytd("净利润");
    const revenueYtd = ytd("营业收入");
    const cashIn = current("资金收入");
    const cashOut = current("资金支付");

    const cards = [
        { title: "本月营业收入", value: bossMoney(revenue), hint: `环比 ${bossPct(revenueMom)} · 同比 ${bossPct(revenueYoy)}`, color: "var(--brand)" },
        { title: "本月净利润", value: bossMoney(netProfit), hint: `本年累计 ${bossMoney(profitYtd)}`, color: netProfit >= 0 ? "var(--tone-green)" : "var(--tone-red)" },
        { title: "本月资金收支", value: bossMoney(cashNet), hint: `收 ${bossMoney(cashIn)} · 付 ${bossMoney(cashOut)}`, color: cashNet >= 0 ? "var(--tone-green)" : "var(--tone-red)" },
        { title: "资产负债率", value: `${(debtRatio ?? 0).toFixed(2)}%`, hint: `资产 ${bossMoney(current("资产总额"))}`, color: "var(--brand)" },
    ];

    const verdict = [
        cashNet >= 0
            ? `本月资金净流入 ${bossMoney(cashNet)} 元，账面资金相对宽裕。`
            : `本月资金净流出 ${bossMoney(Math.abs(cashNet))} 元，需关注回款与付款节奏。`,
        netProfit >= 0
            ? `本月实现净利润 ${bossMoney(netProfit)} 元，收入利润率约 ${revenue === 0 ? "—" : `${((netProfit / revenue) * 100).toFixed(2)}%`}。`
            : `本月亏损 ${bossMoney(Math.abs(netProfit))} 元，建议复核成本与期间费用。`,
        `截至本月底应收款 ${bossMoney(current("应收款"))} 元、应付款 ${bossMoney(current("应付款"))} 元，应交税费 ${bossMoney(current("应交税费"))} 元。`,
    ];

    return (
        <Page>
            <ToolRow
                left={
                    <PeriodStepper
                        text={`${year}年${month}月`}
                        onPrev={() => shift(-1)}
                        onNext={() => shift(1)}
                        value={{ year, month }}
                        onPick={(p) => {
                            setYear(p.year);
                            setMonth(p.month);
                        }}
                    />
                }
                right={<RefreshIcon onClick={() => void load()} />}
            />

            <div className="mx-auto max-w-[1040px] w-full px-4 pb-6">
                <div className="grid grid-cols-4 gap-4">
                    {cards.map((c) => (
                        <div key={c.title} className="rounded-lg bg-(--muted) p-5">
                            <div className="text-[13px] text-(--muted-foreground)">{c.title}</div>
                            <div className="mt-2 text-[22px] font-bold tabular-nums" style={{ color: c.color }}>{c.value}</div>
                            <div className="mt-1 text-[12px] text-(--muted-foreground)">{c.hint}</div>
                        </div>
                    ))}
                </div>

                <div className="mt-4 grid grid-cols-3 gap-4">
                    <div className="col-span-2 rounded-lg bg-(--muted) p-5">
                        <div className="flex items-center justify-between">
                            <span className="text-[14px] font-semibold text-(--foreground)">经营成果</span>
                            <span className="text-[12px] text-(--muted-foreground)">{data?.periodText ?? `${year}年${month}月`}</span>
                        </div>
                        <div className="mt-3">
                        <AntTable
                            pagination={false}
                            rowKey={(x) => x.item}
                            scroll={{ x: "max-content" }}
                            dataSource={BOSS_PROFIT_ITEMS.map((item) => ({ item, r: row(item) }))}
                            columns={[
                                { title: "项目", render: (_, x) => <span className={x.item === "净利润" || x.item === "利润总额" ? "font-medium" : ""}>{x.item}</span> },
                                { title: "本期", align: "right", render: (_, x) => bossMoney(x.r?.currentAmount) },
                                { title: "本年累计", align: "right", render: (_, x) => bossMoney(x.r?.yearToDateAmount) },
                                { title: "同比", align: "right", render: (_, x) => bossPct(x.r?.currentYoyPercent) },
                                { title: "环比", align: "right", render: (_, x) => bossPct(x.r?.currentMomPercent) },
                            ]}
                        />
                        </div>
                    </div>

                    <div className="rounded-lg bg-(--muted) p-5">
                        <div className="text-[14px] font-semibold text-(--foreground)">财务状况（期末）</div>
                        <div className="mt-3 flex flex-col">
                            {BOSS_BALANCE_ITEMS.map((item) => (
                                <div key={item} className="flex items-center justify-between border-b border-(--border) py-2 last:border-b-0">
                                    <span className="text-[13px] text-(--muted-foreground)">{item}</span>
                                    <span className="text-[13px] font-medium tabular-nums text-(--foreground)">{bossMoney(current(item))}</span>
                                </div>
                            ))}
                        </div>
                    </div>
                </div>

                <div className="mt-4 rounded-lg bg-(--brand-soft) p-6">
                    <div className="text-[14px] font-semibold text-(--brand)">本月经营解读</div>
                    <div className="mt-3 flex flex-col gap-2 text-[13px] leading-6 text-(--foreground)">
                        {verdict.map((t) => (
                            <span key={t} className="flex gap-2">
                                <span className="text-(--brand)">•</span> {t}
                            </span>
                        ))}
                        <span className="mt-1 text-[12px] text-(--muted-foreground)">
                            本年累计收入 {bossMoney(revenueYtd)} 元，累计净利润 {bossMoney(profitYtd)} 元；以上数据均按已记账凭证实时计算。
                        </span>
                    </div>
                </div>

                {loading && <div className="mt-3 text-center text-[12px] text-(--muted-foreground)">加载中…</div>}
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 备份恢复（备份数据包已接后端：整账套 JSON 导出 + 恢复） ---------- */

const BACKUP_TABS = ["备份数据包", "归档Excel", "归档PDF", "文件下载中心", "审计对接"];

/** 二进制下载：fetch + blob + a[download]，返回错误文案（成功返回 null）。 */
async function settingsDownload(url: string, token: string, fallbackName: string): Promise<string | null> {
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
async function settingsUpload<T>(url: string, token: string, file: File): Promise<{ data?: T; error?: string }> {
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

export function Backup() {
    const { accountSetId, token } = useAccountContext();
    const { run: withStepUp } = useStepUp();
    const [tab, setTab] = useState(0);
    const period = useDefaultAccountingPeriod();
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [restoreFile, setRestoreFile] = useState<File | null>(null);
    const [restoreChecked, setRestoreChecked] = useState(false);
    const [restoreResult, setRestoreResult] = useState<BackupRestoreResultDto | null>(null);
    const [lastBackup, setLastBackup] = useState<string | null>(null);
    const [auditBusy, setAuditBusy] = useState(false);
    const [auditSoftware, setAuditSoftware] = useState("通用 Excel");
    const [archiveBusy, setArchiveBusy] = useState(false);
    const fileRef = useRef<HTMLInputElement>(null);
    const isAudit = tab === 4;

    /** 归档导出：excel / pdf。 */
    const doArchive = async (kind: "excel" | "pdf") => {
        if (!token || !accountSetId || archiveBusy) {
            return;
        }
        setArchiveBusy(true);
        try {
            const err = await settingsDownload(`/api/accountsets/${accountSetId}/audit/archive/${kind}`, token, kind === "excel" ? "账套归档.xlsx" : "账套归档.pdf");
            if (err) {
                setToast(err);
            }
        } catch {
            setToast("归档失败，请稍后重试。");
        } finally {
            setArchiveBusy(false);
        }
    };

    /** 审计一键提取：导出该期间的多页签 Excel 取数包。 */
    const doAuditExtract = async () => {
        if (!token || !accountSetId || auditBusy) {
            return;
        }
        setAuditBusy(true);
        try {
            const suffix = `${period.year}${String(period.month).padStart(2, "0")}`;
            const err = await settingsDownload(
                `/api/accountsets/${accountSetId}/audit/extract?year=${period.year}&month=${period.month}`,
                token,
                `审计取数_${suffix}.xlsx`,
            );
            if (err) {
                setToast(err);
            }
        } catch {
            setToast("审计取数失败，请稍后重试。");
        } finally {
            setAuditBusy(false);
        }
    };

    /** 下载整账套备份数据包（JSON，含科目期初 / 凭证 / 发票 / 资产 / 费用单据等全部业务表）。 */
    const doBackup = async () => {
        if (!token || !accountSetId || busy) {
            return;
        }
        setBusy(true);
        try {
            const err = await settingsDownload(`/api/accountsets/${accountSetId}/backup`, token, "账套备份.json");
            if (err) {
                setToast(err);
            } else {
                setLastBackup(new Date().toLocaleString("zh-CN"));
            }
        } finally {
            setBusy(false);
        }
    };

    /** 从数据包恢复：清空账套现有业务数据后按备份原样写回。 */
    const doRestore = async () => {
        if (!token || !accountSetId || !restoreFile || busy) {
            return;
        }
        if (!restoreChecked) {
            setToast("请先勾选风险确认。");
            return;
        }
        setBusy(true);
        try {
            const body = await withStepUp(async (extra) => {
                const form = new FormData();
                form.append("file", restoreFile);
                const res = await fetch(`/api/accountsets/${accountSetId}/backup/restore`, {
                    method: "POST",
                    headers: { Authorization: `Bearer ${token}`, ...extra },
                    body: form,
                });
                const parsed = await res.json().catch(() => null);
                if (!res.ok) {
                    const message = parsed && typeof parsed === "object" && "message" in parsed
                        ? String((parsed as { message?: unknown }).message ?? "")
                        : "";
                    const error = new Error(message || `恢复失败（HTTP ${res.status}）`) as Error & { status?: number };
                    error.status = res.status;
                    throw error;
                }
                return parsed as BackupRestoreResultDto;
            });
            setRestoreResult(body);
            setRestoreFile(null);
            setRestoreChecked(false);
        } catch (err) {
            setToast(err instanceof Error ? err.message : "恢复失败，请重试。");
        } finally {
            setBusy(false);
        }
    };

    return (
        <Page tabs={BACKUP_TABS} active={tab} onTabChange={setTab}>
            {tab === 0 && (
                <>
                    <ToolRow
                        left={
                            <>
                                <Btn variant="primary" disabled={busy} title="导出账套全部业务数据为 JSON 备份文件" onClick={() => void doBackup()}>
                                    开始备份
                                </Btn>
                                <Btn disabled={busy} title="从此前下载的备份数据包恢复（覆盖现有数据）" onClick={() => fileRef.current?.click()}>
                                    上传本地备份
                                </Btn>
                                <input
                                    ref={fileRef}
                                    type="file"
                                    accept=".json"
                                    className="hidden"
                                    onChange={(e) => {
                                        const file = e.target.files?.[0] ?? null;
                                        e.target.value = "";
                                        if (file) {
                                            setRestoreFile(file);
                                            setRestoreChecked(false);
                                        }
                                    }}
                                />
                            </>
                        }
                        right={
                            <span className="text-[13px] text-(--muted-foreground)">
                                {lastBackup ? `上次备份：${lastBackup}` : "尚未备份"}
                            </span>
                        }
                    />
                    <div className="mx-auto max-w-[980px] w-full flex-1 px-4">
                        <AntTable
                            pagination={false}
                            dataSource={[]}
                            scroll={{ x: "max-content" }}
                            locale={{ emptyText: <EmptyTip text="备份文件实时下载到本地，不在服务器留存；恢复时选择本地数据包即可" /> }}
                            columns={[
                                { title: "备份名称" },
                                { title: "日期" },
                                { title: "文件大小" },
                                { title: "操作人" },
                                { title: "操作", fixed: "right" },
                            ]}
                        />
                        <div className="mt-8 flex flex-col gap-2 pb-8 text-[12px] leading-5 text-(--muted-foreground)">
                            <span>备份数据包 → “备份”整个账套的数据（✅支持下载到本地和数据恢复，⚪不支持在线预览）</span>
                            <span>归档Excel和归档PDF → 将整个账套的核心账簿归档成 Excel 或 PDF 文件（✅支持下载到本地，⚪不支持数据恢复）</span>
                        </div>
                    </div>
                </>
            )}
            {tab === 1 || tab === 2 ? (
                <>
                    <ToolRow
                        left={
                            <>
                                <Btn variant="primary" onClick={() => void doArchive(tab === 1 ? "excel" : "pdf")} disabled={archiveBusy}>
                                    {archiveBusy ? "归档中…" : "开始归档"}
                                </Btn>
                                <span className="text-[12px] text-(--muted-foreground)">
                                    {tab === 1 ? "导出多页签 Excel：归档说明 / 科目余额表 / 凭证清单 / 凭证分录" : "导出 PDF：封面 + 科目余额表 + 凭证分录总表"}
                                </span>
                            </>
                        }
                    />
                    <div className="mx-auto max-w-[980px] w-full rounded-2xl bg-(--table-zebra-bg) p-5 text-[13px] leading-7 text-(--foreground)">
                        <div className="font-bold">归档说明:</div>
                        <div>① 归档范围：账套基本信息、全部末级科目余额（建档期初 + 全部凭证累计发生）、全部凭证清单与分录；</div>
                        <div>② 归档文件实时生成并下载到本地，不在服务器留存；</div>
                        <div>③ 归档 ≠ 备份：归档文件用于查阅与打印，不能用于恢复数据；需要恢复请使用「备份数据包」。</div>
                    </div>
                </>
            ) : null}
            {tab === 3 && (
                <>
                    <WipNotice text="文件下载中心界面复刻，暂未接入文件存储；备份与归档文件均直接下载到本地。" />
                    <ToolRow left={<WipBtn>删除</WipBtn>} right={<RefreshIcon />} />
                    <div className="mx-auto max-w-[980px] w-full flex-1 px-4">
                        <AntTable
                            pagination={false}
                            dataSource={[]}
                            scroll={{ x: "max-content" }}
                            locale={{ emptyText: <EmptyTip /> }}
                            columns={[
                                { title: "" },
                                { title: "文件名称" },
                                { title: "来源类型" },
                                { title: "来源位置" },
                                { title: "日期" },
                                { title: "文件大小" },
                                { title: "操作人" },
                                { title: "操作", fixed: "right" },
                            ]}
                        />
                    </div>
                </>
            )}
            {isAudit && (
                <div className="mx-auto mt-6 max-w-[1000px] w-full px-4">
                    <div className="flex min-h-[300px] items-center justify-between rounded-lg bg-(--brand-soft) px-12 py-10">
                        <div>
                            <div className="text-[22px] font-bold text-(--foreground)">审计无忧，一键提取</div>
                            <div className="mt-2 text-[13px] text-(--muted-foreground)">按期间导出科目余额表、凭证清单与凭证分录，审计软件可直接取数。</div>
                            <div className="mt-4 flex items-center gap-2">
                                <span className="text-[13px] text-(--muted-foreground)">审计软件：</span>
                                <Select
                                    value={auditSoftware}
                                    onChange={setAuditSoftware}
                                    options={["通用 Excel", "主流审计软件", "审计底稿模板"]}
                                    className="w-[160px]"
                                />
                            </div>
                            <div className="mt-2 flex items-center gap-2">
                                <span className="text-[13px] text-(--muted-foreground)">取数期间：</span>
                                <span className="rounded-md bg-(--muted) px-3 py-1.5 text-[13px] text-(--foreground)">
                                    {period.year}年{String(period.month).padStart(2, "0")}月
                                </span>
                                <span className="text-[12px] text-(--muted-foreground)">（期间取账套当前会计期间）</span>
                            </div>
                            <div className="mt-5">
                                <Btn variant="primary" onClick={() => void doAuditExtract()} disabled={auditBusy}>
                                    {auditBusy ? "生成中…" : "一键提取"}
                                </Btn>
                            </div>
                        </div>
                        <div className="flex flex-col gap-2 text-right text-[13px] text-(--muted-foreground)">
                            <span>安全授权，取数方便</span>
                            <span>科目余额表 / 凭证清单 / 凭证分录 / 取数说明</span>
                            <span>标准 xlsx，可直接导入 {auditSoftware}</span>
                        </div>
                    </div>
                </div>
            )}
            {/* 恢复风险确认 */}
            {restoreFile && !restoreResult && (
                <Dialog
                    title="确认恢复"
                    width={520}
                    onClose={() => setRestoreFile(null)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" disabled={busy} onClick={() => void doRestore()}>
                                确定恢复
                            </Btn>
                            <Btn onClick={() => setRestoreFile(null)}>取消</Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-3 px-1 text-[13px] leading-6 text-(--foreground)">
                        <div>
                            将从数据包 <b>{restoreFile.name}</b> 恢复账套数据：现有全部业务数据（凭证、发票、日记账、资产、费用单据、员工工资等）会被
                            <b className="text-(--danger)"> 清空后写回备份内容</b>，操作不可撤销。
                        </div>
                        <CheckBox
                            label="我已知晓恢复将覆盖账套现有数据，并确认数据包属于当前账套"
                            checked={restoreChecked}
                            onChange={setRestoreChecked}
                        />
                    </div>
                </Dialog>
            )}
            {/* 恢复结果 */}
            {restoreResult && (
                <Dialog
                    title="恢复完成"
                    width={520}
                    onClose={() => setRestoreResult(null)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" onClick={() => setRestoreResult(null)}>
                                确定
                            </Btn>
                        </div>
                    }
                >
                    <div className="flex flex-col gap-2 px-1 text-[13px] leading-6 text-(--foreground)">
                        <div>
                            共恢复 <b>{restoreResult.totalRows ?? 0}</b> 行业务数据
                            {restoreResult.backedUpAt ? `（备份时间：${new Date(restoreResult.backedUpAt).toLocaleString("zh-CN")}）` : ""}。
                        </div>
                        {Object.entries(restoreResult.restored ?? {})
                            .filter(([, n]) => n > 0)
                            .map(([k, n]) => (
                                <div key={k} className="text-(--muted-foreground)">
                                    {k}：{n} 行
                                </div>
                            ))}
                        <div className="text-(--muted-foreground)">结账期间进度已随备份还原，刷新页面后生效。</div>
                    </div>
                </Dialog>
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 操作日志（已接后端） ---------- */

export function Log() {
    const { accountSetId, token } = useAccountContext();
    const period = useDefaultAccountingPeriod();
    const [rows, setRows] = useState<OperationLogDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [start, setStart] = useState(period.startDate);
    const [end, setEnd] = useState(period.endDate);
    const [keyword, setKeyword] = useState("");

    const load = useCallback(async () => {
        if (!accountSetId) return;
        setLoading(true);
        setError(null);
        try {
            setRows(
                await new OperationLogsApi(apiConfig(token)).accountsetsAccountSetIdOperationlogsGet({
                    accountSetId,
                    // 后端为 DateTime 参数（存 UTC 时间戳）：按本地时区取当日 0 点至 23:59:59 再序列化。
                    start: start ? new Date(`${start}T00:00:00`) : undefined,
                    end: end ? new Date(`${end}T23:59:59`) : undefined,
                    keyword: keyword || undefined,
                }),
            );
        } catch (err) {
            setRows([]);
            setError(await apiErrorMessage(err, "加载操作日志失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token, start, end, keyword]);

    useEffect(() => {
        void load();
    }, [load]);

    const cols: Col[] = [
        { key: "uid", title: "用户ID", width: "110px", align: "right" },
        { key: "uname", title: "用户姓名", width: "120px" },
        { key: "type", title: "日志类型", width: "120px" },
        { key: "module", title: "模块", width: "140px" },
        { key: "log", title: "日志" },
        { key: "time", title: "操作时间", width: "170px" },
    ];
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <DateInput
                            value={start}
                            onChange={setStart}
                            className="w-[150px]"
                            presetKeys={["last7DaysStart", "last30DaysStart", "monthStart", "lastMonthStart"]}
                        />
                        <span className="text-(--muted-foreground)">至</span>
                        <DateInput
                            value={end}
                            onChange={setEnd}
                            className="w-[150px]"
                            presetKeys={["today", "monthEnd", "lastMonthEnd"]}
                        />
                        <TextInput value={keyword} onChange={setKeyword} placeholder="请输入日志的关键字搜索" className="w-[260px]" />
                        <Btn variant="primary" onClick={() => void load()}>查询</Btn>
                        <RefreshIcon />
                    </>
                }
            />
            {error && <div className="px-4 text-[13px] text-(--danger)">{error}</div>}
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={rows.map((l) => ({
                        uid: l.userId,
                        uname: l.userName,
                        type: l.type,
                        module: l.module,
                        log: l.log,
                        time: l.time ? new Date(l.time).toLocaleString("zh-CN") : "",
                    }))}
                    empty={loading ? <EmptyTip text="加载中…" /> : <EmptyTip />}
                />
            </div>
            <Pager total={rows.length} />
        </Page>
    );
}

/* ---------- 关联云发票 / 关联进销存（能力引导页） ---------- */

/* ---------- 关联云发票 / 关联进销存（建设中：后端暂无外部系统关联能力） ---------- */

function RelationTable({ cols2 }: { cols2: string }) {
    const accountSet = useCurrentAccountSet();
    return (
        <AntTable
            pagination={false}
            rowKey={() => "rel"}
            scroll={{ x: "max-content" }}
            dataSource={[{ account: accountSet?.companyName || accountSet?.name || "账套" }]}
            columns={[
                { title: "关联状态", width: 130, render: () => <StatusPill tone="gray">未关联</StatusPill> },
                { title: "财务软件账套", width: 240, dataIndex: "account" },
                { title: cols2 },
                { title: "操作", fixed: "right", width: 100, render: () => <span className="text-[12px] text-(--muted-foreground)">关联功能建设中 <WipTag /></span> },
            ]}
        />
    );
}

function StepCard({ title, desc }: { title: string; desc: string }) {
    return (
        <div className="flex-1 rounded-lg bg-(--muted) p-5 text-center">
            <div className="mx-auto flex h-10 w-10 items-center justify-center rounded-full bg-(--brand-soft) text-[18px] text-(--brand)">✓</div>
            <div className="mt-3 text-[14px] font-bold text-(--foreground)">{title}</div>
            <div className="mt-2 text-[12px] leading-5 text-(--muted-foreground)">{desc}</div>
        </div>
    );
}

export function EisRelation() {
    const [helpOpen, setHelpOpen] = useState(false);
    return (
        <Page>
            <WipNotice text="关联云发票界面复刻，尚未接入后端：发票关联与自动凭证能力待建设。" />
            <ToolRow
                left={
                    <button
                        type="button"
                        onClick={() => setHelpOpen(true)}
                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                    >
                        查看帮助
                    </button>
                }
                right={<RefreshIcon />}
            />
            <div className="mx-auto max-w-[980px] w-full px-4 pb-8">
                <RelationTable cols2="云发票企业" />
                <div className="mt-8 mb-3 text-[14px] font-bold text-(--foreground)">操作指引:</div>
                <div className="flex items-center gap-2">
                    <StepCard title="关联云发票企业" desc="拥有财务软件的关联云发票权限，且是云发票的系统管理员才有权限设置关联" />
                    <span className="text-(--muted-foreground)">›</span>
                    <StepCard title="开具发票" desc="云发票支持立即开票、批量开票、单据开票、复制开票等多种开票方式" />
                    <span className="text-(--muted-foreground)">›</span>
                    <StepCard title="自动生成凭证" desc="选择发票数据生成凭证" />
                </div>
                <div className="mt-8 mb-6 flex h-[120px] items-center justify-between rounded-2xl bg-(--brand-soft) px-10">
                    <span className="text-[22px] font-bold text-(--brand)">云财发票</span>
                    <span className="text-[13px] text-(--muted-foreground)">一站式数电发票服务平台</span>
                    <WipBtn>立即使用 <WipTag /></WipBtn>
                </div>
            </div>
            {helpOpen && (
                <Dialog
                    title="关联云发票 · 使用帮助"
                    width={560}
                    onClose={() => setHelpOpen(false)}
                    footer={
                        <Btn variant="primary" onClick={() => setHelpOpen(false)}>
                            我知道了
                        </Btn>
                    }
                >
                    <ol className="m-0 flex list-decimal flex-col gap-2 pl-5 text-[13px] leading-6 text-(--foreground)">
                        <li>由云发票的系统管理员发起关联；操作人需要同时拥有财务软件的关联云发票权限。</li>
                        <li>关联后，云发票开具的销项发票可按开票日期同步到本系统发票池，无需再手工导入。</li>
                        <li>在「销项发票」中勾选已同步的发票即可生成凭证；凭证科目按发票方向与商品明细匹配。</li>
                        <li>解除关联后不再同步新发票，已生成的凭证与历史发票不受影响。</li>
                    </ol>
                    <div className="mt-4 rounded-lg bg-(--table-zebra-bg) px-3 py-2 text-[12px] leading-5 text-(--muted-foreground)">
                        当前版本尚未接入云发票关联接口，本页为流程示意；关联状态与「立即使用」暂不可用。
                    </div>
                </Dialog>
            )}
        </Page>
    );
}

export function ScmRelation() {
    const [helpOpen, setHelpOpen] = useState(false);
    return (
        <Page>
            <WipNotice text="关联进销存界面复刻，尚未接入后端：业财关联与凭证自动生成能力待建设。" />
            <ToolRow
                left={
                    <button
                        type="button"
                        onClick={() => setHelpOpen(true)}
                        className="cursor-pointer text-[13px] text-(--brand) hover:underline"
                    >
                        查看帮助
                    </button>
                }
                right={<RefreshIcon />}
            />
            <div className="mx-auto max-w-[980px] w-full px-4 pb-8">
                <RelationTable cols2="进销存账套" />
                <div className="mt-8 mb-3 text-[14px] font-bold text-(--foreground)">操作指引:</div>
                <div className="flex items-center gap-2">
                    <StepCard title="关联进销存账套" desc="只有同时拥有财务软件和进销存的账套管理员才有权限设置关联" />
                    <span className="text-(--muted-foreground)">›</span>
                    <StepCard title="设置进销存核算参数" desc="检查确定进销存核算参数的设置" />
                    <span className="text-(--muted-foreground)">›</span>
                    <StepCard title="完善进销存基础资料" desc="设置进销存基础资料与财务软件账套的会计科目之间的对应关系" />
                    <span className="text-(--muted-foreground)">›</span>
                    <StepCard title="自动生成凭证" desc="选择进销存单据生成凭证" />
                </div>
                <div className="mt-8 mb-6 flex h-[120px] items-center gap-8 rounded-2xl bg-(--brand-soft) px-10">
                    <span className="flex gap-2">
                        {["采购", "销售", "库存", "财务"].map((t) => (
                            <span key={t} className="rounded bg-(--card) px-3 py-1 text-[12px] text-(--brand)">{t}</span>
                        ))}
                    </span>
                    <span className="flex-1 text-[13px] leading-5 text-(--muted-foreground)">
                        财务与业务数据不同步，核对数据费事费力，还总出错？您只需一个：云财业财
                        <br />
                        业财税完美融合，全面理顺企业内外部流程
                        <br />
                        做更懂中国企业的业财税一体化系统
                    </span>
                    <WipBtn>前往业财体验 <WipTag /></WipBtn>
                </div>
            </div>
            {helpOpen && (
                <Dialog
                    title="关联进销存 · 使用帮助"
                    width={560}
                    onClose={() => setHelpOpen(false)}
                    footer={
                        <Btn variant="primary" onClick={() => setHelpOpen(false)}>
                            我知道了
                        </Btn>
                    }
                >
                    <ol className="m-0 flex list-decimal flex-col gap-2 pl-5 text-[13px] leading-6 text-(--foreground)">
                        <li>由同时拥有财务软件与进销存权限的账套管理员发起关联。</li>
                        <li>关联后先在进销存中确认核算参数，再把存货、客户、供应商等基础资料对应到财务账套的会计科目。</li>
                        <li>采购、销售、库存单据可按期间同步到本系统，勾选后按对应科目自动生成凭证。</li>
                        <li>解除关联不会删除已生成的凭证和历史单据，只停止后续同步。</li>
                    </ol>
                    <div className="mt-4 rounded-lg bg-(--table-zebra-bg) px-3 py-2 text-[12px] leading-5 text-(--muted-foreground)">
                        当前版本尚未接入进销存关联接口，本页为流程示意；关联状态与「前往业财体验」暂不可用。
                    </div>
                </Dialog>
            )}
        </Page>
    );
}

/* ---------- 旧账导入（已接后端：科目余额表 → 期初余额） ---------- */

export function ImportOld() {
    const { accountSetId, token } = useAccountContext();
    const [busy, setBusy] = useState(false);
    const [toast, setToast] = useState<string | null>(null);
    const [result, setResult] = useState<OpeningBalanceImportResultDto | null>(null);
    const [fileName, setFileName] = useState<string | null>(null);
    const oldFileRef = useRef<HTMLInputElement>(null);

    async function downloadTemplate() {
        if (!token || !accountSetId) return;
        const err = await settingsDownload(`/api/accountsets/${accountSetId}/accounts/opening-balances/template`, token, "旧账导入_科目余额表.xlsx");
        if (err) setToast(err);
    }

    async function upload(file: File) {
        if (!token || !accountSetId) return;
        setBusy(true);
        setFileName(file.name);
        try {
            const { data, error } = await settingsUpload<OpeningBalanceImportResultDto>(
                `/api/accountsets/${accountSetId}/accounts/opening-balances/import`,
                token,
                file,
            );
            if (error || !data) {
                setToast(error ?? "导入失败。");
                return;
            }
            setResult(data);
        } catch {
            setToast("导入失败，请检查文件格式。");
        } finally {
            setBusy(false);
        }
    }

    return (
        <Page>
            {/* Page 卡片体 padding 为 0：纵向留白交给本容器的 padding + gap（子元素 margin 会穿透卡片体折叠出去），
                内容卡统一用 SectionCard，内边距由卡片组件自己承担。 */}
            <div className="flex flex-col gap-8 p-6">
                <div className="mx-auto w-full max-w-[1000px]"  >
                    <div className="mb-8 flex items-center justify-center">
                        {["选择导入方式", "下载模板并填写", "导入旧账数据"].map((t, i) => (
                            <div key={t} className="flex items-center">
                                <span className="flex items-center gap-2">
                                    <span className="flex h-7 w-7 items-center justify-center rounded-full bg-(--brand-fill) text-[13px] text-white">
                                        {i + 1}
                                    </span>
                                    <span className="text-[13px] text-(--brand)">{t}</span>
                                </span>
                                {i < 2 && <span className="mx-4 h-px w-24 bg-(--muted)" />}
                            </div>
                        ))}
                    </div>

                    <div className="flex flex-col items-center gap-4">
                        <div className="flex items-center gap-3 text-[13px] text-(--foreground)">
                            <span className="rounded bg-(--brand-soft) px-2 py-1 text-(--brand)">科目余额表导入</span>
                            <span>按科目编码把旧账余额写入本账套期初，支持借贷两列或单列余额 + 方向列。</span>
                        </div>
                        <div className="flex items-center gap-3">
                            <Btn onClick={() => void downloadTemplate()}>下载模板</Btn>
                            <Btn variant="primary" onClick={() => oldFileRef.current?.click()} disabled={busy}>
                                {busy ? "导入中…" : "选择文件导入"}
                            </Btn>
                            <input
                                ref={oldFileRef}
                                type="file"
                                accept=".xlsx,.xls"
                                className="hidden"
                                onChange={(e) => {
                                    const f = e.target.files?.[0];
                                    e.target.value = "";
                                    if (f) void upload(f);
                                }}
                            />
                        </div>
                        {fileName && <div className="text-[12px] text-(--muted-foreground)">已选择：{fileName}</div>}
                    </div>

                    {result && (
                        <div className="mt-8 rounded-lg bg-(--muted) p-4">
                            <div className="flex flex-wrap items-center gap-6 text-[13px]">
                                <span className="text-(--foreground)">新增录入 <b className="text-(--foreground)">{result.imported ?? 0}</b> 个科目</span>
                                <span className="text-(--foreground)">覆盖原有余额 <b className="text-(--foreground)">{result.updated ?? 0}</b> 个科目</span>
                                <span className="text-(--foreground)">借方合计 <b className="tabular-nums text-(--foreground)">{Number(result.totalDebit ?? 0).toFixed(2)}</b></span>
                                <span className="text-(--foreground)">贷方合计 <b className="tabular-nums text-(--foreground)">{Number(result.totalCredit ?? 0).toFixed(2)}</b></span>
                                <span className={result.balanced ? "text-(--success)" : "text-(--danger)"}>
                                    {result.balanced ? "✓ 试算平衡" : "✗ 试算不平衡"}
                                </span>
                            </div>
                            {(result.failures ?? []).length > 0 && (
                                <div className="mt-4">
                                    <div className="mb-2 text-[13px] font-medium text-(--danger)">未导入 {result.failures?.length} 行：</div>
                                    <AntTable
                                        pagination={false}
                                        rowKey={(f, i) => `${f.row}-${i}`}
                                        dataSource={(result.failures ?? []).slice(0, 50)}
                                        columns={[
                                            { title: "行号", dataIndex: "row" },
                                            { title: "科目编码", render: (_, f) => f.code || "—" },
                                            { title: "原因", dataIndex: "reason" },
                                        ]}
                                    />
                                </div>
                            )}
                        </div>
                    )}

                    <div className="mt-8 flex justify-center gap-6 text-[12px] text-(--muted-foreground)">
                        <span>在线导入旧账数据（需对接旧系统接口，暂未开放）</span>
                        <span>导账工具一键导入（暂未开放）</span>
                        <span>科目余额表导账（已开放）</span>
                    </div>
                </div>

                <div className="mx-auto w-full max-w-[640px] rounded-2xl bg-(--table-zebra-bg) p-5 text-[13px] leading-7 text-(--foreground)">
                    <div className="font-bold">导入说明:</div>
                    <div>① 仅迁移科目期初余额，历史凭证与明细账不随本次导入迁移；</div>
                    <div>② 科目编码必须与本账套一致，编码不存在或非末级科目的行会被跳过并在结果中列出；</div>
                    <div>③ 导入后请在「期初余额」页核对试算平衡，再开始本期记账。</div>
                </div>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

/* ---------- 重新初始化（已接后端） ---------- */

export function Reinit() {
    const { accountSetId, token } = useAccountContext();
    const { user } = useAuth();
    const { run: withStepUp } = useStepUp();
    const accountSet = useCurrentAccountSet();
    const [checked, setChecked] = useState(false);
    const [busy, setBusy] = useState(false);
    const [result, setResult] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    async function doReinit() {
        if (!checked) {
            setToast("请先勾选风险确认。");
            return;
        }
        if (!accountSet?.name) {
            setToast("尚未加载到账套信息，请稍后重试。");
            return;
        }

        if (!window.confirm("重新初始化将清空账套全部业务数据且不可恢复，确定继续吗？")) return;
        setBusy(true);
        try {
            const res = await withStepUp((h) =>
                new ReinitApi(apiConfigWithHeaders(token, h)).accountsetsAccountSetIdReinitPost({
                    accountSetId,
                    wipeRequest: {
                        // 确认口令 = 账套名称（后端要求与账套名完全一致）
                        confirmName: accountSet.name,
                        operatorUserId: user?.id ?? "",
                        operatorUserName: user?.displayName ?? user?.username ?? "",
                    },
                }),
            );
            const summary = Object.entries(res.wiped ?? {})
                .filter(([, n]) => n > 0)
                .map(([k, n]) => `${k} ${n} 条`)
                .join("、");
            setResult(summary ? `已清空：${summary}。结转/结账期间已退回启用期间。` : "账套已清空，期间已退回启用期间。");
        } catch (err) {
            setToast(await apiErrorMessage(err, "重新初始化失败。"));
        } finally {
            setBusy(false);
        }
    }

    return (
        <Page>
            <div className="flex flex-col items-center gap-6 px-6 py-8">
                <div className="w-full max-w-[1000px] rounded-lg bg-(--muted) px-8 py-8">
                    <div className="mx-auto flex w-full max-w-[640px] flex-col gap-5">
                        <Alert
                            type="error"
                            showIcon
                            title="重新初始化将彻底清空您在账套中录入的所有数据，并不可恢复，请慎重！！"
                        />
                        <div className="text-[14px] font-bold leading-6 text-(--foreground)">
                            您将要重新初始化账套：{accountSet?.name ?? "（加载中…）"}，以下数据将被永久删除：
                        </div>
                        <ol className="flex flex-col gap-2 rounded-xl bg-(--muted) p-4 text-[13px] leading-6 text-(--foreground)">
                            {[
                                "新增的所有会计科目、辅助核算等基础设置",
                                "所有已录入的凭证、发票、日记账、资产及初始化数据",
                                "已保存的凭证模板、数据透视表模板等个性化配置模板",
                                "如果您已结账，重新初始化后会退回到账套启用期间",
                            ].map((item, i) => (
                                <li key={item} className="flex gap-1.5">
                                    <span className="shrink-0 tabular-nums text-(--muted-foreground)">{i + 1}、</span>
                                    <span>{item}</span>
                                </li>
                            ))}
                        </ol>
                        <div className="flex justify-center pt-1">
                            <CheckBox
                                label="我已清楚重新初始化将会清空所有数据，并知晓操作风险"
                                checked={checked}
                                onChange={setChecked}
                            />
                        </div>
                        <div className="flex justify-center">
                            <Btn variant={checked && !busy ? "primary" : "disabled"} disabled={!checked || busy} onClick={() => void doReinit()}>
                                {busy ? "处理中…" : "重新初始化"}
                            </Btn>
                        </div>
                        {result && (
                            <div className="rounded-lg bg-(--success-soft) px-4 py-3 text-center text-[13px] leading-6 text-(--success)">
                                {result}
                            </div>
                        )}
                    </div>
                </div>
            </div>
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}
