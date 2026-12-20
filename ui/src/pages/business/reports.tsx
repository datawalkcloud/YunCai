/**
 * 报表模块（已接真实后端 ReportsApi/CustomReportsApi）：
 * 利润表季报、现金流量表（月/季/标准）、部门/项目利润表、
 * 数据透视表（自定义报表）、费用明细表、所有者权益变动表、纳税统计表、财务概要信息。
 * 资产负债表与利润表（月报）与既有实页重叠，复刻版已下线（见 router）。
 *
 * 期间口径：各页期间初始跟随账套当前工作期间（useDefaultAccountingPeriod），
 * 步进器为真实控件——onPrev/onNext 切换期间并携带 year/month（季报为 year/quarter、
 * 权益变动表为 year）重新请求后端；表头显示的期间恒等于实际请求的期间。
 * 报表与账簿只统计已过账凭证。
 */
import { smallBusinessIncomeRows, smallBusinessIncomeTotal } from "@/lib/small-business-income";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Modal, QRCode, Table as AntTable } from "antd";
import { CheckCircleIcon, InfoCircleIcon } from "tdesign-icons-react";

import {
    Btn,
    ExportBtn,
    PrintBtn,
    CheckBox,
    Dialog,
    EmptyTip,
    FakeSelect,
    Page,
    Pager,
    PeriodStepper,
    RefreshIcon,
    Select,
    Table,
    TextInput,
    Toast,
    ToolRow,
    WipBtn,
} from "./components/ui";
import type { Col, PeriodStepperProps, Row } from "./components/ui";
import { usePeriodStepper } from "./components/usePeriodStepper";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { makePeriod, useCurrentAccountSet, useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import type { AccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { downloadReportExport } from "@/lib/report-download";
import { printPdf } from "@/lib/print-pdf";
import {
    AccountSetsApi,
    AssistItemsApi,
    CustomReportsApi,
    ReportsApi,
    type CashFlowDto,
    type CashFlowFormulaSettingsDto,
    type CashFlowOpeningDto,
    type CashFlowQuarterDto,
    type CashFlowSupplementDto,
    type CashFlowWorkpaperDto,
    type CustomReportDto,
    type CustomReportRenderDto,
    type EquityChangeRowDto,
    type FinancialSummaryRowDto,
} from "@/apis-gen";
import { FORM_CONTROL_W } from "@/components/page/styles";
import { invalidateAssistItems, useAssistItems } from "@/components/assist/assist-store";
import { ASSIST_CODE_MAX_LENGTH, assistExpectedCodeLength } from "@/components/assist/constants";

/* ---------- 共用 ---------- */

/** 月度展示文案，如「2026年10月」。 */
const monthText = (p: AccountingPeriod) => `${p.year}年${p.month}月`;

/** 期间所属季度（1-4）。 */
const quarterOf = (p: AccountingPeriod) => Math.ceil(p.month / 3);

/**
 * 报表页期间：初始跟随账套当前期间，挂载后向「Reports/period」解析最近有凭证的期间并自动切换，
 * 避免默认落在还没有凭证的期间；用户手动选过期间后不再覆盖，切换账套视为重新进入。
 */
function useReportPeriod(stepMonths = 1, textOf?: (p: AccountingPeriod) => string) {
    const state = usePeriodStepper(stepMonths, textOf);
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const userTouched = useRef(false);
    const periodRef = useRef(state.period);
    periodRef.current = state.period;
    const setPeriod = useCallback(
        (p: AccountingPeriod) => {
            userTouched.current = true;
            state.setPeriod(p);
        },
        [state.setPeriod],
    );

    useEffect(() => {
        userTouched.current = false;
    }, [accountSetId]);
    useEffect(() => {
        if (!accountSetId || !token) return;
        let alive = true;
        new ReportsApi(apiConfig(token))
            .accountsetsAccountSetIdReportsPeriodGet({ accountSetId })
            .then((d) => {
                if (!alive || !d.year || !d.month) return;
                if (userTouched.current) return;
                const target = makePeriod(d.year, d.month);
                if (target.period === periodRef.current.period) return;
                state.setPeriod(target);
            })
            .catch(() => {
                // 解析失败时保持账套当前期间，页面自带错误提示兜底。
            });
        return () => {
            alive = false;
        };
        // state.setPeriod 引用稳定；期间查询只在账套变化与首挂载时进行。
    }, [accountSetId, token]);

    return { ...state, setPeriod };
}

/** 报表取数：随期间 / 账套 / 手动刷新重新请求，暴露 data、loading、error、reload。 */
function useReportData<T>(
    period: AccountingPeriod,
    errorText: string,
    load: (api: ReportsApi, accountSetId: string) => Promise<T>,
    viewKey?: string,
) {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [data, setData] = useState<T | null>(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [tick, setTick] = useState(0);
    // 取数闭包每渲染都新建，用最新引用读取，避免把 load 放进依赖数组造成反复请求。
    const loadRef = useRef<{ run: typeof load; errorText: string }>({ run: load, errorText });
    useEffect(() => {
        loadRef.current = { run: load, errorText };
    });

    const reload = useCallback(() => setTick((t) => t + 1), []);
    useEffect(() => {
        if (!token || !accountSetId) {
            return;
        }
        let alive = true;
        setLoading(true);
        setError(null);
        loadRef.current.run(new ReportsApi(apiConfig(token)), accountSetId)
            .then((d) => {
                if (alive) {
                    setData(d);
                }
            })
            .catch(async (e) => {
                if (alive) {
                    setError(await apiErrorMessage(e, loadRef.current.errorText));
                }
            })
            .finally(() => {
                if (alive) {
                    setLoading(false);
                }
            });
        return () => {
            alive = false;
        };
    }, [token, accountSetId, period.period, tick, viewKey]);
    return { data, loading, error, reload };
}

/**
 * 弹窗场景的按需取数：show() 打开并请求一次（随当前期间刷新），hide() 关闭但保留上次结果。
 * 取数闭包每渲染都新建，用 ref 读取最新引用，避免放进依赖数组造成反复请求。
 */
function useLazyReport<T>(
    errorText: string,
    load: (api: ReportsApi, accountSetId: string) => Promise<T>,
) {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [open, setOpen] = useState(false);
    const [data, setData] = useState<T | null>(null);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const loadRef = useRef(load);
    useEffect(() => {
        loadRef.current = load;
    });

    const show = useCallback(async () => {
        setOpen(true);
        if (!token || !accountSetId) {
            return;
        }
        setLoading(true);
        setError(null);
        try {
            setData(await loadRef.current(new ReportsApi(apiConfig(token)), accountSetId));
        } catch (e) {
            setError(await apiErrorMessage(e, errorText));
        } finally {
            setLoading(false);
        }
    }, [token, accountSetId, errorText]);

    const hide = useCallback(() => setOpen(false), []);
    return { open, show, hide, data, loading, error };
}

/** 报表工具行：左期间步进器（可逐期快进，也可点文字弹面板跳期）、右按钮组。 */
function ReportTool({ right, ...stepper }: PeriodStepperProps & { right: ReactNode }) {
    return <ToolRow left={<PeriodStepper {...stepper} />} right={right} />;
}

/** 顶部加载中文案。 */
function LoadTip({ text = "加载中…" }: { text?: string }) {
    return <div className="px-4 pb-2 text-[13px] text-(--muted-foreground)">{text}</div>;
}

/** 错误提示行（加载中与失败均可见，不再吞错）。 */
function ErrorTip({ text }: { text: string }) {
    return <div className="px-4 pb-2 text-[13px] text-(--danger)">{text}</div>;
}

/** 金额格式化：千分位 + 两位小数；空值返回空串。 */
function nf(v: number | null | undefined): string {
    return v == null
        ? ""
        : v.toLocaleString("zh-CN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

/** 纳税统计表口径：0 显示空白（对标主流代账软件），非 0 正常千分位。 */
function nfz(v: number): string {
    return v === 0 ? "" : nf(v);
}

/** 百分比格式化：后端已是百分数值（如 8.36 表示 8.36%）。 */
function pct(v: number | null | undefined): string {
    return v == null ? "" : `${nf(v)}%`;
}

/** 两个数值相除的百分比文本（分母为 0 时为空）。 */
function ratioPct(a: number | null | undefined, b: number | null | undefined): string {
    if (!a || !b) {
        return "";
    }
    return `${((a / b) * 100).toFixed(2)}%`;
}

/** 行项目构造器：indent 缩进、check 成功绿勾（#10b981）、neg 负数红字由列渲染处理。 */
type StmtRow = {
    item: React.ReactNode;
    seq: string;
    ytd?: string;
    cur?: string;
    ly?: string;
    ytdYoy?: string;
    curYoy?: string;
    curMom?: string;
    /** 公式法下的行取数公式（仅现金流量表使用）。 */
    formula?: string;
};

function item(
    label: string,
    seq: string,
    ytd = "",
    cur = "",
    opts: { check?: boolean; indent?: boolean } = {},
    ly = "",
): StmtRow {
    return {
        item: (
            <span className={opts.indent ? "pl-6" : ""}>
                {opts.check && <CheckCircleIcon className="mr-1 text-[14px]" style={{ color: "var(--tone-green)" }} />}
                {label}
            </span>
        ),
        seq,
        ytd,
        cur,
        ly,
    };
}

/** 行次列：浅灰弱化数字，避免与金额抢视线。 */
const SEQ_COL: Col = {
    key: "seq",
    title: "行次",
    width: "70px",
    render: (row) => <span className="text-(--muted-foreground)">{String(row.seq ?? "")}</span>,
};

const INCOME_COLS = (curTitle: string, withMark = true, withLastYear = false): Col[] => [
    { key: "item", title: "项目" },
    SEQ_COL,
    ...(withMark ? [{ key: "mark", title: "≈", width: "65px" } as Col] : []),
    { key: "ytd", title: "本年累计金额", align: "right", width: "160px", neg: true },
    ...(withLastYear ? [{ key: "ly", title: "上年累计金额", align: "right", width: "160px", neg: true } as Col] : []),
    { key: "cur", title: curTitle, align: "right", width: "140px", neg: true },
];

/** 刷新按钮（可点击触发重载）。 */
function ReloadButton({ onClick }: { onClick: () => void }) {
    return (
        <span className="cursor-pointer" onClick={onClick} title="刷新">
            <RefreshIcon />
        </span>
    );
}

/** 报表口径说明：点开后逐条列出该表的取数口径，替代原先不可点的静态文字。 */
function HelpButton({ label = "帮助", title, items }: { label?: string; title: string; items: string[] }) {
    const [open, setOpen] = useState(false);
    return (
        <>
            <button
                type="button"
                className="flex cursor-pointer items-center gap-1 text-[13px] text-(--muted-foreground) hover:text-(--brand)"
                onClick={() => setOpen(true)}
            >
                <InfoCircleIcon className="text-[14px]" /> {label}
            </button>
            <Modal open={open} title={title} width={620} footer={null} onCancel={() => setOpen(false)}>
                <ul className="list-disc space-y-2 pl-5 text-[13px] leading-6 text-(--foreground)">
                    {items.map((t) => (
                        <li key={t}>{t}</li>
                    ))}
                </ul>
            </Modal>
        </>
    );
}

/** 报表分享：当前页链接生成二维码，并支持复制链接发给同事。 */
function ShareButton({ label = "微信分享" }: { label?: string }) {
    const [open, setOpen] = useState(false);
    const [copied, setCopied] = useState(false);
    const url = typeof window === "undefined" ? "" : window.location.href;
    const copy = async () => {
        if (!url) {
            return;
        }
        try {
            await navigator.clipboard?.writeText(url);
            setCopied(true);
        } catch {
            setCopied(false);
        }
    };
    return (
        <>
            <Btn onClick={() => { setCopied(false); setOpen(true); }}>{label}</Btn>
            <Modal open={open} title="扫码分享" width={420} footer={null} onCancel={() => setOpen(false)}>
                <div className="flex flex-col items-center gap-3 py-2">
                    <QRCode value={url || "about:blank"} size={200} />
                    <div className="break-all text-center text-[12px] text-(--muted-foreground)">{url}</div>
                    <Btn variant="primary" onClick={() => void copy()}>
                        {copied ? "已复制" : "复制链接"}
                    </Btn>
                </div>
            </Modal>
        </>
    );
}

/** 报表导出：调用后端 /reports/export 下载 .xlsx；kind 与页面一一对应。 */
function useReportExport() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [exporting, setExporting] = useState(false);
    const [toast, setToast] = useState<string | null>(null);

    const run = useCallback(
        async (kind: string, params: { year?: number; month?: number; quarter?: number; method?: string } = {}) => {
            if (!token || !accountSetId || exporting) {
                return;
            }
            setExporting(true);
            try {
                await downloadReportExport(token, accountSetId, kind, params);
            } catch (e) {
                setToast(e instanceof Error ? e.message : "导出失败");
            } finally {
                setExporting(false);
            }
        },
        [token, accountSetId, exporting],
    );
    return { run, exporting, toast, clearToast: () => setToast(null) };
}

/**
 * 报表打印：调用后端 /reports/pdf 生成 PDF 并在新窗口预览，kind 与页面一一对应。
 * 版式（A4、分组表头、页码、打印时间）全在后端，前端不再有打印设置面板。
 */
function useReportPrint() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [printing, setPrinting] = useState(false);
    const [toast, setToast] = useState<string | null>(null);

    const run = useCallback(
        async (kind: string, params: Record<string, string | number | boolean | undefined> = {}) => {
            if (!token || !accountSetId || printing) {
                return;
            }
            setPrinting(true);
            try {
                const query = new URLSearchParams({ kind });
                for (const [key, value] of Object.entries(params)) {
                    if (value != null && value !== "") {
                        query.set(key, String(value));
                    }
                }
                await printPdf(`/api/accountsets/${accountSetId}/reports/pdf?${query.toString()}`, token);
            } catch (e) {
                setToast(e instanceof Error ? e.message : "生成打印稿失败");
            } finally {
                setPrinting(false);
            }
        },
        [token, accountSetId, printing],
    );
    return { run, printing, toast, clearToast: () => setToast(null) };
}

/* ---------- 利润表季报 ---------- */

type IncomeLineValues = { current: number; yearToDate: number; lastYear: number };

/** 由后端明细行组装利润表展示行（含营业利润/利润总额/净利润计算行），行次沿用编号。 */
function buildIncomeRows(
    lines?: Array<{ line?: number; current?: number; yearToDate?: number; lastYear?: number }>,
): StmtRow[] {
    const byLine = new Map<number, IncomeLineValues>();
    for (const l of lines ?? []) {
        if (l?.line != null) {
            byLine.set(l.line, {
                current: l.current ?? 0,
                yearToDate: l.yearToDate ?? 0,
                lastYear: l.lastYear ?? 0,
            });
        }
    }
    const v = (line: number, key: keyof IncomeLineValues): number => byLine.get(line)?.[key] ?? 0;
    const s = (line: number, key: keyof IncomeLineValues): string => nf(byLine.get(line)?.[key]);
    const ly = (line: number): string => nf(byLine.get(line)?.lastYear);
    const sum = (keys: number[], key: keyof IncomeLineValues): number => keys.reduce((acc, n) => acc + v(n, key), 0);

    // 行次与「利润表」一致：企业会计准则（2007）1-32 行
    const revenueLines = [1, 8, 9];
    const expenseLines = [2, 3, 4, 5, 6, 7];
    const mk = (label: string, seq: string, line: number, style: { check?: boolean; indent?: boolean } = { indent: true }) =>
        item(label, seq, s(line, "yearToDate"), s(line, "current"), style, ly(line));
    const total = (label: string, seq: string, ytd: number, cur: number, lyv: number) =>
        item(label, seq, nf(ytd), nf(cur), {}, nf(lyv));

    const netOf = (key: keyof IncomeLineValues) => sum(revenueLines, key) - sum(expenseLines, key);
    const totalOf = (key: keyof IncomeLineValues) => netOf(key) + v(12, key) - v(14, key);
    const netProfitOf = (key: keyof IncomeLineValues) => totalOf(key) - v(17, key);

    const zero = (label: string, seq: string) => item(label, seq, "", "", { indent: seq !== "19" && seq !== "30" });

    return [
        item("一、营业收入", "1", s(1, "yearToDate"), s(1, "current"), {}, ly(1)),
        mk("减：营业成本", "2", 2),
        mk("税金及附加", "3", 3, { check: true, indent: true }),
        mk("销售费用", "4", 4, { check: true, indent: true }),
        mk("管理费用", "5", 5, { check: true, indent: true }),
        mk("财务费用", "6", 6, { check: true, indent: true }),
        mk("其中：利息费用（收入以“-”号填列）", "", 33, { indent: true }),
        mk("资产减值损失", "7", 7, { check: true, indent: true }),
        mk("加：公允价值变动收益（损失以“－”号填列）", "8", 8),
        mk("投资收益（损失以“－”号填列）", "9", 9),
        mk("其中：对联营企业和合营企业的投资收益", "10", 10, { indent: true }),
        total("二、营业利润（亏损以“－”号填列）", "11", netOf("yearToDate"), netOf("current"), netOf("lastYear")),
        mk("加：营业外收入", "12", 12, { check: true, indent: true }),
        mk("其中：政府补助", "", 34, { indent: true }),
        mk("其中：非流动资产处置利得", "13", 13, { indent: true }),
        mk("减：营业外支出", "14", 14, { check: true, indent: true }),
        mk("其中：非流动资产处置损失", "15", 15, { indent: true }),
        total("三、利润总额（亏损总额以“－”号填列）", "16", totalOf("yearToDate"), totalOf("current"), totalOf("lastYear")),
        mk("减：所得税费用", "17", 17),
        total("四、净利润（净亏损以“－”号填列）", "18", netProfitOf("yearToDate"), netProfitOf("current"), netProfitOf("lastYear")),
        zero("五、其他综合收益的税后净额", "19"),
        zero("(一)以后不能重分类进损益的其他综合收益", "20"),
        zero("1.重新计量设定受益计划净负债或净资产的变动", "21"),
        zero("2.权益法下在被投资单位不能重分类进损益的其他综合收益中享有的份额", "22"),
        zero("(二)以后将重分类进损益的其他综合收益", "23"),
        zero("1.权益法下在被投资单位以后将重分类进损益的其他综合收益中享有的份额", "24"),
        zero("2.可供出售金融资产公允价值变动损益", "25"),
        zero("3.持有至到期投资重分类可供出售金融资产损益", "26"),
        zero("4.现金流量套期损益的有效部分", "27"),
        zero("5.外币财务报表折算差额", "28"),
        total("六、综合收益总额", "29", netProfitOf("yearToDate"), netProfitOf("current"), netProfitOf("lastYear")),
        item("七、每股收益：", "30", "", "", {}, ""),
        zero("(一) 基本每股收益", "31"),
        zero("(二) 稀释每股收益", "32"),
    ];
}

/** 企业会计准则（现行，2019 版会企02表）季度/月利润表行：1-41 行，含合计行现算。 */
function buildCurrentIncomeRows(
    lines?: Array<{ line?: number; current?: number; yearToDate?: number; lastYear?: number }>,
): StmtRow[] {
    const byLine = new Map<number, IncomeLineValues>();
    for (const l of lines ?? []) {
        if (l?.line != null) {
            byLine.set(l.line, {
                current: l.current ?? 0,
                yearToDate: l.yearToDate ?? 0,
                lastYear: l.lastYear ?? 0,
            });
        }
    }
    const v = (line: number, key: keyof IncomeLineValues): number => byLine.get(line)?.[key] ?? 0;
    const s = (line: number, key: keyof IncomeLineValues): string => nf(byLine.get(line)?.[key]);
    const ly = (line: number): string => nf(byLine.get(line)?.lastYear);
    const sumBy = (entries: Array<[number, number]>, key: keyof IncomeLineValues): number =>
        entries.reduce((acc, [line, sign]) => acc + sign * v(line, key), 0);
    const operatingEntries: Array<[number, number]> = [
        [1, 1], [2, -1], [3, -1], [4, -1], [5, -1], [6, -1], [7, -1],
        [10, 1], [11, 1], [14, 1], [15, 1], [16, -1], [17, -1], [18, 1],
    ];
    const operatingOf = (key: keyof IncomeLineValues) => sumBy(operatingEntries, key);
    const totalOf = (key: keyof IncomeLineValues) => operatingOf(key) + v(20, key) - v(21, key);
    const netOf = (key: keyof IncomeLineValues) => totalOf(key) - v(23, key);
    const mk = (label: string, seq: string, line: number, style: { check?: boolean; indent?: boolean } = { indent: true }) =>
        item(label, seq, s(line, "yearToDate"), s(line, "current"), style, ly(line));
    const total = (label: string, seq: string, ytd: number, cur: number, lyv: number) =>
        item(label, seq, nf(ytd), nf(cur), {}, nf(lyv));
    const zero = (label: string, seq: string, indent: boolean) => item(label, seq, "", "", { indent });

    return [
        item("一、营业收入", "1", s(1, "yearToDate"), s(1, "current"), {}, ly(1)),
        mk("减：营业成本", "2", 2),
        mk("税金及附加", "3", 3, { check: true, indent: true }),
        mk("销售费用", "4", 4, { check: true, indent: true }),
        mk("管理费用", "5", 5, { check: true, indent: true }),
        mk("研发费用", "6", 6, { check: true, indent: true }),
        mk("财务费用", "7", 7, { check: true, indent: true }),
        mk("其中：利息费用", "", 8, { indent: true }),
        mk("利息收入", "", 9, { indent: true }),
        mk("加：其他收益", "10", 10),
        mk("投资收益（损失以“－”号填列）", "11", 11),
        mk("其中：对联营企业和合营企业的投资收益", "", 12, { indent: true }),
        mk("以摊余成本计量的金融资产终止确认收益", "", 13, { indent: true }),
        mk("净敞口套期收益（损失以“－”号填列）", "14", 14),
        mk("公允价值变动收益（损失以“－”号填列）", "15", 15),
        mk("信用减值损失（损失以“-”号填列）", "16", 16, { check: true, indent: true }),
        mk("资产减值损失（损失以“-”号填列）", "17", 17, { check: true, indent: true }),
        mk("资产处置收益（损失以“-”号填列）", "18", 18),
        total("二、营业利润（亏损以“－”号填列）", "19", operatingOf("yearToDate"), operatingOf("current"), operatingOf("lastYear")),
        mk("加：营业外收入", "20", 20, { check: true, indent: true }),
        mk("减：营业外支出", "21", 21, { check: true, indent: true }),
        total("三、利润总额（亏损总额以“－”号填列）", "22", totalOf("yearToDate"), totalOf("current"), totalOf("lastYear")),
        mk("减：所得税费用", "23", 23),
        total("四、净利润（净亏损以“－”号填列）", "24", netOf("yearToDate"), netOf("current"), netOf("lastYear")),
        zero("五、其他综合收益的税后净额", "25", false),
        zero("(一)不能重分类进损益的其他综合收益", "26", true),
        zero("1.重新计量设定受益计划变动额", "27", true),
        zero("2.权益法下不能转损益的其他综合收益", "28", true),
        zero("3.其他权益工具投资公允价值变动", "29", true),
        zero("4.企业自身信用风险公允价值变动", "30", true),
        zero("(二)将重分类进损益的其他综合收益", "31", true),
        zero("1.权益法下可转损益的其他综合收益", "32", true),
        zero("2.其他债权投资公允价值变动", "33", true),
        zero("3.金融资产重分类计入其他综合收益的金额", "34", true),
        zero("4.其他债权投资信用减值准备", "35", true),
        zero("5.现金流量套期储备", "36", true),
        zero("6.外币财务报表折算差额", "37", true),
        total("六、综合收益总额", "38", netOf("yearToDate"), netOf("current"), netOf("lastYear")),
        item("七、每股收益：", "39", "", "", {}, ""),
        zero("(一)基本每股收益", "40", true),
        zero("(二)稀释每股收益", "41", true),
    ];
}

function buildSmallBusinessIncomeRows(
    lines?: Array<{ line?: number; current?: number; yearToDate?: number; lastYear?: number }>,
): StmtRow[] {
    const byLine = new Map((lines ?? []).map((line) => [line.line, line]));
    return smallBusinessIncomeRows((line) => byLine.get(line)).map(({ line, label, indent, total, data }) => {
        const amount = (key: keyof IncomeLineValues) =>
            nfz(total ? smallBusinessIncomeTotal(total, (source) => byLine.get(source)?.[key] ?? 0) : data?.[key] ?? 0);

        return item(label, String(line), amount("yearToDate"), amount("current"), { indent: indent > 0 }, amount("lastYear"));
    });
}

export function IncomeQuarter() {
    const { period, stepper } = useReportPeriod(3);
    const currentSet = useCurrentAccountSet();
    const exp = useReportExport();
    const prn = useReportPrint();
    const [showLastYear, setShowLastYear] = useState(false);
    const { data, loading, error, reload } = useReportData(
        period,
        "利润表季报加载失败",
        (api, accountSetId) =>
            api.accountsetsAccountSetIdReportsIncomeQuarterGet({
                accountSetId,
                year: period.year,
                quarter: quarterOf(period),
            }),
    );

    return (
        <Page>
            <ReportTool
                {...stepper}
                right={
                    <>
                        <CheckBox
                            label="显示上年累计金额"
                            checked={showLastYear}
                            onChange={setShowLastYear}
                        />
                        <PrintBtn loading={prn.printing} onClick={() => void prn.run("income-quarter", { year: period.year, quarter: quarterOf(period), showLastYear })}>打印</PrintBtn>
                        <ExportBtn onClick={() => void exp.run("income-quarter", { year: period.year, quarter: quarterOf(period) })}>导出</ExportBtn>
                        <ShareButton />
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <Table
                    cols={INCOME_COLS("本季金额", false, showLastYear)}
                    // 账套会计标准异步加载：未就绪时不先铺会企02表 32 行版式，
                    // 避免首屏显示错误的会计准则版式。
                    rows={
                        currentSet?.standard == null
                            ? []
                            : currentSet.standard === 2
                              ? buildSmallBusinessIncomeRows(data?.lines)
                              : currentSet.standard === 5
                                ? buildCurrentIncomeRows(data?.lines)
                                : buildIncomeRows(data?.lines)
                    }
                    zebra={false}
                />
            </div>
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
        </Page>
    );
}

/* ---------- 现金流量表（月/季/标准） ---------- */

/**
 * 现金流量表行次：与企业会计准则主表（财政部 2007 版式）一一对应，序号即后端标准行次，
 * 与「现金流量表」完全一致（35 个行次 + 3 个活动小标题 = 38 行）。
 */
/** 展示行次 → 后端行次。覆盖企业 1-35 与会民非03表的不连续行次（最大 61）。 */
const CF_LINE_MAP: Record<string, number> = Object.fromEntries(
    Array.from({ length: 61 }, (_, i) => [String(i + 1), i + 1]),
);

function CashFlowPage({
    variant,
}: {
    variant: "month" | "quarter" | "standard";
}) {
    const { period, stepper } = useReportPeriod(variant === "quarter" ? 3 : 1);
    const exp = useReportExport();
    const prn = useReportPrint();
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const currentSet = useCurrentAccountSet();
    /** 小企业会计准则采用会小企03表 22 行版式；民非采用会民非03表 61 行版式。 */
    const smallBusiness = currentSet?.standard === 2;
    const nonProfit = currentSet?.standard === 3 || currentSet?.standard === 6;
    const [method, setMethod] = useState<"formula" | "assist">("formula");
    const [showLastYear, setShowLastYear] = useState(false);
    const hasMethod = variant === "month" || (variant === "standard" && (smallBusiness || nonProfit));
    const activeMethod = hasMethod ? method : variant;
    const usesFormula = activeMethod === "formula";
    const { data, loading, error, reload } = useReportData<CashFlowDto | CashFlowQuarterDto>(
        period,
        "现金流量表加载失败",
        variant === "quarter"
            ? (api, accountSetId) =>
                  api.accountsetsAccountSetIdReportsCashFlowQuarterGet({
                      accountSetId,
                      year: period.year,
                      quarter: quarterOf(period),
                  })
            : activeMethod === "assist"
              ? (api, accountSetId) =>
                    api.accountsetsAccountSetIdReportsCashFlowAssistGet({
                        accountSetId,
                        year: period.year,
                        month: period.month,
                    })
              : !usesFormula
                ? (api, accountSetId) =>
                      api.accountsetsAccountSetIdReportsCashFlowGet({
                          accountSetId,
                          year: period.year,
                          month: period.month,
                      })
                : (api, accountSetId) =>
                      api.accountsetsAccountSetIdReportsCashFlowFormulaGet({
                          accountSetId,
                          year: period.year,
                          month: period.month,
                      }),
        activeMethod,
    );

    // 补充资料只有标准表现才取数（它是间接法调节表，与公式法无关）。
    const {
        data: supplement,
        error: supplementError,
    } = useReportData<CashFlowSupplementDto | null>(
        period,
        "现金流量表补充资料加载失败",
        variant === "standard" && !smallBusiness
            ? (api, accountSetId) =>
                  api.accountsetsAccountSetIdReportsCashFlowSupplementGet({
                      accountSetId,
                      year: period.year,
                      month: period.month,
                  })
            : async () => null,
        smallBusiness ? "small-business" : "standard",
    );

    // 公式配置：打开「编辑公式」时才取数。
    const formulaSettings = useLazyReport<CashFlowFormulaSettingsDto>("取数公式加载失败", (api, accountSetId) =>
        api.accountsetsAccountSetIdReportsCashFlowFormulasGet({ accountSetId }),
    );
    const [draft, setDraft] = useState<Record<number, string>>({});
    const [resetLines, setResetLines] = useState<Set<number>>(() => new Set());
    const [saving, setSaving] = useState(false);
    const [formulaError, setFormulaError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    // 每次打开弹窗拿到最新公式后重置草稿；「恢复默认」的行在保存时提交空表达式删除覆盖。
    useEffect(() => {
        if (!formulaSettings.data) {
            return;
        }
        const next: Record<number, string> = {};
        for (const line of formulaSettings.data.lines ?? []) {
            if (line.line != null) {
                next[line.line] = line.expression ?? "";
            }
        }
        setDraft(next);
        setResetLines(new Set());
        setFormulaError(null);
    }, [formulaSettings.data]);

    const updateDraft = (line: number, text: string) => {
        setDraft((prev) => ({ ...prev, [line]: text }));
        setResetLines((prev) => {
            if (!prev.has(line)) {
                return prev;
            }
            const next = new Set(prev);
            next.delete(line);
            return next;
        });
    };

    const resetToDefault = (line: number, defaultExpression: string) => {
        setDraft((prev) => ({ ...prev, [line]: defaultExpression }));
        setResetLines((prev) => new Set(prev).add(line));
    };

    const resetAll = () => {
        const next: Record<number, string> = {};
        const lines = new Set<number>();
        for (const line of formulaSettings.data?.lines ?? []) {
            if (line.line != null) {
                next[line.line] = line.defaultExpression ?? "";
                lines.add(line.line);
            }
        }
        setDraft(next);
        setResetLines(lines);
    };

    const saveFormulas = async () => {
        if (!token || !accountSetId || saving || !formulaSettings.data) {
            return;
        }
        const items = (formulaSettings.data.lines ?? []).flatMap((line) => {
            const no = line.line;
            if (no == null) {
                return [];
            }
            const original = (line.expression ?? "").trim();
            const value = resetLines.has(no) ? "" : (draft[no] ?? "").trim();
            // 未发生变化的行不提交，避免把 35 行默认公式都写成自定义覆盖。
            if (!resetLines.has(no) && value === original) {
                return [];
            }
            if (value.length === 0 && !line.isCustomized) {
                return [];
            }
            return [{ line: no, expression: value === (line.defaultExpression ?? "").trim() ? "" : value }];
        });

        setSaving(true);
        setFormulaError(null);
        try {
            await new ReportsApi(apiConfig(token)).accountsetsAccountSetIdReportsCashFlowFormulasPut({
                accountSetId,
                saveCashFlowFormulasRequest: { formulas: items },
            });
            formulaSettings.hide();
            setToast("取数公式已保存");
            reload();
        } catch (e) {
            setFormulaError(await apiErrorMessage(e, "取数公式保存失败"));
        } finally {
            setSaving(false);
        }
    };

    // 报表底稿 / 期初余额为弹窗场景：打开时才取数，避免每次翻期间都多打请求。
    const workpaper = useLazyReport<CashFlowWorkpaperDto>("现金流量表底稿加载失败", (api, accountSetId) =>
        api.accountsetsAccountSetIdReportsCashFlowWorkpaperGet({
            accountSetId,
            year: period.year,
            month: period.month,
        }),
    );
    const opening = useLazyReport<CashFlowOpeningDto>("期初现金余额加载失败", (api, accountSetId) =>
        api.accountsetsAccountSetIdReportsCashFlowOpeningGet({
            accountSetId,
            year: period.year,
            month: period.month,
        }),
    );
    const wp = workpaper.data;

    const lines = data?.lines ?? [];
    const byLine = new Map<number, { current: number; yearToDate: number; lastYear: number }>();
    for (const l of lines) {
        if (l?.line != null) {
            byLine.set(l.line, {
                current: l.current ?? 0,
                yearToDate: l.yearToDate ?? 0,
                lastYear: l.lastYear ?? 0,
            });
        }
    }
    const cell = (seq: string, key: "current" | "yearToDate" | "lastYear"): string => {
        const std = CF_LINE_MAP[seq];
        return std == null ? "" : nf(byLine.get(std)?.[key]);
    };
    const formulaByLine = new Map<number, string>();
    for (const line of lines) {
        const formula = "formula" in line ? line.formula : undefined;
        if (line?.line != null && formula) {
            formulaByLine.set(line.line, formula);
        }
    }

    const mk = (label: string, seq: string): StmtRow => {
        const std = CF_LINE_MAP[seq];
        return {
            ...item(label, seq, cell(seq, "yearToDate"), cell(seq, "current"), { indent: true }, cell(seq, "lastYear")),
            formula:
                usesFormula && std != null
                    ? formulaByLine.get(std) ?? ""
                    : undefined,
        };
    };
    // 小企业会计准则（会小企03表）：22 行、无流入/流出小计，筹资流出拆为本金/利息/分配利润。
    const smallBusinessRows: StmtRow[] = [
        item("一、经营活动产生的现金流量：", ""),
        mk("销售产成品、商品、提供劳务收到的现金", "1"),
        mk("收到其他与经营活动有关的现金", "2"),
        mk("购买原材料、商品、接受劳务支付的现金", "3"),
        mk("支付的职工薪酬", "4"),
        mk("支付的税费", "5"),
        mk("支付其他与经营活动有关的现金", "6"),
        mk("经营活动产生的现金流量净额", "7"),
        item("二、投资活动产生的现金流量：", ""),
        mk("收回短期投资、长期债券投资和长期股权投资收到的现金", "8"),
        mk("取得投资收益收到的现金", "9"),
        mk("处置固定资产、无形资产和其他非流动资产收回的现金净额", "10"),
        mk("短期投资、长期债券投资和长期股权投资支付的现金", "11"),
        mk("购建固定资产、无形资产和其他非流动资产支付的现金", "12"),
        mk("投资活动产生的现金流量净额", "13"),
        item("三、筹资活动产生的现金流量：", ""),
        mk("取得借款收到的现金", "14"),
        mk("吸收投资者投资收到的现金", "15"),
        mk("偿还借款本金支付的现金", "16"),
        mk("偿还借款利息支付的现金", "17"),
        mk("分配利润支付的现金", "18"),
        mk("筹资活动产生的现金流量净额", "19"),
        mk("四、现金净增加额", "20"),
        mk("加：期初现金余额", "21"),
        mk("五、期末现金余额", "22"),
    ];
    // 行次与文案严格「现金流量表」（企业会计准则 2007 版式，38 行）
    const enterpriseRows: StmtRow[] = [
        item("一、经营活动产生的现金流量：", ""),
        mk("销售商品、提供劳务收到的现金", "1"),
        mk("收到的税费返还", "2"),
        mk("收到其他与经营活动有关的现金", "3"),
        mk("经营活动现金流入小计", "4"),
        mk("购买商品、接受劳务支付的现金", "5"),
        mk("支付给职工以及为职工支付的现金", "6"),
        mk("支付的各项税费", "7"),
        mk("支付其他与经营活动有关的现金", "8"),
        mk("经营活动现金流出小计", "9"),
        mk("经营活动产生的现金流量净额", "10"),
        item("二、投资活动产生的现金流量：", ""),
        mk("收回投资收到的现金", "11"),
        mk("取得投资收益收到的现金", "12"),
        mk("处置固定资产、无形资产和其他长期资产收回的现金净额", "13"),
        mk("处置子公司及其他营业单位收到的现金净额", "14"),
        mk("收到其他与投资活动有关的现金", "15"),
        mk("投资活动现金流入小计", "16"),
        mk("购建固定资产、无形资产和其他长期资产支付的现金", "17"),
        mk("投资支付的现金", "18"),
        mk("取得子公司及其他营业单位支付的现金净额", "19"),
        mk("支付其他与投资活动有关的现金", "20"),
        mk("投资活动现金流出小计", "21"),
        mk("投资活动产生的现金流量净额", "22"),
        item("三、筹资活动产生的现金流量：", ""),
        mk("吸收投资收到的现金", "23"),
        mk("取得借款收到的现金", "24"),
        mk("收到其他与筹资活动有关的现金", "25"),
        mk("筹资活动现金流入小计", "26"),
        mk("偿还债务支付的现金", "27"),
        mk("分配股利、利润或偿付利息支付的现金", "28"),
        mk("支付其他与筹资活动有关的现金", "29"),
        mk("筹资活动现金流出小计", "30"),
        mk("筹资活动产生的现金流量净额", "31"),
        mk("四、汇率变动对现金及现金等价物的影响", "32"),
        mk("五、现金及现金等价物净增加额", "33"),
        mk("加：期初现金及现金等价物的余额", "34"),
        mk("六、期末现金及现金等价物余额", "35"),
    ];
    // 民间非营利组织（会民非03表）：三段各设流入/流出小计与净额，无期初/期末余额行。
    const nonProfitRows: StmtRow[] = [
        item("一、业务活动产生的现金流量：", ""),
        mk("接受捐赠收到的现金", "1"),
        mk("收取会费收到的现金", "2"),
        mk("提供服务收到的现金", "3"),
        mk("销售商品收到的现金", "4"),
        mk("政府补助收到的现金", "5"),
        mk("收到的其他与业务活动有关的现金", "8"),
        mk("现金流入小计", "13"),
        mk("提供捐赠或者资助支付的现金", "14"),
        mk("支付给员工以及为员工支付的现金", "15"),
        mk("购买商品、接受服务支付的现金", "16"),
        mk("支付的其他与业务活动有关的现金", "19"),
        mk("现金流出小计", "23"),
        mk("业务活动产生的现金流量净额", "24"),
        item("二、投资活动产生的现金流量：", ""),
        mk("收回投资所收到的现金", "25"),
        mk("取得投资收益所收到的现金", "26"),
        mk("处置固定资产和无形资产所收回的现金", "27"),
        mk("收到的其他与投资活动有关的现金", "30"),
        mk("现金流入小计", "34"),
        mk("购建固定资产和无形资产所支付的现金", "35"),
        mk("对外投资所支付的现金", "36"),
        mk("支付的其他与投资活动有关的现金", "39"),
        mk("现金流出小计", "43"),
        mk("投资活动产生的现金流量净额", "44"),
        item("三、筹资活动产生的现金流量：", ""),
        mk("借款所收到的现金", "45"),
        mk("收到的其他与筹资活动有关的现金", "48"),
        mk("现金流入小计", "50"),
        mk("偿还借款所支付的现金", "51"),
        mk("偿付利息所支付的现金", "52"),
        mk("支付的其他与筹资活动有关的现金", "55"),
        mk("现金流出小计", "58"),
        mk("筹资活动产生的现金流量净额", "59"),
        mk("四、汇率变动对现金的影响额", "60"),
        mk("五、现金及现金等价物净增加额", "61"),
    ];
    // 准则未就绪时不先渲染会企03表 38 行版式，避免小准则账套首屏闪现复杂表格。
    const rows = currentSet?.standard == null
        ? []
        : nonProfit
          ? nonProfitRows
          : smallBusiness
            ? smallBusinessRows
            : enterpriseRows;

    const cols: Col[] = [
        { key: "item", title: "项目" },
        SEQ_COL,
        { key: "ytd", title: "本年累计金额", align: "right", width: "160px", neg: true },
        ...(showLastYear
            ? [{ key: "ly", title: "上年累计金额", align: "right", width: "160px", neg: true } as Col]
            : []),
        { key: "cur", title: variant === "quarter" ? "本季金额" : "本期金额", align: "right", width: "140px", neg: true },
        ...(usesFormula
            ? [
                  {
                      key: "formula",
                      title: "取数公式",
                      width: "280px",
                      render: (row: Record<string, unknown>) => (
                          <span className="font-mono text-[12px] text-(--muted-foreground)">{String(row.formula ?? "")}</span>
                      ),
                  } as Col,
              ]
            : []),
    ];

    /* 补充资料（间接法，仅标准现金流量表展示）：按段落插入小标题行，合计行加底色。 */
    const SUPPLEMENT_GROUPS: Record<number, string> = {
        1: "1.将净利润调节为经营活动现金流量：",
        2: "2.不涉及现金收支的重大投资和筹资活动",
        3: "3.现金及现金等价物净变动情况",
    };
    const supplementRows: Row[] = [];
    let lastGroup = 0;
    if (variant === "standard" && !smallBusiness && !nonProfit && (supplement?.lines ?? []).length > 0) {
        supplementRows.push({ item: <span className="font-medium">补充资料</span>, seq: "" });
    }
    for (const l of variant === "standard" && !smallBusiness && !nonProfit ? supplement?.lines ?? [] : []) {
        const group = l.group ?? 1;
        if (group !== lastGroup) {
            supplementRows.push({
                item: <span className="font-medium text-(--foreground)">{SUPPLEMENT_GROUPS[group] ?? ""}</span>,
                seq: "",
            });
            lastGroup = group;
        }
        supplementRows.push({
            item: <span className={l.isTotal ? "font-medium" : "pl-6"}>{l.name ?? ""}</span>,
            seq: String(l.line ?? ""),
            ytd: nf(l.yearToDate),
            cur: nf(l.current),
            __style: l.isTotal ? { background: "var(--muted)", fontWeight: 600 } : undefined,
        });
    }
    const supplementCols: Col[] = [
        { key: "item", title: "项目" },
        SEQ_COL,
        { key: "ytd", title: "本年累计金额", align: "right", width: "160px", neg: true },
        { key: "cur", title: "本期金额", align: "right", width: "140px", neg: true },
    ];
    const supplementNet = supplement?.lines?.find((l) => l.line === 15)?.current ?? 0;
    const reconciled = (supplement?.difference ?? 0) === 0;

    /* 报表底稿：逐凭证分摊结果，用于解释主表行次金额的来源。 */
    const wpRows: Row[] = (wp?.rows ?? []).map((r, i) => ({
        idx: String(i + 1),
        date: r.date ? new Date(r.date).toISOString().substring(0, 10) : "",
        voucher: r.voucherText ?? "",
        summary: r.summary ?? "",
        account: `${r.accountCode ?? ""} ${r.accountName ?? ""}`.trim(),
        line: r.line == null ? "" : `${r.line} ${r.lineName ?? ""}`,
        dir: r.inflow ? "流入" : "流出",
        amount: nf(r.amount),
    }));
    const wpCols: Col[] = [
        { key: "idx", title: "序号", width: "64px" },
        { key: "date", title: "日期", width: "100px" },
        { key: "voucher", title: "凭证字号", width: "100px" },
        { key: "summary", title: "摘要", width: "180px" },
        { key: "account", title: "对手方科目" },
        { key: "line", title: "归入行次", width: "200px" },
        { key: "dir", title: "方向", width: "64px" },
        { key: "amount", title: "金额", align: "right", width: "120px" },
    ];
    const wpNet = (wp?.inflowTotal ?? 0) - (wp?.outflowTotal ?? 0);

    /* 期初余额：按现金科目列示期初/期末，合计与主表期初、期末两行一致。 */
    const openingRows: Row[] = (opening.data?.rows ?? []).map((r) => ({
        item: `${r.accountCode ?? ""} ${r.accountName ?? ""}`.trim(),
        open: nf(r.opening),
        close: nf(r.closing),
    }));
    if (opening.data) {
        openingRows.push({
            item: <span className="font-medium">合计</span>,
            open: nf(opening.data.openingTotal),
            close: nf(opening.data.closingTotal),
            __style: { background: "var(--muted)", fontWeight: 600 },
        });
    }
    const openingCols: Col[] = [
        { key: "item", title: "现金科目" },
        { key: "open", title: "期初余额", align: "right", width: "160px", neg: true },
        { key: "close", title: "期末余额", align: "right", width: "160px", neg: true },
    ];

    /* 取数公式编辑：每行一个可编辑表达式，「默认」标记在保存时提交空表达式删除自定义覆盖。 */
    const formulaRows: Row[] = (formulaSettings.data?.lines ?? []).map((line) => ({
        line: line.line ?? "",
        name: line.name ?? "",
        defaultExpression: line.defaultExpression ?? "",
        isCustomized: line.isCustomized ?? false,
    }));
    const formulaCols: Col[] = [
        {
            key: "line",
            title: "行次",
            width: "60px",
            render: (row) => <span className="text-(--muted-foreground)">{String(row.line ?? "")}</span>,
        },
        { key: "name", title: "项目", width: "240px" },
        {
            key: "expression",
            title: "取数公式",
            render: (row) => {
                const no = Number(row.line);
                return (
                    <div>
                        <TextInput
                            value={draft[no] ?? ""}
                            onChange={(value) => updateDraft(no, value)}
                            placeholder="例如 AUTO()"
                        />
                        <div className="mt-1 text-[11.5px] text-(--muted-foreground)">
                            默认：<span className="font-mono">{String(row.defaultExpression ?? "")}</span>
                        </div>
                    </div>
                );
            },
        },
        {
            key: "status",
            title: "状态",
            width: "150px",
            render: (row) => {
                const no = Number(row.line);
                const label = resetLines.has(no) ? "将恢复默认" : row.isCustomized ? "自定义" : "默认";
                return (
                    <div className="flex items-center gap-2 text-[12.5px] text-(--muted-foreground)">
                        <span>{label}</span>
                        <Btn variant="link" onClick={() => resetToDefault(no, String(row.defaultExpression ?? ""))}>
                            默认
                        </Btn>
                    </div>
                );
            },
        },
    ];
    const methodParam = hasMethod ? { method } : {};
    const cashDifferences = smallBusiness && usesFormula && !loading && !error
        ? (["current", "yearToDate", ...(showLastYear ? ["lastYear"] as const : [])] as const)
              .map((key) => {
                  const difference = (byLine.get(22)?.[key] ?? 0) - (byLine.get(21)?.[key] ?? 0) - (byLine.get(20)?.[key] ?? 0);
                  const label = { current: "本期", yearToDate: "本年累计", lastYear: "上年累计" }[key];
                  return { difference: Math.round(difference * 100) / 100, label };
              })
              .filter(({ difference }) => Math.abs(difference) > 0.01)
        : [];
    const printCashFlow = () => {
        if (variant === "quarter") {
            void prn.run("cash-flow-quarter", { year: period.year, quarter: quarterOf(period), showLastYear });
            return;
        }
        void prn.run("cash-flow", {
            year: period.year,
            month: period.month,
            ...methodParam,
            showLastYear,
        });
    };

    return (
        <Page>
            <ToolRow
                left={
                    <>
                        {/* antd 输入框自带 width:100%，Tailwind 的 w-[90px] 压不过，宽度只能走内联样式 */}
                        {variant === "standard" && <FakeSelect text="月报" style={{ width: 90 }} />}
                        <PeriodStepper {...stepper} />
                        {hasMethod && (
                            <Select
                                value={method}
                                onChange={(v) => setMethod(v === "assist" ? "assist" : "formula")}
                                options={[
                                    { value: "formula", label: "公式法" },
                                    { value: "assist", label: "辅助核算法" },
                                ]}
                            />
                        )}
                        {hasMethod && (
                            <HelpButton
                                title="现金流量表口径说明"
                                items={[
                                    nonProfit
                                        ? "现金科目：一级编码 1001 现金、1002 银行存款、1009 其他货币资金；只统计已过账凭证。"
                                        : "现金科目：一级编码 1001 库存现金、1002 银行存款、1012 其他货币资金；只统计已过账凭证。",
                                    "公式法逐行计算。默认明细按凭证对手方科目取数，可在「编辑公式」中调整。",
                                    "辅助核算法按现金流辅助核算项目取数。",
                                    "增值税进项 / 销项随货款归入购买商品、销售商品行；「支付的各项税费」只反映实际缴纳税款。",
                                    nonProfit
                                        ? "会民非03表按业务活动、投资活动、筹资活动列示流入、流出与净额，无期初/期末余额行。"
                                        : smallBusiness
                                            ? "会小企03表默认从现金科目取期初和期末余额，现金净增加额由经营、投资和筹资活动净额汇总。"
                                            : "会企03表按经营、投资和筹资活动列示现金流量。",
                                ]}
                            />
                        )}
                        {variant === "standard" && !smallBusiness && !nonProfit && (
                            <HelpButton
                                label="报表说明"
                                title="标准现金流量表（会企03表）说明"
                                items={[
                                    "标准表为会企03表完整版式：主表 35 行直接法，另附补充资料（间接法）。",
                                    "主表按经营活动、投资活动、筹资活动三段列示流入、流出与净额，并计算现金净增加额与期末余额。",
                                    "补充资料以净利润为起点，调整非付现项目与经营性应收应付变动，经营活动净额应与主表一致。",
                                    "现金口径为主表同一套现金科目（1001/1002/1012），仅统计已过账凭证。",
                                ]}
                            />
                        )}
                    </>
                }
                right={
                    <>
                        <CheckBox
                            label="显示上年累计金额"
                            checked={showLastYear}
                            onChange={setShowLastYear}
                        />
                        {variant !== "quarter" && <Btn onClick={() => void opening.show()}>期初</Btn>}
                        {hasMethod && usesFormula && (
                            <Btn onClick={() => void workpaper.show()}>报表底稿</Btn>
                        )}
                        {usesFormula && (
                            <Btn onClick={() => void formulaSettings.show()}>编辑公式</Btn>
                        )}
                        {variant === "standard" && <WipBtn>现金流量调整</WipBtn>}
                        {variant === "standard" ? (
                            <>
                                <ExportBtn onClick={() => void exp.run("cash-flow", { year: period.year, month: period.month, ...methodParam })}>导出</ExportBtn>
                                <PrintBtn loading={prn.printing} onClick={printCashFlow}>打印</PrintBtn>
                                <ShareButton label="分享" />
                            </>
                        ) : (
                            <>
                                <PrintBtn loading={prn.printing} onClick={printCashFlow}>打印</PrintBtn>
                                <ExportBtn
                                    onClick={() =>
                                        void exp.run(
                                            variant === "quarter" ? "cash-flow-quarter" : "cash-flow",
                                            variant === "quarter"
                                                ? { year: period.year, quarter: quarterOf(period) }
                                                : { year: period.year, month: period.month, ...methodParam },
                                        )
                                    }
                                >
                                    导出
                                </ExportBtn>
                                <ShareButton />
                            </>
                        )}
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {cashDifferences.map(({ label, difference }) => (
                <ErrorTip key={label} text={`${label}现金余额变动与现金净增加额相差 ${nf(difference)} 元，请核对取数公式和报表底稿。`} />
            ))}
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            {variant === "standard" && !smallBusiness && supplementError && <ErrorTip text={supplementError} />}
            <div className="flex-1 px-4 pb-4">
                <Table cols={cols} rows={rows} zebra={false} />
                {variant === "standard" && !smallBusiness && (
                    <div className="mt-6">
                        <div className="mb-2 flex items-center gap-2 text-[13px] font-medium text-(--foreground)">
                            补充资料
                            <span className="text-[12.5px] font-normal text-(--muted-foreground)">
                                （将净利润调节为经营活动现金流量）
                            </span>
                        </div>
                        <Table cols={supplementCols} rows={supplementRows} zebra={false} />
                        <div className={`py-2 text-[12.5px] ${reconciled ? "text-(--muted-foreground)" : "text-(--warn-text)"}`}>
                            勾稽：补充资料调节净额 {nf(supplementNet)} 元，主表「经营活动产生的现金流量净额」{" "}
                            {nf(supplement?.mainTableOperatingNet ?? 0)} 元，差异 {nf(supplement?.difference ?? 0)} 元
                            {reconciled ? "（完全勾稽）。" : "（口径差异，多因收支归类不同，可结合明细核对）。"}
                        </div>
                    </div>
                )}
            </div>
            {workpaper.open && (
                <Dialog
                    title={`现金流量表底稿（${wp?.periodText ?? monthText(period)}）`}
                    width={1000}
                    onClose={workpaper.hide}
                    footer={
                        <Btn variant="primary" onClick={workpaper.hide}>
                            关闭
                        </Btn>
                    }
                >
                    <div className="mb-2 flex flex-wrap gap-x-6 gap-y-1 text-[12.5px] text-(--muted-foreground)">
                        <span>分摊行数 {wp?.rows?.length ?? 0}</span>
                        <span>流入合计 {nf(wp?.inflowTotal ?? 0)} 元</span>
                        <span>流出合计 {nf(wp?.outflowTotal ?? 0)} 元</span>
                        <span>净额 {nf(wpNet)} 元</span>
                    </div>
                    {workpaper.loading && <LoadTip />}
                    {workpaper.error && <ErrorTip text={workpaper.error} />}
                    <Table
                        cols={wpCols}
                        rows={wpRows}
                        zebra={false}
                        scrollY={380}
                        empty={<EmptyTip text={workpaper.loading ? "加载中…" : "本期没有现金收付凭证"} />}
                    />
                    <div className="mt-3 text-[12.5px] leading-5 text-(--muted-foreground)">
                        口径：现金科目取 1001 库存现金 / 1002 银行存款 / 1012 其他货币资金；每张凭证的现金净收付按非现金分录金额比例分摊到对手方科目，
                        再按对手方科目归类到主表行次（仅统计已过账凭证），供核对公式中的 AUTO() 取数。
                    </div>
                </Dialog>
            )}
            {opening.open && (
                <Dialog
                    title={`期初现金余额（${opening.data?.periodText ?? monthText(period)}）`}
                    width={620}
                    onClose={opening.hide}
                    footer={
                        <Btn variant="primary" onClick={opening.hide}>
                            关闭
                        </Btn>
                    }
                >
                    {opening.loading && <LoadTip />}
                    {opening.error && <ErrorTip text={opening.error} />}
                    <Table
                        cols={openingCols}
                        rows={openingRows}
                        zebra={false}
                        empty={<EmptyTip text={opening.loading ? "加载中…" : "暂无现金科目余额"} />}
                    />
                    <div className="mt-3 text-[12.5px] leading-5 text-(--muted-foreground)">
                        期初余额取期间起始日前的现金科目余额（含启用期初），期末余额取截至期末的现金科目余额。
                    </div>
                </Dialog>
            )}
            {formulaSettings.open && (
                <Dialog
                    title={`现金流量表取数公式（${monthText(period)}）`}
                    width={1080}
                    onClose={formulaSettings.hide}
                    footer={
                        <div className="flex items-center justify-between gap-3">
                            <Btn onClick={resetAll}>全部恢复默认</Btn>
                            <div className="flex gap-2">
                                <Btn onClick={formulaSettings.hide}>取消</Btn>
                                <Btn variant="primary" disabled={saving} onClick={() => void saveFormulas()}>
                                    {saving ? "保存中…" : "保存"}
                                </Btn>
                            </div>
                        </div>
                    }
                >
                    <div className="mb-2 text-[12.5px] leading-5 text-(--muted-foreground)">
                        支持四则运算与括号、行次引用 R1–R{smallBusiness ? 22 : nonProfit ? 61 : 35}（只能引用更小的行次）、科目发生额 JF/DF、
                        科目余额 QC/QM、现金流辅助项目 XJS/XJF/XJ，以及 AUTO()（系统按凭证对手方科目归类）。
                        恢复默认的行保存后使用系统公式。
                    </div>
                    {formulaSettings.loading && <LoadTip />}
                    {formulaSettings.error && <ErrorTip text={formulaSettings.error} />}
                    {formulaError && <ErrorTip text={formulaError} />}
                    <Table
                        cols={formulaCols}
                        rows={formulaRows}
                        zebra={false}
                        scrollY={400}
                        empty={<EmptyTip text={formulaSettings.loading ? "加载中…" : "暂无取数公式"} />}
                    />
                </Dialog>
            )}
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}

export function CashFlow() {
    return <CashFlowPage variant="month" />;
}
export function CashFlowQuarter() {
    return <CashFlowPage variant="quarter" />;
}
export function StandardCashFlow() {
    return <CashFlowPage variant="standard" />;
}

/* ---------- 部门利润表 ---------- */

/** 部门/项目利润表后端行：两类 DTO 结构一致，按行次取各维度金额。 */
type DimensionAmount = { current?: number; yearToDate?: number };
type DimensionSourceRow = {
    line?: number;
    amounts?: DimensionAmount[];
    total?: DimensionAmount;
};
type DimensionRow = {
    /** 稳定唯一行标识：企业准则模板里有空行次的「其中」行，不能直接用 line 作 rowKey。 */
    key: string;
    line: number;
    item: ReactNode;
    amounts?: DimensionAmount[];
    total?: DimensionAmount;
};

/**
 * 小企业会计准则（会小企02表）部门/项目利润表版式：13 行，
 * 不含「其中」子项、资产减值损失、公允价值变动收益、其他综合收益与每股收益。
 * dataLine=0 的行为合计行，按小准则公式逐维度现算（营业利润加投资收益）。
 */
const SMALL_BUSINESS_DIMENSION_LAYOUT: Array<{
    seq: number;
    label: string;
    dataLine: number;
    total: 0 | 1 | 2 | 3;
    indent?: boolean;
}> = [
    { seq: 1, label: "一、营业收入", dataLine: 1, total: 0 },
    { seq: 2, label: "减：营业成本", dataLine: 2, total: 0, indent: true },
    { seq: 3, label: "税金及附加", dataLine: 3, total: 0, indent: true },
    { seq: 4, label: "销售费用", dataLine: 4, total: 0, indent: true },
    { seq: 5, label: "管理费用", dataLine: 5, total: 0, indent: true },
    { seq: 6, label: "财务费用", dataLine: 6, total: 0, indent: true },
    { seq: 7, label: "加：投资收益（损失以“-”号填列）", dataLine: 9, total: 0, indent: true },
    { seq: 8, label: "二、营业利润（亏损以“－”号填列）", dataLine: 0, total: 1 },
    { seq: 9, label: "加：营业外收入", dataLine: 12, total: 0, indent: true },
    { seq: 10, label: "减：营业外支出", dataLine: 14, total: 0, indent: true },
    { seq: 11, label: "三、利润总额（亏损总额以“－”号填列）", dataLine: 0, total: 2 },
    { seq: 12, label: "减：所得税费用", dataLine: 17, total: 0, indent: true },
    { seq: 13, label: "四、净利润（净亏损以“－”号填列）", dataLine: 0, total: 3 },
];

/** 企业会计准则（现行，2019 版会企02表）部门/项目利润表版式：41 行，total 行按现行行次公式逐维度现算。 */
const CURRENT_DIMENSION_LAYOUT: Array<{
    seq: number;
    label: string;
    dataLine: number;
    total: 0 | 1 | 2 | 3 | 4;
    indent?: boolean;
}> = [
    { seq: 1, label: "一、营业收入", dataLine: 1, total: 0 },
    { seq: 2, label: "减：营业成本", dataLine: 2, total: 0, indent: true },
    { seq: 3, label: "税金及附加", dataLine: 3, total: 0, indent: true },
    { seq: 4, label: "销售费用", dataLine: 4, total: 0, indent: true },
    { seq: 5, label: "管理费用", dataLine: 5, total: 0, indent: true },
    { seq: 6, label: "研发费用", dataLine: 6, total: 0, indent: true },
    { seq: 7, label: "财务费用", dataLine: 7, total: 0, indent: true },
    { seq: 8, label: "其中：利息费用", dataLine: 8, total: 0, indent: true },
    { seq: 9, label: "利息收入", dataLine: 9, total: 0, indent: true },
    { seq: 10, label: "加：其他收益", dataLine: 10, total: 0, indent: true },
    { seq: 11, label: "投资收益（损失以“－”号填列）", dataLine: 11, total: 0, indent: true },
    { seq: 12, label: "其中：对联营企业和合营企业的投资收益", dataLine: 12, total: 0, indent: true },
    { seq: 13, label: "以摊余成本计量的金融资产终止确认收益", dataLine: 13, total: 0, indent: true },
    { seq: 14, label: "净敞口套期收益（损失以“－”号填列）", dataLine: 14, total: 0, indent: true },
    { seq: 15, label: "公允价值变动收益（损失以“－”号填列）", dataLine: 15, total: 0, indent: true },
    { seq: 16, label: "信用减值损失（损失以“-”号填列）", dataLine: 16, total: 0, indent: true },
    { seq: 17, label: "资产减值损失（损失以“-”号填列）", dataLine: 17, total: 0, indent: true },
    { seq: 18, label: "资产处置收益（损失以“-”号填列）", dataLine: 18, total: 0, indent: true },
    { seq: 19, label: "二、营业利润（亏损以“－”号填列）", dataLine: 0, total: 1 },
    { seq: 20, label: "加：营业外收入", dataLine: 20, total: 0, indent: true },
    { seq: 21, label: "减：营业外支出", dataLine: 21, total: 0, indent: true },
    { seq: 22, label: "三、利润总额（亏损总额以“－”号填列）", dataLine: 0, total: 2 },
    { seq: 23, label: "减：所得税费用", dataLine: 23, total: 0, indent: true },
    { seq: 24, label: "四、净利润（净亏损以“－”号填列）", dataLine: 0, total: 3 },
    { seq: 25, label: "五、其他综合收益的税后净额", dataLine: 25, total: 0 },
    { seq: 26, label: "(一)不能重分类进损益的其他综合收益", dataLine: 26, total: 0, indent: true },
    { seq: 27, label: "1.重新计量设定受益计划变动额", dataLine: 27, total: 0, indent: true },
    { seq: 28, label: "2.权益法下不能转损益的其他综合收益", dataLine: 28, total: 0, indent: true },
    { seq: 29, label: "3.其他权益工具投资公允价值变动", dataLine: 29, total: 0, indent: true },
    { seq: 30, label: "4.企业自身信用风险公允价值变动", dataLine: 30, total: 0, indent: true },
    { seq: 31, label: "(二)将重分类进损益的其他综合收益", dataLine: 31, total: 0, indent: true },
    { seq: 32, label: "1.权益法下可转损益的其他综合收益", dataLine: 32, total: 0, indent: true },
    { seq: 33, label: "2.其他债权投资公允价值变动", dataLine: 33, total: 0, indent: true },
    { seq: 34, label: "3.金融资产重分类计入其他综合收益的金额", dataLine: 34, total: 0, indent: true },
    { seq: 35, label: "4.其他债权投资信用减值准备", dataLine: 35, total: 0, indent: true },
    { seq: 36, label: "5.现金流量套期储备", dataLine: 36, total: 0, indent: true },
    { seq: 37, label: "6.外币财务报表折算差额", dataLine: 37, total: 0, indent: true },
    { seq: 38, label: "六、综合收益总额", dataLine: 0, total: 4 },
    { seq: 39, label: "七、每股收益：", dataLine: 39, total: 0 },
    { seq: 40, label: "(一)基本每股收益", dataLine: 40, total: 0, indent: true },
    { seq: 41, label: "(二)稀释每股收益", dataLine: 41, total: 0, indent: true },
];
// 综合收益总额（38 行）需按 净利润 + 其他综合收益（25 行）现算，用 4 表示。
type DimensionTotalKind = 0 | 1 | 2 | 3 | 4;

/**
 * 依据账套会计标准生成部门/项目利润表展示行：小企业会计准则（枚举值 2）切会小企02表，
 * 现行企业会计准则（枚举值 5）切 2019 版会企02表，其余沿用 2007 版会企02表 32 行模板。
 * 合计行（营业利润/利润总额/净利润/综合收益总额）逐维度按对应准则行次公式现算，
 * 合计列为各维度求和，与利润表主表、PDF、Excel 导出口径一致。
 */
function buildDimensionRows(
    rows: DimensionSourceRow[],
    dimensionCount: number,
    standard?: number,
): DimensionRow[] {
    // 账套会计标准尚未加载完成时不要先按「企业会计准则」铺满 32 行模板：
    // 否则会短暂闪现复杂版式，且标准就绪后切换版式时可能因重复 key 残留 DOM 行。
    if (standard == null) return [];
    const byLine = new Map(rows.map((r) => [Number(r.line), r]));
    if (standard === 5) {
        type Key = "current" | "yearToDate";
        const dim = (line: number, i: number, key: Key) => byLine.get(line)?.amounts?.[i]?.[key] ?? 0;
        const op = (i: number, key: Key) =>
            dim(1, i, key) - dim(2, i, key) - dim(3, i, key) - dim(4, i, key) - dim(5, i, key) - dim(6, i, key) - dim(7, i, key)
            + dim(10, i, key) + dim(11, i, key) + dim(14, i, key) + dim(15, i, key) - dim(16, i, key) - dim(17, i, key) + dim(18, i, key);
        const profit = (i: number, key: Key) => op(i, key) + dim(20, i, key) - dim(21, i, key);
        const net = (i: number, key: Key) => profit(i, key) - dim(23, i, key);
        const totalOf = (calc: DimensionTotalKind, i: number, key: Key) =>
            calc === 1 ? op(i, key)
                : calc === 2 ? profit(i, key)
                    : calc === 3 ? net(i, key)
                        : calc === 4 ? net(i, key) + dim(25, i, key)
                            : 0;
        return CURRENT_DIMENSION_LAYOUT.map(({ seq, label, dataLine, total, indent }) => {
            const amounts: DimensionAmount[] = [];
            let curSum = 0;
            let ytdSum = 0;
            for (let i = 0; i < dimensionCount; i++) {
                const current = total === 0 ? dim(dataLine, i, "current") : totalOf(total, i, "current");
                const yearToDate = total === 0 ? dim(dataLine, i, "yearToDate") : totalOf(total, i, "yearToDate");
                amounts.push({ current, yearToDate });
                curSum += current;
                ytdSum += yearToDate;
            }

            return {
                key: String(seq),
                line: seq,
                item: item(label, String(seq), "", "", { indent }).item,
                amounts,
                total: { current: curSum, yearToDate: ytdSum },
            };
        });
    }
    if (standard !== 2) {
        // 企业会计准则：整表铺满 32 行模板，缺失行补空（原行为）。
        // 模板里有空行次的「其中」子项（Number("") === 0），必须用独立 key 保证 rowKey 唯一。
        return buildIncomeRows().map((tpl, index) => {
            const line = Number(tpl.seq);
            const hit = byLine.get(line);
            return { key: tpl.seq === "" ? `sub-${index}` : tpl.seq, line, item: tpl.item, amounts: hit?.amounts, total: hit?.total };
        });
    }

    type Key = "current" | "yearToDate";
    const dim = (line: number, i: number, key: Key) => byLine.get(line)?.amounts?.[i]?.[key] ?? 0;
    const op = (i: number, key: Key) =>
        dim(1, i, key) - dim(2, i, key) - dim(3, i, key) - dim(4, i, key) - dim(5, i, key) - dim(6, i, key) + dim(9, i, key);
    const profit = (i: number, key: Key) => op(i, key) + dim(12, i, key) - dim(14, i, key);
    const net = (i: number, key: Key) => profit(i, key) - dim(17, i, key);
    const totalOf = (calc: 1 | 2 | 3, i: number, key: Key) =>
        calc === 1 ? op(i, key) : calc === 2 ? profit(i, key) : net(i, key);

    return SMALL_BUSINESS_DIMENSION_LAYOUT.map(({ seq, label, dataLine, total, indent }) => {
        const amounts: DimensionAmount[] = [];
        let curSum = 0;
        let ytdSum = 0;
        for (let i = 0; i < dimensionCount; i++) {
            const current = total === 0 ? dim(dataLine, i, "current") : totalOf(total, i, "current");
            const yearToDate = total === 0 ? dim(dataLine, i, "yearToDate") : totalOf(total, i, "yearToDate");
            amounts.push({ current, yearToDate });
            curSum += current;
            ytdSum += yearToDate;
        }

        return {
            key: String(seq),
            line: seq,
            item: item(label, String(seq), "", "", { indent }).item,
            amounts,
            total: { current: curSum, yearToDate: ytdSum },
        };
    });
}

/** 部门利润表行模型：项目 + 行次 + 各部门本期/本年累计金额。 */
type DeptIncomeRow = {
    key: string;
    line: number;
    item: ReactNode;
    amounts?: Array<{ current?: number; yearToDate?: number }>;
};

/** 项目利润表行模型：利润表模板行 + 后端按行次命中的项目金额（含合计）。 */
type ProjIncomeRow = {
    key: string;
    line: number;
    item: ReactNode;
    row?: {
        item?: string;
        line?: number;
        amounts?: Array<{ current?: number; yearToDate?: number }>;
        total?: { current?: number; yearToDate?: number };
    };
};

/** 自定义报表（透视）行模型：科目 × 12 个月 + 合计。 */
type PivotRow = {
    code?: string;
    name?: string;
    months?: Array<number | null | undefined>;
    total?: number | null | undefined;
};

/** 所有者权益变动表行模型：行标签 + 本年/上年各权益桶取值函数。 */
type EquityRow = {
    label: string;
    v: (c: number) => string;
    pv: (c: number) => string;
};

export function DepartmentIncome() {
    const { period, stepper } = useReportPeriod(1);
    const currentSet = useCurrentAccountSet();
    const exp = useReportExport();
    const prn = useReportPrint();
    const { data, loading, error, reload } = useReportData(
        period,
        "部门利润表加载失败",
        (api, accountSetId) =>
            api.accountsetsAccountSetIdReportsDepartmentIncomeGet({
                accountSetId,
                year: period.year,
                month: period.month,
            }),
    );

    const departments = data?.departments ?? [];
    const rows = data?.rows ?? [];
    // 按账套会计标准切换版式：小企业会计准则用会小企02表 13 行，其余沿用会企02表 32 行模板铺满，
    // 缺失行补空（整表列出，无数据行显示空/0.00）；账套标准未就绪时 buildDimensionRows 返回空表。
    const fullRows = useMemo<DeptIncomeRow[]>(
        () => buildDimensionRows(rows, departments.length, currentSet?.standard),
        [rows, departments.length, currentSet?.standard],
    );
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <PeriodStepper {...stepper} />
                        <HelpButton
                            title="部门利润表口径说明"
                            items={[
                                "按凭证分录上的部门辅助核算归集收入与费用，只统计已过账凭证。",
                                "行次归集与利润表一致；期末结转损益凭证整张剔除，避免与损益类发生额重复。",
                                "未填部门的损益发生额汇总到「未分配部门」列，各列合计应等于利润表同口径金额。",
                                "表头金额为「本年累计」与「本期」，与账套会计标准对应的会企/会小企版式一致。",
                            ]}
                        />
                    </>
                }
                right={
                    <>
                        <PrintBtn loading={prn.printing} onClick={() => void prn.run("department-income", { year: period.year, month: period.month })}>打印</PrintBtn>
                        <ExportBtn onClick={() => void exp.run("department-income", { year: period.year, month: period.month })}>导出</ExportBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <AntTable<DeptIncomeRow>
                    pagination={false}
                    rowKey={(r) => r.key}
                    dataSource={fullRows}
                    scroll={{ x: "max-content" }}
                    locale={{ emptyText: "暂无数据" }}
                    columns={[
                        { title: "项目", dataIndex: "item", align: "left" },
                        { title: "行次", dataIndex: "line", width: 60, align: "center", className: "text-(--muted-foreground)" },
                        ...departments.map((d, i) => ({
                            title: d.name,
                            align: "center" as const,
                            children: [
                                {
                                    title: "本期金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: DeptIncomeRow) => nf(r.amounts?.[i]?.current),
                                },
                                {
                                    title: "本年累计金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: DeptIncomeRow) => nf(r.amounts?.[i]?.yearToDate),
                                },
                            ],
                        })),
                    ]}
                />
            </div>
            <Pager total={rows.length} />
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
        </Page>
    );
}

/* ---------- 项目利润表 ---------- */

export function ProjectIncome() {
    const { period, stepper } = useReportPeriod(1);
    const currentSet = useCurrentAccountSet();
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const exp = useReportExport();
    const { data, loading, error, reload } = useReportData(
        period,
        "项目利润表加载失败",
        (api, accountSetId) =>
            api.accountsetsAccountSetIdReportsProjectIncomeGet({
                accountSetId,
                year: period.year,
                month: period.month,
            }),
    );
    const [tipClosed, setTipClosed] = useState(false);
    // 引导新建项目（参考主流代账软件）：无项目档案时弹窗给出新增入口。
    // 「项目」类别未启用时先一键启用；已启用则直接内嵌新增表单（编码自动带出）。
    const [catChecked, setCatChecked] = useState(false);
    const [projectEnabled, setProjectEnabled] = useState(false);
    const [enabling, setEnabling] = useState(false);
    const [form, setForm] = useState({ code: "", name: "", remark: "" });
    const [codeLoading, setCodeLoading] = useState(false);
    const [saving, setSaving] = useState(false);
    const [formError, setFormError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    const projects = data?.projects ?? [];
    const rows = data?.rows ?? [];
    const {
        items: projectArchive,
        loading: archiveLoading,
        reload: reloadArchive,
    } = useAssistItems(accountSetId, 5, token);
    // 接口按「项目」维度逐行拆解收入与成本费用（与部门利润表同一套行归集）：
    // 明细项目行 + 营业利润/利润总额/净利润计算行，每行含各项目金额与合计列。
    // 按账套会计标准切换版式：小企业会计准则用会小企02表 13 行，其余沿用会企02表 32 行模板铺满，
    // 缺失行补空（整表列出，无数据行显示空/0.00）；账套标准未就绪时 buildDimensionRows 返回空表。
    const fullRows = useMemo<ProjIncomeRow[]>(
        () =>
            buildDimensionRows(rows, projects.length, currentSet?.standard).map((d) => ({
                key: d.key,
                line: d.line,
                item: d.item,
                row: { line: d.line, amounts: d.amounts, total: d.total },
            })),
        [rows, projects.length, currentSet?.standard],
    );

    // 引导只看「项目」档案：报表列来自已过账凭证引用的项目，拿它判定会让新建成功后仍反复弹窗。
    const showTip = projectArchive.length === 0 && !archiveLoading && !loading && !error && !tipClosed;

    /** 取「项目」类别下一个建议编码（失败不阻塞，允许手填）。 */
    const fetchNextCode = useCallback(
        async (alive: () => boolean) => {
            if (!token || !accountSetId) return;
            setCodeLoading(true);
            try {
                const code = await new AssistItemsApi(apiConfig(token)).accountsetsAccountSetIdAssistItemsNextCodeGet({
                    accountSetId,
                    type: 5,
                });
                if (alive()) setForm((prev) => ({ ...prev, code }));
            } catch {
                // 取不到建议编码时保持可手动填写
            } finally {
                if (alive()) setCodeLoading(false);
            }
        },
        [token, accountSetId],
    );

    // 弹窗打开时查明「项目」类别启用状态；已启用则顺带取建议编码。
    useEffect(() => {
        if (!showTip || !token || !accountSetId) {
            return;
        }
        let active = true;
        const alive = () => active;
        setCatChecked(false);
        setProjectEnabled(false);
        setFormError(null);
        new AssistItemsApi(apiConfig(token))
            .accountsetsAccountSetIdAssistItemsCategoriesGet({ accountSetId })
            .then(async (cats) => {
                if (!active) return;
                const enabled = cats.find((c) => c.type === 5)?.isEnabled === true;
                setProjectEnabled(enabled);
                setCatChecked(true);
                if (enabled) {
                    await fetchNextCode(alive);
                }
            })
            .catch(async (e) => {
                if (!active) return;
                setCatChecked(true);
                setFormError(await apiErrorMessage(e, "检查项目辅助核算状态失败"));
            });
        return () => {
            active = false;
        };
    }, [showTip, token, accountSetId, fetchNextCode]);

    // 操作反馈轻提示 2.4s 自动消失。
    useEffect(() => {
        if (!toast) {
            return;
        }
        const timer = setTimeout(() => setToast(null), 2400);
        return () => clearTimeout(timer);
    }, [toast]);

    /** 一键启用「项目」辅助核算类别（PUT assist-types 整体覆盖，保留其它已启用类别）。 */
    const enableCategory = async () => {
        if (!token || !accountSetId || enabling) return;
        setEnabling(true);
        setFormError(null);
        try {
            const cats = await new AssistItemsApi(apiConfig(token)).accountsetsAccountSetIdAssistItemsCategoriesGet({
                accountSetId,
            });
            const desired = cats.filter((c) => c.isEnabled).map((c) => c.type as number);
            if (!desired.includes(5)) {
                desired.push(5);
            }
            await new AccountSetsApi(apiConfig(token)).accountSetsIdAssistTypesPut({ id: accountSetId, requestBody: desired });
            setProjectEnabled(true);
            await fetchNextCode(() => true);
        } catch (e) {
            setFormError(await apiErrorMessage(e, "启用项目辅助核算失败，请重试。"));
        } finally {
            setEnabling(false);
        }
    };

    /** 保存新增项目：本地校验编码规则与必填（与档案页一致），成功后刷新报表出现项目列。 */
    const saveProject = async () => {
        if (!token || !accountSetId || saving) return;
        const code = form.code.trim();
        const name = form.name.trim();
        if (!code) {
            setFormError("请填写项目编码");
            return;
        }
        if (code.length > ASSIST_CODE_MAX_LENGTH) {
            setFormError(`项目编码不能超过 ${ASSIST_CODE_MAX_LENGTH} 个字符`);
            return;
        }
        const expected = assistExpectedCodeLength(5, 1);
        if (code.length !== expected) {
            setFormError(`项目编码应为 ${expected} 位，当前为 ${code.length} 位`);
            return;
        }
        if (!name) {
            setFormError("请填写项目名称");
            return;
        }
        setSaving(true);
        setFormError(null);
        try {
            await new AssistItemsApi(apiConfig(token)).accountsetsAccountSetIdAssistItemsPost({
                accountSetId,
                createAssistItemRequest: {
                    type: 5,
                    code,
                    name,
                    parentId: null,
                    remark: form.remark.trim() || null,
                },
            });
            invalidateAssistItems(accountSetId, 5);
            await reloadArchive(true);
            setTipClosed(true);
            // 报表列来自已过账凭证上引用的项目：新档案要等制单选用后才会出现在表头。
            setToast("项目已新增，凭证中选择该项目后即可在此查看损益");
            reload();
        } catch (e) {
            setFormError(await apiErrorMessage(e, "新增项目失败，请重试。"));
        } finally {
            setSaving(false);
        }
    };

    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <PeriodStepper {...stepper} />
                        <HelpButton
                            title="项目利润表口径说明"
                            items={[
                                "按凭证分录上的项目辅助核算归集收入与费用，只统计已过账凭证。",
                                "行次归集与利润表一致；期末结转损益凭证整张剔除。",
                                "未填项目的损益发生额汇总到「未分配项目」列，各项目列合计与利润表同口径金额一致。",
                                "表头金额为「本年累计」与「本期」，版式随账套会计标准切换。",
                            ]}
                        />
                    </>
                }
                right={
                    <>
                        <ExportBtn onClick={() => void exp.run("project-income", { year: period.year, month: period.month })}>导出</ExportBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <AntTable<ProjIncomeRow>
                    pagination={false}
                    rowKey={(r) => r.key}
                    dataSource={fullRows}
                    scroll={{ x: "max-content" }}
                    locale={{ emptyText: "暂无数据" }}
                    columns={[
                        { title: "项目", dataIndex: "item", align: "left" },
                        { title: "行次", dataIndex: "line", width: 60, align: "center", className: "text-(--muted-foreground)" },
                        ...projects.map((p, i) => ({
                            title: p.name,
                            align: "center" as const,
                            children: [
                                {
                                    title: "本期金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: ProjIncomeRow) => nf(r.row?.amounts?.[i]?.current),
                                },
                                {
                                    title: "本年累计金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: ProjIncomeRow) => nf(r.row?.amounts?.[i]?.yearToDate),
                                },
                            ],
                        })),
                        {
                            title: "合计",
                            align: "center" as const,
                            children: [
                                {
                                    title: "本期金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: ProjIncomeRow) => nf(r.row?.total?.current),
                                },
                                {
                                    title: "本年累计金额",
                                    align: "right" as const,
                                    render: (_: unknown, r: ProjIncomeRow) => nf(r.row?.total?.yearToDate),
                                },
                            ],
                        },
                    ]}
                />
            </div>
            <Pager total={rows.length} />
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            {/* 引导弹窗：无项目档案时提示并引导新增（类别未启用先启用，已启用直接内嵌新增表单） */}
            {showTip && (
                <Dialog
                    title={projectEnabled ? "新增项目" : "提示"}
                    width={480}
                    onClose={() => setTipClosed(true)}
                    footer={
                        projectEnabled ? (
                            <>
                                <Btn variant="primary" disabled={saving || codeLoading} onClick={() => void saveProject()}>
                                    保存
                                </Btn>
                                <Btn onClick={() => setTipClosed(true)}>返回</Btn>
                            </>
                        ) : (
                            <>
                                <Btn variant="primary" disabled={enabling || !catChecked} onClick={() => void enableCategory()}>
                                    启用「项目」辅助核算
                                </Btn>
                                <Btn onClick={() => setTipClosed(true)}>返回</Btn>
                            </>
                        )
                    }
                >
                    {!catChecked ? (
                        <div className="py-6 text-center text-(--muted-foreground)">正在检查项目辅助核算状态…</div>
                    ) : projectEnabled ? (
                        <div className="flex flex-col gap-4">
                            <div className="text-[13px] leading-5 text-(--muted-foreground)">
                                暂无项目信息，项目利润表按凭证分录上的项目辅助核算归集数据，请先新增项目。
                            </div>
                            <label className="flex items-center gap-3">
                                <span className="w-[80px] text-right">
                                    <span className="mr-0.5 text-(--danger)">*</span>项目编码
                                </span>
                                <TextInput
                                    className={FORM_CONTROL_W}
                                    value={form.code}
                                    disabled={codeLoading}
                                    maxLength={ASSIST_CODE_MAX_LENGTH}
                                    onChange={(v) => setForm({ ...form, code: v })}
                                    placeholder="2 位编码，如 01"
                                />
                            </label>
                            <label className="flex items-center gap-3">
                                <span className="w-[80px] text-right">
                                    <span className="mr-0.5 text-(--danger)">*</span>项目名称
                                </span>
                                <TextInput
                                    className={FORM_CONTROL_W}
                                    value={form.name}
                                    maxLength={50}
                                    onChange={(v) => setForm({ ...form, name: v })}
                                    placeholder="如 A 项目"
                                />
                            </label>
                            <label className="flex items-start gap-3">
                                <span className="mt-1 w-[80px] text-right">备注</span>
                                <TextInput
                                    className={FORM_CONTROL_W}
                                    value={form.remark}
                                    maxLength={100}
                                    onChange={(v) => setForm({ ...form, remark: v })}
                                    placeholder="选填"
                                />
                            </label>
                            {formError && <div className="text-[12.5px] text-(--danger)">{formError}</div>}
                        </div>
                    ) : (
                        <div className="flex flex-col gap-3">
                            <div className="py-2 text-center">暂无项目信息，请先设置项目！</div>
                            <div className="text-[13px] leading-5 text-(--muted-foreground)">
                                项目利润表需要账套启用「项目」辅助核算，并在档案中维护项目。点击下方按钮可一键启用，
                                启用后即可在此直接新增项目。
                            </div>
                            {formError && <div className="text-[12.5px] text-(--danger)">{formError}</div>}
                        </div>
                    )}
                </Dialog>
            )}
        </Page>
    );
}

/* ---------- 数据透视表（自定义报表） ---------- */

export function Pivot() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const defaultPeriod = useDefaultAccountingPeriod();
    const [reports, setReports] = useState<CustomReportDto[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [checked, setChecked] = useState<Set<string>>(new Set());
    // 介绍弹窗默认不弹，只在点击工具行「说明」时打开。
    const [guideOpen, setGuideOpen] = useState(false);
    const [creating, setCreating] = useState(false);
    const [form, setForm] = useState({ code: "", name: "", valueType: 1 });
    // 渲染目标（报表 id + 年度）与渲染结果；年度步进会重新请求 /render（后端支持 year 参数）。
    const [renderTarget, setRenderTarget] = useState<{ id: string; year: number } | null>(null);
    const [rendered, setRendered] = useState<CustomReportRenderDto | null>(null);
    const [renderLoading, setRenderLoading] = useState(false);
    const [renderError, setRenderError] = useState<string | null>(null);
    const [toast, setToast] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!token || !accountSetId) {
            return;
        }
        setLoading(true);
        setError(null);
        try {
            setReports(await new CustomReportsApi(apiConfig(token)).accountsetsAccountSetIdCustomReportsGet({ accountSetId }));
        } catch (e) {
            setError(await apiErrorMessage(e, "自定义报表加载失败"));
        } finally {
            setLoading(false);
        }
    }, [token, accountSetId]);
    useEffect(() => {
        void reload();
    }, [reload]);

    useEffect(() => {
        if (!renderTarget || !token || !accountSetId) {
            return;
        }
        let alive = true;
        setRenderLoading(true);
        setRenderError(null);
        new CustomReportsApi(apiConfig(token))
            .accountsetsAccountSetIdCustomReportsIdRenderGet({ accountSetId, id: renderTarget.id, year: renderTarget.year })
            .then((d) => {
                if (alive) {
                    setRendered(d);
                }
            })
            .catch(async (e) => {
                if (alive) {
                    setRenderError(await apiErrorMessage(e, "渲染失败"));
                }
            })
            .finally(() => {
                if (alive) {
                    setRenderLoading(false);
                }
            });
        return () => {
            alive = false;
        };
    }, [renderTarget, token, accountSetId]);

    // 操作反馈轻提示 2.4s 自动消失（沿用原 ToastBar 行为）。
    useEffect(() => {
        if (!toast) {
            return;
        }
        const timer = setTimeout(() => setToast(null), 2400);
        return () => clearTimeout(timer);
    }, [toast]);

    if (!token || !accountSetId) {
        return (
            <Page>
                <ErrorTip text="缺少登录态或账套上下文，无法加载数据透视表。" />
            </Page>
        );
    }

    const create = async () => {
        try {
            await new CustomReportsApi(apiConfig(token)).accountsetsAccountSetIdCustomReportsPost({
                accountSetId,
                saveCustomReportRequest: { code: form.code, name: form.name, valueType: form.valueType },
            });
            setCreating(false);
            setForm({ code: "", name: "", valueType: 1 });
            setToast("创建成功");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "创建失败"));
        }
    };

    const del = async (ids: string[]) => {
        const api = new CustomReportsApi(apiConfig(token));
        const results = await Promise.allSettled(ids.map((id) => api.accountsetsAccountSetIdCustomReportsIdDelete({ accountSetId, id })));
        const failed = results.filter((r) => r.status === "rejected").length;
        setChecked(new Set());
        setToast(failed === 0 ? "删除成功" : `${failed} 个删除失败`);
        await reload();
    };

    const copy = async (r: CustomReportDto) => {
        try {
            await new CustomReportsApi(apiConfig(token)).accountsetsAccountSetIdCustomReportsPost({
                accountSetId,
                saveCustomReportRequest: {
                    code: `${r.code ?? "REPORT"}-C${reports.length + 1}`.slice(0, 50),
                    name: `${r.name ?? "报表"}（副本）`,
                    valueType: r.valueType ?? 1,
                },
            });
            setToast("复制成功");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "复制失败"));
        }
    };

    const view = (r: CustomReportDto) => {
        setRendered(null);
        setRenderTarget({ id: r.id ?? "", year: defaultPeriod.year });
    };

    const fmtTime = (v: Date | string | null | undefined): string => (v ? new Date(v).toLocaleString("zh-CN", { hour12: false }) : "");
    const allChecked = reports.length > 0 && reports.every((r) => checked.has(String(r.id ?? "")));
    const toggleAll = () =>
        setChecked(allChecked ? new Set() : new Set(reports.map((r) => String(r.id ?? ""))));
    const cols: Col[] = [
        {
            key: "ck",
            title: <CheckBox label="" checked={allChecked} onChange={toggleAll} />,
            width: "40px",
            render: (row: Row) => (
                <CheckBox
                    label=""
                    checked={checked.has(String(row.id))}
                    onChange={() =>
                        setChecked((prev) => {
                            const next = new Set(prev);
                            if (next.has(String(row.id))) {
                                next.delete(String(row.id));
                            } else {
                                next.add(String(row.id));
                            }
                            return next;
                        })
                    }
                />
            ),
        },
        { key: "code", title: "报表编码", width: "140px" },
        { key: "name", title: "报表名称" },
        { key: "creator", title: "创建人", width: "110px" },
        { key: "createTime", title: "创建时间", width: "170px" },
        { key: "modifier", title: "修改人", width: "110px" },
        { key: "modifyTime", title: "修改时间", width: "170px" },
        {
            key: "ops",
            title: "操作", fixed: "right",
            width: "100px",
            render: (row: Row) => (
                <span className="flex gap-2 text-[13px] text-(--brand)">
                    <span
                        className="cursor-pointer hover:underline"
                        onClick={() => {
                            const r = reports.find((x) => x.id === row.id);
                            if (r) {
                                view(r);
                            }
                        }}
                    >
                        查看
                    </span>
                    <span className="cursor-pointer hover:underline" onClick={() => void del([String(row.id)])}>
                        删除
                    </span>
                </span>
            ),
        },
    ];
    const renderName = reports.find((r) => r.id === renderTarget?.id)?.name ?? rendered?.name ?? "";
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <Btn variant="primary" onClick={() => setCreating(true)}>
                            新增
                        </Btn>
                        <Btn variant="link" onClick={() => setGuideOpen(true)}>
                            说明
                        </Btn>
                        <Btn
                            onClick={() => {
                                if (checked.size !== 1) {
                                    setToast("请先勾选恰好一个报表再复制");
                                    return;
                                }
                                const r = reports.find((x) => x.id === [...checked][0]);
                                if (r) {
                                    void copy(r);
                                }
                            }}
                        >
                            复制
                        </Btn>
                        <Btn onClick={() => checked.size > 0 && void del([...checked])}>批量删除</Btn>
                    </>
                }
                right={<ReloadButton onClick={() => void reload()} />}
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <Table
                    cols={cols}
                    rows={reports.map((r) => ({
                        id: r.id ?? "",
                        code: r.code ?? "",
                        name: r.name ?? "",
                        creator: r.createdBy ?? "",
                        createTime: fmtTime(r.createdAt),
                        modifier: r.modifiedBy ?? "",
                        modifyTime: fmtTime(r.modifiedAt),
                    }))}
                    zebra={false}
                    empty={<EmptyTip text={loading ? "加载中…" : "暂无数据"} />}
                />
            </div>
            <Pager total={reports.length} />
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
            {/* 介绍弹窗：默认不弹，点工具行「说明」打开 */}
            {guideOpen && (
                <Dialog
                    title="数据透视表"
                    width={640}
                    onClose={() => setGuideOpen(false)}
                    footer={
                        <Btn variant="primary" onClick={() => setGuideOpen(false)}>
                            去看看
                        </Btn>
                    }
                >
                    <div className="flex items-center gap-8">
                        <div className="flex h-[160px] w-[240px] shrink-0 items-center justify-center rounded-lg bg-(--table-zebra-bg) text-[13px] text-(--muted-foreground)">
                            插画
                        </div>
                        <div className="flex flex-col gap-3 leading-6 text-(--muted-foreground)">
                            <span>
                                您可以通过数据透视表将会计科目、辅助核算类别、取值金额等字段通过拖拽方式，自定义会计区间来查看不同级别的明细数据；
                            </span>
                            <span>
                                根据你自己的需求对报表数据进行自定义排列组合布局，生成属于您的专属数据报表
                            </span>
                        </div>
                    </div>
                </Dialog>
            )}
            {/* 新增弹窗 */}
            {creating && (
                <Dialog
                    title="新增数据透视表"
                    onClose={() => setCreating(false)}
                    footer={
                        <>
                            <Btn variant="primary" onClick={() => void create()}>
                                保存
                            </Btn>
                            <Btn onClick={() => setCreating(false)}>
                                取消
                            </Btn>
                        </>
                    }
                >
                    <div className="flex flex-col gap-4">
                        <label className="flex items-center gap-3">
                            <span className="w-[70px] text-right">报表编码</span>
                            <TextInput
                                className={FORM_CONTROL_W}
                                value={form.code}
                                onChange={(v) => setForm({ ...form, code: v })}
                                placeholder="如 ZCZK2026"
                            />
                        </label>
                        <label className="flex items-center gap-3">
                            <span className="w-[70px] text-right">报表名称</span>
                            <TextInput
                                className={FORM_CONTROL_W}
                                value={form.name}
                                onChange={(v) => setForm({ ...form, name: v })}
                                placeholder="如 资产负债透视"
                            />
                        </label>
                        <label className="flex items-center gap-3">
                            <span className="w-[70px] text-right">取值口径</span>
                            <Select
                                className={FORM_CONTROL_W}
                                value={String(form.valueType)}
                                onChange={(v) => setForm({ ...form, valueType: Number(v) })}
                                options={[
                                    { value: "1", label: "期末余额" },
                                    { value: "2", label: "期间发生额" },
                                ]}
                            />
                        </label>
                    </div>
                </Dialog>
            )}
            {/* 渲染结果弹窗：科目 × 12 个月，年度步进真实传给 /render */}
            {renderTarget && (
                <Dialog
                    title={`${renderName}（${renderTarget.year} 年 · ${rendered?.valueType === 2 ? "期间发生额" : "期末余额"}）`}
                    width={1000}
                    onClose={() => setRenderTarget(null)}
                    footer={
                        <Btn variant="primary" onClick={() => setRenderTarget(null)}>
                            关闭
                        </Btn>
                    }
                >
                    <div className="mb-3 flex justify-end">
                        <PeriodStepper
                            text={`${renderTarget.year}年`}
                            picker="year"
                            value={{ year: renderTarget.year, month: 12 }}
                            onPrev={() => setRenderTarget({ ...renderTarget, year: renderTarget.year - 1 })}
                            onNext={() => setRenderTarget({ ...renderTarget, year: renderTarget.year + 1 })}
                            onPick={(p) => setRenderTarget({ ...renderTarget, year: p.year })}
                        />
                    </div>
                    {renderLoading && <LoadTip />}
                    {renderError && <ErrorTip text={renderError} />}
                    <AntTable<PivotRow>
                        pagination={false}
                        rowKey={(r) => r.code ?? ""}
                        dataSource={rendered?.rows ?? []}
                        scroll={{ x: "max-content", y: "calc(56vh - 40px)" }}
                        locale={{ emptyText: `${renderTarget.year} 年无数据` }}
                        rowClassName={(_, i) => (i % 2 === 1 ? "bg-(--table-zebra-bg)" : "")}
                        columns={[
                            { title: "科目编码", dataIndex: "code", align: "left" },
                            { title: "科目名称", dataIndex: "name", align: "left" },
                            ...Array.from({ length: 12 }, (_, m) => ({
                                title: `${m + 1}月`,
                                align: "right" as const,
                                render: (_: unknown, r: PivotRow) => (
                                    <span className={(r.months?.[m] ?? 0) < 0 ? "text-(--danger)" : "text-(--foreground)"}>
                                        {nf(r.months?.[m])}
                                    </span>
                                ),
                            })),
                            {
                                title: "合计",
                                align: "right",
                                render: (_: unknown, r: PivotRow) => (
                                    <span className={`font-medium ${(r.total ?? 0) < 0 ? "text-(--danger)" : "text-(--foreground)"}`}>
                                        {nf(r.total)}
                                    </span>
                                ),
                            },
                        ]}
                    />
                </Dialog>
            )}
        </Page>
    );
}

/* ---------- 费用明细表 ---------- */

export function ExpenseDetail() {
    const { period, stepper } = useReportPeriod(1);
    const exp = useReportExport();
    const prn = useReportPrint();
    const { data, loading, error, reload } = useReportData(
        period,
        "费用明细表加载失败",
        (api, accountSetId) =>
            api.accountsetsAccountSetIdReportsExpenseDetailGet({
                accountSetId,
                year: period.year,
                month: period.month,
            }),
    );
    const [expandAll, setExpandAll] = useState(true);

    const all = data?.rows ?? [];
    const visible = expandAll ? all : all.filter((r) => (r.level ?? 1) === 1);
    const topRows = all.filter((r) => (r.level ?? 1) === 1);
    // 总计只汇总正数发生额（后端已把 ≤0 的红字冲减置空）；全空时显示空白，对标主流代账软件。
    const totalCurrent = topRows.reduce((s, r) => s + (r.current ?? 0), 0);
    const totalSum = topRows.reduce((s, r) => s + (r.total ?? 0), 0);
    const rows: Row[] = [
        ...visible.map((r) => ({
            code: `${r.hasChildren ? "⌄ " : "　".repeat(Math.max((r.level ?? 1) - 1, 0))}${r.code ?? ""}`,
            name: r.name ?? "",
            cur: nf(r.current),
            total: nf(r.total),
        })),
        {
            code: "",
            name: "总计",
            cur: totalCurrent > 0 ? nf(totalCurrent) : "",
            total: totalSum > 0 ? nf(totalSum) : "",
            __style: { fontWeight: 700 },
        },
    ];
    const cols: Col[] = [
        { key: "code", title: "科目编码", width: "140px" },
        { key: "name", title: "科目名称" },
        { key: "cur", title: `${monthText(period)}金额`, align: "right", width: "160px", neg: true },
        { key: "total", title: "合计", align: "right", width: "160px", neg: true },
    ];
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <PeriodStepper {...stepper} />
                        <CheckBox label="展开所有级次" checked={expandAll} onChange={() => setExpandAll((v) => !v)} />
                    </>
                }
                right={
                    <>
                        <PrintBtn loading={prn.printing} onClick={() => void prn.run("expense-detail", { year: period.year, month: period.month })}>打印</PrintBtn>
                        <ExportBtn onClick={() => void exp.run("expense-detail", { year: period.year, month: period.month })}>导出</ExportBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <Table cols={cols} rows={rows} zebra={false} />
            </div>
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
        </Page>
    );
}

/* ---------- 所有者权益变动表 ---------- */

const EQ_COLS = ["实收资本", "优先股", "永续债", "其他", "资本公积", "减：库存股", "其他综合收益", "专项储备", "盈余公积", "未分配利润", "所有者权益合计"];

/** 列下标 → 后端权益桶（0 实收资本 / 1 资本公积 / 2 盈余公积 / 3 未分配利润 / 4 合计）。 */
const EQ_BUCKET_BY_COL: Record<number, number> = { 0: 0, 4: 1, 8: 2, 9: 3, 10: 4 };

/** 小企业会计准则的权益项目只有四类：实收资本、资本公积、盈余公积、未分配利润（无其他权益工具/库存股/其他综合收益/专项储备）。 */
const SB_EQ_COL_INDEXES = [0, 4, 8, 9, 10];
const EQ_ITEMS = ["实收资本（或股本）", "资本公积", "盈余公积", "未分配利润", "所有者权益合计"];

export function EquityChange() {
    // 后端端点仅按年度取数（equity-change?year=），步进器按年切换。
    const { period, stepper } = useReportPeriod(12);
    const exp = useReportExport();
    const currentSet = useCurrentAccountSet();
    /** 小企业会计准则不要求编制所有者权益变动表，按管理参考口径简化版式（未来适用法，不设追溯调整行）。 */
    const smallBusiness = currentSet?.standard === 2;
    const { data, loading, error, reload } = useReportData(
        period,
        "所有者权益变动表加载失败",
        (api, accountSetId) => api.accountsetsAccountSetIdReportsEquityChangeGet({ accountSetId, year: period.year }),
    );

    const byName = new Map<string, EquityChangeRowDto>();
    for (const r of data?.rows ?? []) {
        if (r.item) {
            byName.set(r.item, r);
        }
    }
    /** 取某列（权益桶）在某字段的展示值。 */
    const val = (col: number, pick: (r: EquityChangeRowDto) => number | undefined): string => {
        const bucket = EQ_BUCKET_BY_COL[col];
        if (bucket == null) {
            return "";
        }
        const r = byName.get(EQ_ITEMS[bucket]);
        return r ? nf(pick(r)) : "";
    };
    const deltaOf = (r: EquityChangeRowDto, begin: "currentBegin" | "priorBegin", end: "currentEnd" | "priorEnd"): number =>
        (r[end] ?? 0) - (r[begin] ?? 0);
    /** 净利润落在未分配利润列(9)与合计列(10)；利润表口径、剔除结转凭证，无其他综合收益数据时综合收益总额即净利润。 */
    const profitAt = (col: number, prior: boolean): string => {
        if (col !== 9 && col !== 10) return "";
        const value = prior ? data?.priorNetProfit : data?.netProfit;
        return value == null ? "" : nf(value);
    };

    /** 一般企业：会企04表行次，含会计政策变更/前期差错更正与综合收益总额。 */
    const enterpriseRows = [
        { label: "一、上年年末余额", v: (c: number) => val(c, (r) => r.priorEnd), pv: (c: number) => val(c, (r) => r.priorBegin) },
        { label: "  加：会计政策变更", v: () => "", pv: () => "" },
        { label: "  前期差错更正", v: () => "", pv: () => "" },
        { label: "  其他", v: () => "", pv: () => "" },
        { label: "二、本年年初余额", v: (c: number) => val(c, (r) => r.currentBegin), pv: (c: number) => val(c, (r) => r.priorBegin) },
        { label: "三、本年增减变动金额（减少以“-”号填列）", v: (c: number) => val(c, (r) => deltaOf(r, "currentBegin", "currentEnd")), pv: (c: number) => val(c, (r) => deltaOf(r, "priorBegin", "priorEnd")) },
        { label: "  （一）综合收益总额", v: (c: number) => profitAt(c, false), pv: (c: number) => profitAt(c, true) },
        { label: "  （二）所有者投入和减少资本", v: () => "", pv: () => "" },
        { label: "    1.所有者投入的普通股", v: () => "", pv: () => "" },
        { label: "    2.其他权益工具持有者投入资本", v: () => "", pv: () => "" },
        { label: "  （三）利润分配", v: () => "", pv: () => "" },
        { label: "    1.提取盈余公积", v: () => "", pv: () => "" },
        { label: "    2.对所有者（或股东）的分配", v: () => "", pv: () => "" },
        { label: "  （四）所有者权益内部结转", v: () => "", pv: () => "" },
        { label: "四、本年年末余额", v: (c: number) => val(c, (r) => r.currentEnd), pv: (c: number) => val(c, (r) => r.priorEnd) },
    ];
    /** 小企业会计准则：未来适用法不追溯调整，故无会计政策变更/前期差错更正行，也无综合收益与其他权益工具。 */
    const smallBusinessRows = [
        { label: "一、上年年末余额", v: (c: number) => val(c, (r) => r.priorEnd), pv: (c: number) => val(c, (r) => r.priorBegin) },
        { label: "二、本年年初余额", v: (c: number) => val(c, (r) => r.currentBegin), pv: (c: number) => val(c, (r) => r.priorBegin) },
        { label: "三、本年增减变动金额（减少以“-”号填列）", v: (c: number) => val(c, (r) => deltaOf(r, "currentBegin", "currentEnd")), pv: (c: number) => val(c, (r) => deltaOf(r, "priorBegin", "priorEnd")) },
        { label: "  （一）净利润", v: (c: number) => profitAt(c, false), pv: (c: number) => profitAt(c, true) },
        { label: "  （二）所有者投入和减少资本", v: () => "", pv: () => "" },
        { label: "    1.所有者投入的普通股", v: () => "", pv: () => "" },
        { label: "  （三）利润分配", v: () => "", pv: () => "" },
        { label: "    1.提取盈余公积", v: () => "", pv: () => "" },
        { label: "    2.对所有者（或股东）的分配", v: () => "", pv: () => "" },
        { label: "  （四）所有者权益内部结转", v: () => "", pv: () => "" },
        { label: "四、本年年末余额", v: (c: number) => val(c, (r) => r.currentEnd), pv: (c: number) => val(c, (r) => r.priorEnd) },
    ];
    // 准则未就绪时不先渲染会企04表 16 行版式，避免小准则账套首屏闪现复杂表格。
    const rows = currentSet?.standard == null ? [] : smallBusiness ? smallBusinessRows : enterpriseRows;

    const total = byName.get(EQ_ITEMS[4]);
    // 勾稽：四个权益桶之和应等于「所有者权益合计」行（期初、期末各校验一次）。
    const bucketSum = (pick: "currentBegin" | "currentEnd") =>
        EQ_ITEMS.slice(0, 4).reduce((s, name) => s + (byName.get(name)?.[pick] ?? 0), 0);
    const beginGap = total ? bucketSum("currentBegin") - (total.currentBegin ?? 0) : 0;
    const endGap = total ? bucketSum("currentEnd") - (total.currentEnd ?? 0) : 0;
    const balanced = Math.abs(beginGap) < 0.01 && Math.abs(endGap) < 0.01;

    /** 权益桶列组：本年/上年各 11 列（实收资本 + 其他权益工具 3 列 + 其余 7 列）。 */
    const equityYearColumns = (prior: boolean) => [
        {
            title: "实收资本",
            align: "right" as const,
            className: "tabular-nums",
            render: (_: unknown, r: EquityRow) => (prior ? r.pv(0) : r.v(0)),
        },
        {
            title: "其他权益工具",
            align: "center" as const,
            children: ["优先股", "永续债", "其他"].map((c, k) => ({
                title: c,
                align: "right" as const,
                className: "tabular-nums",
                render: (_: unknown, r: EquityRow) => (prior ? r.pv(k + 1) : r.v(k + 1)),
            })),
        },
        ...EQ_COLS.slice(4).map((c, k) => ({
            title: c,
            align: "right" as const,
            className: "tabular-nums",
            render: (_: unknown, r: EquityRow) => (prior ? r.pv(k + 4) : r.v(k + 4)),
        })),
    ];
    /** 小企业会计准则列组：只列准则内的四个权益项目与合计。 */
    const smallBusinessYearColumns = (prior: boolean) =>
        SB_EQ_COL_INDEXES.map((c) => ({
            title: EQ_COLS[c],
            align: "right" as const,
            className: "tabular-nums",
            render: (_: unknown, r: EquityRow) => (prior ? r.pv(c) : r.v(c)),
        }));
    return (
        <Page>
            <ToolRow
                left={
                    <>
                        <span className="text-[13px] text-(--muted-foreground)">会计年度：</span>
                        <PeriodStepper {...stepper} />
                        <HelpButton
                            label="报表说明"
                            title="所有者权益变动表说明"
                            items={
                                smallBusiness
                                    ? [
                                          "小企业会计准则不要求编制本表；本页按管理参考口径列示实收资本、资本公积、盈余公积、未分配利润的期初期末及变动。",
                                          "只统计已过账凭证；会计政策变更与差错更正采用未来适用法，不追溯调整。",
                                          "本年增减变动按「净利润 / 直接计入所有者权益的利得和损失 / 所有者投入和减少资本 / 利润分配」分项列示。",
                                      ]
                                    : [
                                          "按年度列示实收资本、资本公积、盈余公积与未分配利润的期初余额、本年增减变动与期末余额。",
                                          "只统计已过账凭证；本年增减变动按净利润、其他综合收益、所有者投入与利润分配分项列示。",
                                          "各权益科目期末之和应与「所有者权益合计」一致，不一致时页面会直接提示差额。",
                                      ]
                            }
                        />
                        {!balanced && !loading && !error && (
                            <span
                                className="text-[13px] text-(--danger)"
                                title={`各权益科目之和与合计行的差额：期初 ${nf(beginGap)}，期末 ${nf(endGap)}`}
                            >
                                报表不平：各权益科目之和与「所有者权益合计」不一致（期初差 {nf(beginGap)}，期末差{" "}
                                {nf(endGap)}），请核查期初余额与凭证。
                            </span>
                        )}
                    </>
                }
                right={
                    <>
                        <WipBtn title="报表公式编辑尚未接入后端，建设中">编辑公式</WipBtn>
                        <ExportBtn onClick={() => void exp.run("equity-change", { year: period.year })}>导出</ExportBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {smallBusiness && (
                <div className="px-4 pb-2 text-[12.5px] text-(--muted-foreground)">
                    小企业会计准则不要求编制所有者权益变动表：本页为管理参考口径，只列实收资本、资本公积、盈余公积、未分配利润四项；会计政策变更与差错更正采用未来适用法，不追溯调整。
                </div>
            )}
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <AntTable<EquityRow>
                    pagination={false}
                    rowKey={(r) => r.label}
                    dataSource={rows}
                    scroll={{ x: "max-content" }}
                    columns={[
                        { title: "项目", dataIndex: "label", align: "left" },
                        {
                            title: "本年金额",
                            align: "center",
                            children: smallBusiness ? smallBusinessYearColumns(false) : equityYearColumns(false),
                        },
                        {
                            title: "上年金额",
                            align: "center",
                            children: smallBusiness ? smallBusinessYearColumns(true) : equityYearColumns(true),
                        },
                    ]}
                />
            </div>
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
        </Page>
    );
}

/* ---------- 纳税统计表 ---------- */

export function TaxReport() {
    const { period, stepper } = useReportPeriod(1);
    const exp = useReportExport();
    const prn = useReportPrint();
    const { data, loading, error, reload } = useReportData(
        period,
        "纳税统计表加载失败",
        (api, accountSetId) => api.accountsetsAccountSetIdReportsTaxGet({ accountSetId, year: period.year, month: period.month }),
    );

    const accounts = data?.rows ?? [];
    /** 税种分组（固定六组、每组「应交 / 已交」两行，共 18 行） */
    // 增值税分组需同时收纳「应交增值税」与「销项税额/进项税额」等 VAT 子科目；
    // 后者名称含「税额」而非「增值税」，按原关键字会漏进「其他税费」。
    const groups: Array<[string, (name: string) => boolean]> = [
        ["（一）增值税：", (n) => n.includes("增值税") || n.includes("销项税额") || n.includes("进项税额")],
        ["（二）所得税：", (n) => n.includes("所得税")],
        ["（三）消费税：", (n) => n.includes("消费税")],
        ["（四）城建税：", (n) => n.includes("城建税") || n.includes("城市维护建设税")],
    ];
    const used = new Set<number>();
    const rows: Row[] = [];
    let seq = 0;
    let totalCur = 0;
    let totalYtd = 0;
    let totalCurPaid = 0;
    let totalYtdPaid = 0;

    // 科目名若已带「应交/已交」前缀（如种子账套的「应交所得税」），需先剥离，避免叠加成「应交应交所得税」。
    const cleanTaxLabel = (s: string) => s.replace(/^(应交|已交)/, "");
    const pushPair = (label: string, amountYtd: number, amountCur: number, paidYtd: number, paidCur: number) => {
        const L = cleanTaxLabel(label);
        seq += 1;
        rows.push(item(`应交${L}`, String(seq), nfz(amountYtd), nfz(amountCur), { indent: true }));
        seq += 1;
        rows.push({ ...item(`已交${L}`, String(seq), nfz(paidYtd), nfz(paidCur), { indent: true }), ytdYoy: "", curYoy: "" });
    };

    for (const [sec, match] of groups) {
        rows.push({ item: sec, seq: "" });
        let amountCur = 0;
        let amountYtd = 0;
        let paidCur = 0;
        let paidYtd = 0;
        for (let i = 0; i < accounts.length; i++) {
            const a = accounts[i]!;
            if (!match(a.name ?? "")) {
                continue;
            }
            used.add(i);
            amountCur += a.currentAmount ?? 0;
            amountYtd += a.yearToDateAmount ?? 0;
            paidCur += a.currentPaidAmount ?? 0;
            paidYtd += a.yearToDatePaidAmount ?? 0;
        }
        // 组名固定为税种（增值税/所得税/消费税/城建税）；组内多个明细科目（销项、进项、已交）只汇总金额，
        // 不能拿最后一个科目名当标签，否则「增值税」会被标成「销项税额」。
        const label = sec.replace(/^（[一二三四五六]）/, "").replace("：", "");
        totalCur += amountCur;
        totalYtd += amountYtd;
        totalCurPaid += paidCur;
        totalYtdPaid += paidYtd;
        pushPair(label, amountYtd, amountCur, paidYtd, paidCur);
    }

    // （五）其他税费：未落入前四组的税种
    rows.push({ item: "（五）其他税费：", seq: "" });
    {
        let amountCur = 0;
        let amountYtd = 0;
        let paidCur = 0;
        let paidYtd = 0;
        for (let i = 0; i < accounts.length; i++) {
            if (used.has(i)) {
                continue;
            }
            const a = accounts[i]!;
            amountCur += a.currentAmount ?? 0;
            amountYtd += a.yearToDateAmount ?? 0;
            paidCur += a.currentPaidAmount ?? 0;
            paidYtd += a.yearToDatePaidAmount ?? 0;
        }
        totalCur += amountCur;
        totalYtd += amountYtd;
        totalCurPaid += paidCur;
        totalYtdPaid += paidYtd;
        pushPair("其他税费", amountYtd, amountCur, paidYtd, paidCur);
    }

    rows.push({ item: "（六）合计：", seq: "" });
    seq += 1;
    rows.push({ ...item("应交税费合计", String(seq), nfz(totalYtd), nfz(totalCur), { indent: true }), ytdYoy: "", curYoy: "" });
    seq += 1;
    rows.push({ ...item("已交税费合计", String(seq), nfz(totalYtdPaid), nfz(totalCurPaid), { indent: true }), ytdYoy: "", curYoy: "" });

    const cols: Col[] = [
        { key: "item", title: "项目" },
        SEQ_COL,
        { key: "ytd", title: "金额", group: "本年累计金额", align: "right", neg: true },
        { key: "ytdYoy", title: "同比变化", group: "本年累计金额", align: "right" },
        { key: "cur", title: "金额", group: "本期金额", align: "right", neg: true },
        { key: "curYoy", title: "同比变化", group: "本期金额", align: "right" },
    ];
    return (
        <Page>
            <ReportTool
                {...stepper}
                right={
                    <>
                        <ExportBtn onClick={() => void exp.run("tax", { year: period.year, month: period.month })}>导出</ExportBtn>
                        <PrintBtn loading={prn.printing} onClick={() => void prn.run("tax", { year: period.year, month: period.month })}>打印</PrintBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <Table cols={cols} rows={rows} zebra={false} />
            </div>
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
        </Page>
    );
}

/* ---------- 财务概要信息 ---------- */

export function FinancialSummary() {
    const { period, stepper } = useReportPeriod(1);
    const exp = useReportExport();
    const prn = useReportPrint();
    const { data, loading, error, reload } = useReportData(
        period,
        "财务概要加载失败",
        (api, accountSetId) =>
            api.accountsetsAccountSetIdReportsFinancialSummaryGet({ accountSetId, year: period.year, month: period.month }),
    );

    const m = new Map<string, FinancialSummaryRowDto>();
    for (const r of data?.rows ?? []) {
        if (r.item) {
            m.set(r.item, r);
        }
    }
    const get = (name: string) => m.get(name);
    const fill = (name: string, seq: string, label?: string): StmtRow => {
        const r = get(name);
        return {
            ...item(label ?? name, seq, nf(r?.yearToDateAmount), nf(r?.currentAmount), { indent: true }),
            ytdYoy: pct(r?.yearToDateYoyPercent),
            curYoy: pct(r?.currentYoyPercent),
            curMom: pct(r?.currentMomPercent),
        };
    };

    const revenueYtd = get("营业收入")?.yearToDateAmount ?? 0;
    const revenueCur = get("营业收入")?.currentAmount ?? 0;
    const netYtd = get("净利润")?.yearToDateAmount ?? 0;
    const netCur = get("净利润")?.currentAmount ?? 0;
    const expenseYtd = ["管理费用", "销售费用", "财务费用"].reduce((s, n) => s + (get(n)?.yearToDateAmount ?? 0), 0);
    const expenseCur = ["管理费用", "销售费用", "财务费用"].reduce((s, n) => s + (get(n)?.currentAmount ?? 0), 0);
    const taxYtd = get("应交税费")?.yearToDateAmount ?? 0;
    const taxCur = get("应交税费")?.currentAmount ?? 0;

    const rows: Row[] = [
        { item: "(一) 盈利状况：", seq: "" },
        fill("营业收入", "1"),
        fill("净利润", "2"),
        { ...item("营业收入净利率", "3", ratioPct(netYtd, revenueYtd), ratioPct(netCur, revenueCur), { indent: true }), ytdYoy: "", curYoy: "", curMom: "" },
        { item: "(二) 三项费用：", seq: "" },
        fill("管理费用", "4"),
        fill("销售费用", "5"),
        fill("财务费用", "6"),
        { ...item("费用比率", "7", ratioPct(expenseYtd, revenueYtd), ratioPct(expenseCur, revenueCur), { indent: true }), ytdYoy: "", curYoy: "", curMom: "" },
        { item: "(三) 应收应付：", seq: "" },
        fill("应收款", "8"),
        fill("应付款", "9"),
        { item: "(四) 资金状况：", seq: "" },
        fill("资金收入", "10"),
        fill("资金支付", "11"),
        fill("资金收支", "12"),
        { item: "(五) 税金状况：", seq: "" },
        fill("应交税费", "13"),
        { ...item("综合税负率", "14", ratioPct(taxYtd, revenueYtd), ratioPct(taxCur, revenueCur), { indent: true }), ytdYoy: "", curYoy: "", curMom: "" },
    ];

    const cols: Col[] = [
        { key: "item", title: "项目" },
        SEQ_COL,
        { key: "ytd", title: "金额", group: "本年累计金额", align: "right", neg: true },
        { key: "ytdYoy", title: "同比变化", group: "本年累计金额", align: "right" },
        { key: "cur", title: "金额", group: "本期金额", align: "right", neg: true },
        { key: "curYoy", title: "同比变化", group: "本期金额", align: "right" },
        { key: "curMom", title: "环比变化", group: "本期金额", align: "right" },
    ];
    return (
        <Page>
            <ReportTool
                {...stepper}
                right={
                    <>
                        <PrintBtn loading={prn.printing} onClick={() => void prn.run("financial-summary", { year: period.year, month: period.month })}>打印</PrintBtn>
                        <ExportBtn onClick={() => void exp.run("financial-summary", { year: period.year, month: period.month })}>导出</ExportBtn>
                        <ReloadButton onClick={reload} />
                    </>
                }
            />
            {loading && <LoadTip />}
            {error && <ErrorTip text={error} />}
            <div className="flex-1 px-4">
                <Table cols={cols} rows={rows} zebra={false} />
            </div>
            {exp.toast && <Toast text={exp.toast} onClose={exp.clearToast} />}
            {prn.toast && <Toast text={prn.toast} onClose={prn.clearToast} />}
        </Page>
    );
}
