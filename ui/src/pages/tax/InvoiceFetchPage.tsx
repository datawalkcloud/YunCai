import { trackBrowserTaxQuery } from "@/lib/browser-tax-task";
/**
 * 智能报税 · 发票获取。
 *
 * 销项 / 进项 / 进项统计表三个页签。发票种类按税局的标准清单铺满：
 * 销项按开票日期归属期间，统计正常与红冲份数；进项按认证时登记的税款所属期
 * （未登记则按认证日期，税局取票的发票按开票日期）归属期间，展示认证份数 / 金额 / 有效抵扣税额，
 * 有效抵扣税额取发票合计税额。进项统计表与进项页签同源，按附表二抵扣类型归集份数 / 金额 / 税额。
 * 通过当前浏览器登录的税局会话，从全量发票查询读取所选期间的销项和进项。
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { Alert, App, Button, Card, Modal, Table, Tooltip, Typography } from "antd";
import type { TableColumnsType } from "antd";
import { HelpCircleIcon, RefreshIcon } from "tdesign-icons-react";
import { useNavigate } from "react-router";

import type { InvoiceDto } from "@/apis-gen";
import { InvoicesApi, TaxPortalApi } from "@/apis-gen";
import { fetchMyPermissions } from "@/api/security";
import type { AccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { useAuth } from "@/auth/AuthContext";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { fetchInvoicesFromTaxPortal } from "@/lib/plugin-bridge";
import { AMOUNT_COL } from "@/components/page/styles";
import { cn } from "@/lib/utils";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPeriod } from "./tax-period";
import { setPath } from "@/accountSets/url-id";

type TabKey = "sales" | "purchase" | "purchase-stats";

/** 一键取票落库时写入的来源；本页只展示这个来源的发票，手工录入 / 导入的不混进来。 */
const TAX_SOURCE = "一键取票";

const TABS: Array<{ key: TabKey; label: string }> = [
    { key: "sales", label: "销项发票" },
    { key: "purchase", label: "进项发票" },
    { key: "purchase-stats", label: "进项统计表" },
];

interface KindDef {
    key: string;
    label: string;
}

/** 销项发票种类（顺序与税局取票清单一致）。 */
const SALES_KINDS: KindDef[] = [
    { key: "digital-special", label: "数电发票（增值税专用发票）" },
    { key: "special", label: "增值税专用发票" },
    { key: "digital-normal", label: "数电发票（普通发票）" },
    { key: "electronic", label: "增值税电子普通发票" },
    { key: "normal", label: "增值税普通发票" },
    { key: "digital-vehicle", label: "数电发票（机动车销售统一发票）" },
    { key: "vehicle", label: "机动车销售统一发票" },
    { key: "digital-used-car", label: "数电发票（二手车销售统一发票）" },
    { key: "used-car", label: "二手车销售统一发票" },
    { key: "vehicle-tax", label: "税控机动车专用发票" },
    { key: "toll", label: "道路通行费电子普通发票" },
    { key: "digital-toll", label: "数电发票（通行费发票）" },
    { key: "air", label: "数电发票（航空运输电子客票行程单）" },
    { key: "rail", label: "数电发票（铁路电子客票）" },
    { key: "sales-unbilled", label: "无票收入（未开具发票）" },
    { key: "sales-adjust", label: "纳税检查调整" },
    { key: "other", label: "其他发票" },
];

/** 进项发票种类：顺序与税局取票清单一致（机动车在前、普通发票在后），末端补进项专有凭证。 */
const PURCHASE_KINDS: KindDef[] = [
    { key: "digital-special", label: "数电发票（增值税专用发票）" },
    { key: "special", label: "增值税专用发票" },
    { key: "digital-vehicle", label: "数电发票（机动车销售统一发票）" },
    { key: "vehicle", label: "机动车销售统一发票" },
    { key: "vehicle-tax", label: "税控机动车专用发票" },
    { key: "toll", label: "道路通行费电子普通发票" },
    { key: "digital-toll", label: "数电发票（通行费发票）" },
    { key: "air", label: "数电发票（航空运输电子客票行程单）" },
    { key: "rail", label: "数电发票（铁路电子客票）" },
    { key: "digital-normal", label: "数电发票（普通发票）" },
    { key: "electronic", label: "增值税电子普通发票" },
    { key: "normal", label: "增值税普通发票" },
    { key: "digital-used-car", label: "数电发票（二手车销售统一发票）" },
    { key: "used-car", label: "二手车销售统一发票" },
    { key: "customs", label: "海关进口增值税专用缴款书" },
    { key: "wht", label: "代扣代缴税收缴款凭证" },
    { key: "agri", label: "农产品收购发票" },
    { key: "other", label: "其他发票" },
];

const DIGITAL_INVOICE = /数电|全电/;

/** 把本系统录入 / 导入的发票类型归到标准票种；认不出的落「其他发票」。 */
function classify(rawType: string | undefined, direction: "sales" | "purchase"): string {
    const type = (rawType ?? "").replace(/\s+/g, "");
    const digital = DIGITAL_INVOICE.test(type);

    if (direction === "purchase") {
        if (type.includes("海关") || type.includes("进口")) return "customs";
        if (type.includes("代扣代缴")) return "wht";
        if (type.includes("农产品") || type.includes("收购")) return "agri";
    } else {
        if (type.includes("无票") || type.includes("未开具")) return "sales-unbilled";
        if (type.includes("纳税检查")) return "sales-adjust";
    }

    if (type.includes("二手车")) return digital ? "digital-used-car" : "used-car";
    if (type.includes("机动车")) {
        if (digital) return "digital-vehicle";
        return type.includes("专用") ? "vehicle-tax" : "vehicle";
    }
    if (type.includes("通行费")) return digital ? "digital-toll" : "toll";
    if (type.includes("航空") || type.includes("行程单")) return "air";
    if (type.includes("铁路") || type.includes("火车")) return "rail";
    if (type.includes("专用")) return digital ? "digital-special" : "special";
    if (type.includes("电子普通") || type.includes("电子发票")) return "electronic";
    if (type.includes("普通")) return digital ? "digital-normal" : "normal";
    return "other";
}

interface KindRow {
    key: string;
    label: string;
    normal: number;
    red: number;
    amount: number;
    tax: number;
    total: number;
    invoices: InvoiceDto[];
}

interface DisplayKindRow extends KindRow {
    isTotal?: boolean;
}

function buildKindRows(kinds: KindDef[], invoices: InvoiceDto[], direction: "sales" | "purchase"): KindRow[] {
    const buckets = new Map<string, InvoiceDto[]>();
    for (const invoice of invoices) {
        const key = classify(invoice.invoiceType, direction);
        buckets.set(key, [...(buckets.get(key) ?? []), invoice]);
    }

    return kinds.map((kind) => {
        const list = buckets.get(kind.key) ?? [];
        let normal = 0;
        let red = 0;
        let amount = 0;
        let tax = 0;
        let total = 0;
        for (const invoice of list) {
            const withTax = invoice.totalWithTax ?? 0;
            if (withTax < 0) red += 1;
            else normal += 1;
            amount += invoice.totalAmount ?? 0;
            tax += invoice.totalTax ?? 0;
            total += withTax;
        }
        return { key: kind.key, label: kind.label, normal, red, amount, tax, total, invoices: list };
    });
}

/** 合计行：份数与金额逐列累加，操作列显示「--」。 */
function buildTotalRow(rows: KindRow[]): DisplayKindRow {
    return rows.reduce<DisplayKindRow>(
        (acc, row) => ({
            ...acc,
            normal: acc.normal + row.normal,
            red: acc.red + row.red,
            amount: acc.amount + row.amount,
            tax: acc.tax + row.tax,
            total: acc.total + row.total,
        }),
        { key: "total", label: "合计", normal: 0, red: 0, amount: 0, tax: 0, total: 0, invoices: [], isTotal: true },
    );
}

interface DeductionRow {
    key: string;
    label: string;
    hint?: string;
    count: number;
    amount: number;
    tax: number;
    /** 金额列不适用（海关缴款书按税局附表二口径只统计税额）。 */
    amountNotApplicable?: boolean;
}

/** 进项抵扣类型（对应增值税申报表附表二项目），顺序与税局统计表一致。 */
const DEDUCTION_KINDS: Array<{
    key: string;
    label: string;
    kinds: string[];
    hint?: string;
    amountNotApplicable?: boolean;
}> = [
    {
        key: "special",
        label: "认证相符的增值税专用发票",
        kinds: ["digital-special", "special", "digital-vehicle", "vehicle", "vehicle-tax"],
        hint: "本期已认证的增值税专用发票，含数电专票、机动车销售统一发票和税控机动车专用发票。",
    },
    { key: "customs", label: "海关进口增值税缴款书", kinds: ["customs"], amountNotApplicable: true },
    { key: "agri", label: "农产品收购发票或者销售发票", kinds: ["agri"] },
    { key: "wht", label: "代扣代缴税收缴款凭证", kinds: ["wht"] },
    { key: "agri-extra", label: "加计扣除农产品进项税额", kinds: [] },
    { key: "export", label: "外贸企业进项税额抵扣证明", kinds: [] },
    {
        key: "other",
        label: "其他",
        kinds: ["digital-normal", "electronic", "normal", "toll", "digital-toll", "air", "rail", "digital-used-car", "used-car", "other"],
        hint: "除专用发票、海关缴款书、农产品收购 / 销售发票、代扣代缴凭证以外的已认证发票，如通行费、旅客运输和普通发票。",
    },
];

/** 按附表二抵扣类型归集已认证进项发票；一份发票只会落在一个类型下。 */
function buildDeductionRows(invoices: InvoiceDto[]): DeductionRow[] {
    const byKind = new Map<string, InvoiceDto[]>();
    for (const invoice of invoices) {
        const kind = classify(invoice.invoiceType, "purchase");
        byKind.set(kind, [...(byKind.get(kind) ?? []), invoice]);
    }

    return DEDUCTION_KINDS.map((category) => {
        const list = category.kinds.flatMap((kind) => byKind.get(kind) ?? []);
        let amount = 0;
        let tax = 0;
        for (const invoice of list) {
            amount += invoice.totalAmount ?? 0;
            tax += invoice.totalTax ?? 0;
        }
        return {
            key: category.key,
            label: category.label,
            hint: category.hint,
            count: list.length,
            amount,
            tax,
            amountNotApplicable: category.amountNotApplicable,
        };
    });
}

const fmtMoney = (value: number) =>
    value.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** 后端日期字段运行时是 Date，统一按 yyyy-MM-dd 展示。 */
const dayOf = (value: Date | string | null | undefined) =>
    value ? new Date(value).toISOString().substring(0, 10) : "";

const fmtDate = (value: Date | string | null | undefined) => dayOf(value) || "—";

/** 日期是否落在所选区间内（yyyy-MM-dd 字符串可直接比较）。 */
const inDateRange = (value: Date | string | null | undefined, startDate: string, endDate: string) => {
    const day = dayOf(value);
    return day !== "" && startDate !== "" && endDate !== "" && day >= startDate && day <= endDate;
};

/** 已认证进项优先按税款所属期归属，未登记所属期时按认证日期归属。 */
const certifiedInPeriod = (invoice: InvoiceDto, period: AccountingPeriod) => {
    if (!invoice.authDate) return false;
    if (invoice.taxPeriod != null) return invoice.taxPeriod === period.period;
    return inDateRange(invoice.authDate, period.startDate, period.endDate);
};

export function InvoiceFetchPage() {
    const period = useTaxPeriod();
    const accountSetId = useCurrentAccountSetId() ?? "";
    return <InvoiceFetchContent key={`${accountSetId}:${period.startDate}:${period.endDate}`} accountSetId={accountSetId} period={period} />;
}

function InvoiceFetchContent({ accountSetId, period }: { accountSetId: string; period: AccountingPeriod }) {
    const accountSet = useCurrentAccountSet();
    const today = new Intl.DateTimeFormat("sv-SE", { timeZone: "Asia/Shanghai" }).format(new Date());
    const [invoiceStart, setInvoiceStart] = useState(period.startDate);
    const [invoiceEnd, setInvoiceEnd] = useState(period.endDate > today ? today : period.endDate);
    const summaryStart = invoiceStart;
    const summaryEnd = invoiceEnd;
    const [fetchProgress, setFetchProgress] = useState({ current: 0, total: 0 });
    const navigate = useNavigate();
    const { token } = useAuth();
    const { message } = App.useApp();
    /** 报税助手（浏览器插件）连接门禁：未连接时点「一键取票」改为弹安装引导，而非直接报错。 */
    const gate = useTaxAssistantGate({ requiredCapability: "invoicePageFetch" });

    const [tab, setTab] = useState<TabKey>("sales");
    const invoiceDirection = tab === "sales" ? 1 : 2;
    const invoiceDirectionLabel = invoiceDirection === 1 ? "销项" : "进项";
    const [sales, setSales] = useState<InvoiceDto[]>([]);
    const [purchase, setPurchase] = useState<InvoiceDto[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [detail, setDetail] = useState<KindRow | null>(null);
    const [syncing, setSyncing] = useState(false);
    /** 同步锁：React state 更新是异步的，连续点击时只允许第一下真正发起取票。 */
    const fetchLockRef = useRef(false);
    const invoiceRequest = useRef<AbortController | null>(null);
    const listRequest = useRef<AbortController | null>(null);

    useEffect(() => () => {
        invoiceRequest.current?.abort();
        listRequest.current?.abort();
    }, []);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            setLoading(false);
            return;
        }
        listRequest.current?.abort();
        const request = new AbortController();
        listRequest.current = request;
        setLoading(true);
        const api = new InvoicesApi(apiConfig(token));
        const validRange = summaryStart !== "" && summaryEnd !== "" && summaryStart <= summaryEnd;
        const options = { signal: request.signal };
        try {
            const [salesInvoices, purchaseInvoices] = await Promise.all([
                validRange
                    ? api.accountsetsAccountSetIdInvoicesGet({
                        accountSetId, direction: 1, startDate: new Date(summaryStart), endDate: new Date(summaryEnd),
                    }, options)
                    : Promise.resolve([]),
                // 抵扣统计需要纳入本期认证的往期开票记录。
                api.accountsetsAccountSetIdInvoicesGet({ accountSetId, direction: 2 }, options),
            ]);
            if (request.signal.aborted) return;
            setSales(salesInvoices.filter((invoice) => invoice.source === TAX_SOURCE));
            setPurchase(purchaseInvoices.filter((invoice) => invoice.source === TAX_SOURCE));
            setDetail(null);
            setError(null);
        } catch (err) {
            if (request.signal.aborted) return;
            const errorMessage = await apiErrorMessage(err, "加载发票失败。");
            if (!request.signal.aborted) setError(errorMessage);
        } finally {
            if (!request.signal.aborted) setLoading(false);
        }
    }, [accountSetId, token, summaryStart, summaryEnd]);

    useEffect(() => {
        void reload();
    }, [reload]);

    const salesRows = useMemo(() => buildKindRows(SALES_KINDS, sales, "sales"), [sales]);
    const purchaseRows = useMemo(
        () => buildKindRows(PURCHASE_KINDS, purchase.filter((invoice) =>
            inDateRange(invoice.issueDate, summaryStart, summaryEnd)), "purchase"),
        [purchase, summaryStart, summaryEnd],
    );
    const deductionRows = useMemo(
        () => buildDeductionRows(purchase.filter((invoice) => certifiedInPeriod(invoice, period))),
        [purchase, period],
    );

    const kindTableRows = useMemo(() => {
        const rows = tab === "sales" ? salesRows : purchaseRows;
        return [...rows, buildTotalRow(rows)];
    }, [tab, salesRows, purchaseRows]);

    /** 合计行只标出状态，底色与加粗由 index.css 的 .pk-row-total 统一给出。 */
    const stripe = (row: unknown) => ((row as { isTotal?: boolean }).isTotal ? { className: "pk-row-total" } : {});

    /** 票种名：本期没有发票的行压一档灰，有数据的行才加粗。 */
    const kindLabel = (value: string, count: number) => (
        <span className={count === 0 ? "text-(--pk-text-2)" : "font-medium text-(--pk-text)"}>{value}</span>
    );

    /** 金额单元格：0 表示该类本期没有票，不该和真实金额一样抢眼。 */
    const money = (value: number) => (
        <span className={value === 0 ? "tabular-nums text-(--pk-text-2) opacity-60" : "tabular-nums"}>
            {fmtMoney(value)}
        </span>
    );

    const opColumn: TableColumnsType<DisplayKindRow>[number] = {
        title: "功能",
        key: "op",
        width: "9%",
        onCell: stripe,
        render: (_, row) =>
            row.isTotal ? (
                <span className="text-(--pk-text-2) opacity-60">—</span>
            ) : (
                <Button type="link" onClick={() => setDetail(row)}>
                    操作
                </Button>
            ),
    };

    const salesKindColumns: TableColumnsType<DisplayKindRow> = [
        {
            title: "发票种类",
            dataIndex: "label",
            key: "label",
            width: "27%",
            onCell: stripe,
            render: (value: string, row) => kindLabel(value, row.normal + row.red),
        },
        {
            title: "发票份数",
            key: "count",
            width: "17%",
            onCell: stripe,
            render: (_, row) => {
                const empty = row.normal + row.red === 0;
                return (
                    <span className={cn("text-[12.5px] tabular-nums", empty && "text-(--pk-text-2) opacity-60")}>
                        正常{row.normal}份，红冲{row.red}份
                    </span>
                );
            },
        },
        { title: "金额", dataIndex: "amount", key: "amount", width: "15%", onCell: stripe, ...AMOUNT_COL, render: money },
        { title: "税额", dataIndex: "tax", key: "tax", width: "14%", onCell: stripe, ...AMOUNT_COL, render: money },
        { title: "价税合计", dataIndex: "total", key: "total", width: "15%", onCell: stripe, ...AMOUNT_COL, render: money },
        opColumn,
    ];

    const purchaseKindColumns: TableColumnsType<DisplayKindRow> = [
        {
            title: "发票种类",
            dataIndex: "label",
            key: "label",
            width: "32%",
            onCell: stripe,
            render: (value: string, row) => kindLabel(value, row.normal + row.red),
        },
        {
            title: "发票份数",
            key: "count",
            width: "14%",
            align: "center",
            onCell: stripe,
            render: (_, row) => {
                const count = row.normal + row.red;
                return (
                    <span className={cn("tabular-nums", count === 0 && "text-(--pk-text-2) opacity-60")}>{count}</span>
                );
            },
        },
        {
            title: "发票金额",
            dataIndex: "amount",
            key: "amount",
            width: "18%",
            onCell: stripe,
            ...AMOUNT_COL,
            render: money,
        },
        {
            title: "票面税额",
            dataIndex: "tax",
            key: "tax",
            width: "26%",
            onCell: stripe,
            ...AMOUNT_COL,
            render: money,
        },
        opColumn,
    ];

    const kindColumns = tab === "purchase" ? purchaseKindColumns : salesKindColumns;

    const deductionColumns: TableColumnsType<DeductionRow> = [
        {
            title: "进项抵扣类型",
            dataIndex: "label",
            key: "label",
            width: "36%",
            onCell: stripe,
            render: (value: string, row) => (
                <span
                    className={cn(
                        "flex items-center gap-1",
                        row.count === 0 ? "text-(--pk-text-2)" : "font-medium text-(--pk-text)",
                    )}
                >
                    {value}
                    {row.hint && (
                        <Tooltip title={row.hint}>
                            <HelpCircleIcon className="text-[12px] opacity-50" />
                        </Tooltip>
                    )}
                </span>
            ),
        },
        {
            title: "份数",
            dataIndex: "count",
            key: "count",
            width: "14%",
            onCell: stripe,
            render: (value: number) => (
                <span className={cn("tabular-nums", value === 0 && "text-(--pk-text-2) opacity-60")}>{value}</span>
            ),
        },
        {
            title: "金额",
            dataIndex: "amount",
            key: "amount",
            width: "22%",
            onCell: stripe,
            ...AMOUNT_COL,
            render: (value: number, row) =>
                row.amountNotApplicable && value === 0 ? (
                    <span className="text-(--pk-text-2) opacity-60">—</span>
                ) : (
                    money(value)
                ),
        },
        { title: "税额", dataIndex: "tax", key: "tax", width: "22%", onCell: stripe, ...AMOUNT_COL, render: money },
    ];

    const detailColumns = useMemo<TableColumnsType<InvoiceDto>>(() => {
        const columns: TableColumnsType<InvoiceDto> = [
            {
                title: "发票号码",
                dataIndex: "invoiceNo",
                key: "invoiceNo",
                width: 150,
                render: (value: string | null | undefined) => <span className="tabular-nums">{value ?? "—"}</span>,
            },
            {
                title: "开票日期",
                dataIndex: "issueDate",
                key: "issueDate",
                width: 100,
                render: (value) => <span className="tabular-nums">{fmtDate(value)}</span>,
            },
            {
                title: tab === "purchase" ? "供应商名称" : "客户名称",
                dataIndex: "partnerName",
                key: "partnerName",
                width: 180,
            },
            { title: "金额", dataIndex: "totalAmount", key: "totalAmount", width: 110, ...AMOUNT_COL, render: (value: number) => fmtMoney(value ?? 0) },
            { title: "税额", dataIndex: "totalTax", key: "totalTax", width: 100, ...AMOUNT_COL, render: (value: number) => fmtMoney(value ?? 0) },
            {
                title: "价税合计",
                dataIndex: "totalWithTax",
                key: "totalWithTax",
                width: 120,
                ...AMOUNT_COL,
                render: (value: number) => fmtMoney(value ?? 0),
            },
        ];
        if (tab === "purchase") {
            columns.push(
                {
                    title: "认证日期",
                    dataIndex: "authDate",
                    key: "authDate",
                    width: 100,
                    render: (value) => <span className="tabular-nums">{fmtDate(value)}</span>,
                },
                {
                    title: "税款所属期",
                    dataIndex: "taxPeriod",
                    key: "taxPeriod",
                    width: 100,
                    render: (value: number | null | undefined) =>
                        value ? <span className="tabular-nums">{`${Math.floor(value / 100)}-${String(value % 100).padStart(2, "0")}`}</span> : "—",
                },
            );
        }
        columns.push(
            { title: "入账状态", dataIndex: "statusText", key: "statusText", width: 90 },
            {
                title: "关联凭证",
                dataIndex: "voucherText",
                key: "voucherText",
                width: 120,
                render: (value: string | null | undefined) => value ?? "—",
            },
        );
        return columns;
    }, [tab]);

    /**
     * 一键取票：未登录先弹登录提示；已登录时提交后台取票任务，等税局查询与落库完成再刷新列表。
     */
    const handleFetchInvoices = async () => {
        if (fetchLockRef.current || syncing || !accountSetId) return;
        // 取票依赖浏览器插件：未连接时直接给安装引导，而不是把底层报错丢给用户。
        if (!await gate.ensureConnected()) return;
        fetchLockRef.current = true;
        try {
            await runFetchInvoices();
        } finally {
            fetchLockRef.current = false;
        }
    };

    const runFetchInvoices = async () => {
        if (!accountSet) {
            message.info("账套资料正在加载，请稍后重试。");
            return;
        }
        if (!token) {
            message.warning("请先登录云财。");
            return;
        }
        const taxpayerNumber = accountSet.taxpayerNumber?.trim().toUpperCase() ?? "";
        if (!/^[0-9A-Z]{18}$/.test(taxpayerNumber)) {
            message.warning("请先在当前账套维护 18 位纳税人识别号。");
            return;
        }
        if (!invoiceStart || !invoiceEnd || invoiceEnd < invoiceStart || invoiceEnd > today) {
            message.info("请选择有效且不晚于今天的开票起止日期。");
            return;
        }
        const request = new AbortController();
        invoiceRequest.current = request;
        setSyncing(true);
        try {
            const access = await fetchMyPermissions(accountSetId, token);
            request.signal.throwIfAborted();
            if (!access.isAdmin && !access.permissions.includes("tax.edit")) {
                message.error("当前用户没有此账套的一键取票权限。");
                return;
            }
            const start = invoiceStart;
            const end = invoiceEnd;
            const pulled = await trackBrowserTaxQuery(accountSetId, token, "invoices", async () => {
                const rows = await fetchInvoicesFromTaxPortal({ taxpayerNumber, start, end, direction: invoiceDirection }, request.signal,
                    (current, total) => setFetchProgress({ current, total }));
                request.signal.throwIfAborted();
                if (!rows.length) return null;
                const result = await new TaxPortalApi(apiConfig(token)).taxPortalAccountSetIdInvoicesImportFromExtensionPost(
                    { accountSetId, taxInvoiceExtensionImportRequest: { start, end, rows } },
                    { signal: request.signal },
                );
                return { result, rowCount: rows.length };
            });
            if (!request.signal.aborted) {
                if (!pulled) {
                    message.info(`税局确认所选期间没有${invoiceDirectionLabel}发票。`);
                    return;
                }
                const { result, rowCount } = pulled;
                message.success(`已取回 ${result.fetched ?? rowCount} 张发票，新增 ${result.imported ?? 0} 张，跳过 ${result.skipped ?? 0} 张。`);
                if (result.warnings?.length) message.warning(result.warnings.slice(0, 3).join("；"));
                await reload();
            }
        } catch (err) {
            if (!request.signal.aborted) message.error(await apiErrorMessage(err, "一键取票失败，请稍后重试。"));
        } finally {
            invoiceRequest.current = null;
            if (!request.signal.aborted) {
                setFetchProgress({ current: 0, total: 0 });
                setSyncing(false);
            }
        }
    };

    return (
        <>
            <Card>
                <div className="flex shrink-0 items-center gap-6 border-b border-(--pk-border)">
                    {TABS.map((item) => (
                        <button
                            key={item.key}
                            type="button"
                            onClick={() => {
                                setTab(item.key);
                                setDetail(null);
                            }}
                            className={cn(
                                "relative h-[42px] text-[13px] transition-colors",
                                tab === item.key
                                    ? "font-medium text-(--pk-text)"
                                    : "text-(--pk-text-2) hover:text-(--pk-text)",
                            )}
                        >
                            {item.label}
                            {tab === item.key && (
                                <span className="absolute inset-x-0 bottom-0 h-[2px] bg-(--pk-brand-text)" />
                            )}
                        </button>
                    ))}
                </div>

                <div className="flex shrink-0 flex-wrap items-center gap-2 py-3">
                    <span className="flex flex-wrap items-center gap-2 text-[13px] text-(--muted-foreground)">
                        <label className="flex items-center gap-1">
                            开票日期
                            <input aria-label="开票起始日期" type="date" className="rounded border px-1"
                                value={invoiceStart} max={invoiceEnd || today} disabled={syncing}
                                onChange={(event) => setInvoiceStart(event.target.value)} />
                        </label>
                        <span>至</span>
                        <input aria-label="开票截止日期" type="date" className="rounded border px-1"
                            value={invoiceEnd} min={invoiceStart} max={today} disabled={syncing}
                            onChange={(event) => setInvoiceEnd(event.target.value)} />
                        {syncing && (
                            <span role="status">{fetchProgress.total > 1
                                ? "正在查询第 " + fetchProgress.current + " / " + fetchProgress.total + " 段"
                                : "正在查询发票…"}</span>
                        )}
                        <Typography.Link onClick={() => navigate(setPath(accountSetId, "/tax/login"))}>
                            登录电子税务局
                        </Typography.Link>
                    </span>
                    <div className="ml-auto flex flex-wrap items-center gap-2">
                        <Button
                            onClick={() => navigate(setPath(accountSetId, `/invoices/${tab === "sales" ? "sales" : "purchase"}`))}
                        >
                            {tab === "sales" ? "记账销项" : "记账进项"}
                        </Button>
                        <Tooltip
                            title={`从当前浏览器的电子税务局获取所选期间的${invoiceDirectionLabel}发票`}
                        >
                            <Button type="primary" loading={syncing} onClick={() => void handleFetchInvoices()}>
                                一键取票
                            </Button>
                        </Tooltip>
                        <Tooltip title="刷新">
                            <Button type="text" icon={<RefreshIcon />} aria-label="刷新" onClick={() => void reload()} />
                        </Tooltip>
                    </div>
                </div>

                {error && <Alert type="error" showIcon title={error} className="mb-3" />}

                {tab === "purchase-stats" ? (
                    <>
                        <Table<DeductionRow>
                            columns={deductionColumns}
                            dataSource={deductionRows}
                            rowKey="key"
                            pagination={false}
                            tableLayout="fixed"
                            loading={loading}
                            sticky
                        />
                        <div className="mb-4 mt-4 rounded-md bg-(--pk-gray-bg) px-4 py-3 text-[12.5px] leading-6 text-(--pk-text-2)">
                            <div className="mb-1 font-medium text-(--pk-text)">说明：</div>
                            <div>本表按顶部税款所属期统计一键取票中已认证的进项发票。未登记所属期时按认证日期归属。</div>
                            <div>
                                农产品、海关缴款书、代扣代缴完税凭证等请手工核对。
                            </div>
                        </div>
                    </>
                ) : (
                    <Table<DisplayKindRow>
                        columns={kindColumns}
                        dataSource={kindTableRows}
                        rowKey="key"
                        pagination={false}
                        tableLayout="fixed"
                        loading={loading}
                        sticky
                    />
                )}

                <p className="pt-3 pb-4 text-[12.5px] leading-5 text-(--pk-text-2)">
                    {tab !== "purchase-stats" && (
                        <>
                            本表按开票日期汇总，进项包含未认证发票，税额按票面税额合计。
                            本页只展示「一键取票」从电子税务局取回并落库的发票，手工录入 / 导入的发票请到「记账销项 / 记账进项」查看。
                        </>
                    )}
                    快捷入口：
                    <Typography.Link onClick={() => navigate(setPath(accountSetId, "/tax/login"))}>
                        电子税务局
                    </Typography.Link>
                </p>
            </Card>

            <Modal
                open={detail !== null}
                title={detail ? `${detail.label}（${summaryStart} 至 ${summaryEnd}）` : ""}
                width={tab === "purchase" ? 1240 : 1000}
                onCancel={() => setDetail(null)}
                footer={<Button onClick={() => setDetail(null)}>关闭</Button>}
            >
                {detail && detail.invoices.length > 0 ? (
                    <Table<InvoiceDto>
                        columns={detailColumns}
                        dataSource={detail.invoices}
                        rowKey={(row) => row.id ?? row.invoiceNo ?? ""}
                        pagination={false}
                        scroll={{ x: "max-content" }}
                    />
                ) : (
                    <div className="py-8 text-center text-[13px] text-(--pk-text-2)">所选开票日期内没有该类发票</div>
                )}
            </Modal>

            {gate.installModal}
        </>
    );
}
