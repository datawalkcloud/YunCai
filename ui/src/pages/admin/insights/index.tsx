import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Button, Card, Col, Empty, Row, Segmented, Skeleton, Tag } from "antd";
import { RefreshIcon } from "tdesign-icons-react";
import {
    Area,
    AreaChart,
    Bar,
    BarChart,
    CartesianGrid,
    Cell,
    ComposedChart,
    Legend,
    Line,
    Pie,
    PieChart,
    ResponsiveContainer,
    Tooltip,
    XAxis,
    YAxis,
} from "recharts";

import { useAuth } from "@/auth/AuthContext";
import {
    fetchInsightsOverview,
    INSIGHT_RANGES,
    type InsightRange,
    type InsightsOverviewDto,
} from "@/api/insights";

/** 图表用到的、从 .parking-shell 主题令牌解析出的颜色（令牌作用域在容器内，非 :root）。 */
type ChartColors = {
    text: string;
    textMuted: string;
    grid: string;
    surface: string;
    border: string;
    brand: string;
};

const FALLBACK_COLORS: ChartColors = {
    text: "#1d2129",
    textMuted: "#4e5969",
    grid: "#e5e6eb",
    surface: "#ffffff",
    border: "#e5e6eb",
    brand: "#4080ff",
};

/** 主题感知取色：读容器上的 --pk-* 计算值，并在 .dark 切换时重算。 */
function useChartTheme(ref: React.RefObject<HTMLElement | null>): ChartColors {
    const [colors, setColors] = useState<ChartColors>(FALLBACK_COLORS);
    useEffect(() => {
        const compute = () => {
            const el = ref.current;
            if (!el) return;
            const cs = getComputedStyle(el);
            const read = (name: string, fallback: string) => cs.getPropertyValue(name).trim() || fallback;
            setColors({
                text: read("--pk-text", FALLBACK_COLORS.text),
                textMuted: read("--pk-text-2", FALLBACK_COLORS.textMuted),
                grid: read("--pk-border", FALLBACK_COLORS.grid),
                surface: read("--pk-surface", FALLBACK_COLORS.surface),
                border: read("--pk-border", FALLBACK_COLORS.border),
                brand: read("--pk-brand-text", FALLBACK_COLORS.brand),
            });
        };
        compute();
        // 主题切换通常落在 <html>/.dark 的 class 或 data 属性上，监听根节点变化后重算。
        const observer = new MutationObserver(compute);
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ["class", "data-theme"] });
        return () => observer.disconnect();
    }, [ref]);
    return colors;
}

/** MM-dd（yyyy-MM-dd → MM-dd）作为横轴刻度。 */
function mdLabel(day: string): string {
    return day.length >= 10 ? day.slice(5) : day;
}

const SERIES_PALETTE = ["#4080ff", "#00b42a", "#ff7d00", "#722ed1", "#14c9c9", "#f53f3f", "#eb5aa8", "#165dff"];

/** 一张 KPI 卡片。 */
function Kpi({ label, value, sub, tone }: { label: string; value: string | number; sub?: string; tone?: string }) {
    return (
        <Card size="small" className="h-full">
            <div className="text-[13px] text-(--pk-text-2)">{label}</div>
            <div className="mt-1 text-[26px] font-semibold leading-none tabular-nums text-(--pk-text)" style={tone ? { color: tone } : undefined}>
                {value}
            </div>
            {sub && <div className="mt-2 text-[12px] text-(--pk-text-2)">{sub}</div>}
        </Card>
    );
}

/** 带标题的图表卡片外壳。 */
function ChartCard({ title, hint, height = 260, children }: { title: string; hint?: string; height?: number; children: React.ReactNode }) {
    return (
        <Card
            title={<span className="text-[14px] font-semibold text-(--pk-text)">{title}</span>}
            extra={hint ? <span className="text-[12px] text-(--pk-text-2)">{hint}</span> : undefined}
        >
            <div style={{ width: "100%", height }}>{children}</div>
        </Card>
    );
}

/** 管理后台·运营看板：用户增长 / 活跃度 / 账套增长 / 功能热度 / 活跃账套榜。 */
export default function AdminInsightsPage() {
    const { token } = useAuth();
    const containerRef = useRef<HTMLDivElement>(null);
    const colors = useChartTheme(containerRef);

    const [range, setRange] = useState<InsightRange>(7);
    const [data, setData] = useState<InsightsOverviewDto | null>(null);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const load = useCallback(async (force = false) => {
        if (!token) return;
        setLoading(true);
        setError(null);
        try {
            setData(await fetchInsightsOverview(token, range, force));
        } catch (e) {
            setError(e instanceof Error ? e.message : "加载运营数据失败");
        } finally {
            setLoading(false);
        }
    }, [token, range]);

    useEffect(() => {
        void load();
    }, [load]);

    // 横轴统一成 { label, ...值 } 形式，三个趋势图共享。
    const growth = useMemo(
        () => (data?.userGrowth ?? []).map((p, i) => ({ label: mdLabel(p.day), new: p.new, total: p.total, tNew: data?.tenantGrowth[i]?.new ?? 0, tTotal: data?.tenantGrowth[i]?.total ?? 0 })),
        [data],
    );
    const activity = useMemo(() => (data?.userActivity ?? []).map((p) => ({ label: mdLabel(p.day), activeUsers: p.activeUsers, operations: p.operations })), [data]);
    const features = useMemo(
        () => (data?.featureUsage ?? []).map((f, i) => ({ ...f, color: SERIES_PALETTE[i % SERIES_PALETTE.length] })).reverse(),
        [data],
    );
    const voucherVolume = useMemo(() => (data?.voucherVolume ?? []).map((p) => ({ label: mdLabel(p.day), count: p.count })), [data]);
    const retention = useMemo(
        () => (data?.retention ?? []).map((p) => ({ label: mdLabel(p.day), rate: p.rate, registered: p.registered, retained: p.retained })),
        [data],
    );
    const hourHeat = useMemo(() => (data?.activityByHour ?? []).map((p) => ({ label: p.name, value: p.value })), [data]);
    const closing = useMemo(() => {
        const c = data?.closingHealth;
        if (!c) return [];
        return [
            { name: "已达标", value: c.onTrack, color: "#00b42a" },
            { name: "滞后1-3月", value: c.behind1To3, color: "#ff7d00" },
            { name: "滞后>3月", value: c.behindOver3, color: "#f53f3f" },
            { name: "未结账", value: c.neverClosed, color: "#86909c" },
        ].filter((x) => x.value > 0);
    }, [data]);
    const standards = useMemo(() => (data?.composition?.standards ?? []).map((x, i) => ({ ...x, color: SERIES_PALETTE[i % SERIES_PALETTE.length] })), [data]);
    const taxpayerTypes = useMemo(() => (data?.composition?.taxpayerTypes ?? []).map((x, i) => ({ ...x, color: i === 0 ? "#4080ff" : "#14c9c9" })), [data]);
    const regions = useMemo(() => (data?.composition?.regions ?? []).map((x, i) => ({ ...x, color: SERIES_PALETTE[i % SERIES_PALETTE.length] })).reverse(), [data]);

    const s = data?.summary;
    const tooltipStyle = {
        backgroundColor: colors.surface,
        borderColor: colors.border,
        color: colors.text,
    } as const;

    return (
        <div ref={containerRef} className="flex w-full flex-col gap-4">
            {/* 控制条 */}
            <div className="flex flex-wrap items-center justify-between gap-3">
                <Segmented<InsightRange>
                    value={range}
                    onChange={(v) => setRange(v)}
                    options={INSIGHT_RANGES.map((r) => ({ label: `近 ${r} 天`, value: r }))}
                />
                <Button icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />} onClick={() => void load(true)}>
                    刷新
                </Button>
            </div>

            {error && <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} />}

            {!data && loading ? (
                <Skeleton active paragraph={{ rows: 8 }} />
            ) : !data ? (
                <Empty description="暂无数据" />
            ) : (
                <>
                    {/* KPI：用户 */}
                    <Row gutter={[12, 12]}>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label="总用户数" value={s!.totalUsers} /></Col>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label={`近 ${range} 天新增`} value={s!.newUsers} sub={`累计 ${s!.totalUsers}`} tone={colors.brand} /></Col>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label={`近 ${range} 天活跃`} value={s!.activeUsers} sub="登录去重用户" tone="#00b42a" /></Col>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label="沉默用户" value={s!.silentUsers} sub={`近 ${range} 天未登录`} tone="#ff7d00" /></Col>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label="停用账号" value={s!.disabledUsers} /></Col>
                        <Col xs={12} sm={8} md={6} lg={4}><Kpi label="今日活跃" value={s!.activeToday} sub={`7天 ${s!.active7Days} · 30天 ${s!.active30Days}`} /></Col>
                    </Row>

                    {/* KPI：平台 / 账套 */}
                    <Row gutter={[12, 12]}>
                        <Col xs={12} sm={12} md={6}><Kpi label="账套总数" value={s!.totalTenants} /></Col>
                        <Col xs={12} sm={12} md={6}><Kpi label={`近 ${range} 天新建账套`} value={s!.newTenants} tone={colors.brand} /></Col>
                        <Col xs={12} sm={12} md={6}><Kpi label="成员总数" value={s!.totalMembers} /></Col>
                        <Col xs={12} sm={12} md={6}><Kpi label="平均每账套成员" value={s!.avgMembersPerTenant} /></Col>
                    </Row>

                    {/* 运营质量：激活漏斗 + 工单 + 税局 + 粘性 */}
                    <Row gutter={[12, 12]}>
                        <Col xs={24} lg={12}>
                            <Card title={<span className="text-[14px] font-semibold text-(--pk-text)">激活漏斗（注册 → 建账 → 记账）</span>}>
                                <div className="flex flex-col gap-2">
                                    {[
                                        { label: "注册用户", value: data.activationFunnel.registered, rate: 100, color: "#4080ff" },
                                        { label: "已建账套", value: data.activationFunnel.createdTenant, rate: data.activationFunnel.tenantRate, color: "#722ed1" },
                                        { label: "已录凭证", value: data.activationFunnel.bookedVoucher, rate: data.activationFunnel.bookedRate, color: "#00b42a" },
                                    ].map((f) => (
                                        <div key={f.label} className="flex items-center gap-3">
                                            <span className="w-20 shrink-0 text-[13px] text-(--pk-text)">{f.label}</span>
                                            <div className="h-6 flex-1 overflow-hidden rounded bg-(--pk-gray-bg)">
                                                <div className="flex h-full items-center rounded px-2 text-[12px] font-medium text-white" style={{ width: `${Math.max(f.rate, 6)}%`, background: f.color, minWidth: 44 }}>
                                                    {f.value}
                                                </div>
                                            </div>
                                            <span className="w-16 shrink-0 text-right text-[12px] tabular-nums text-(--pk-text-2)">{f.rate}%</span>
                                        </div>
                                    ))}
                                </div>
                            </Card>
                        </Col>
                        <Col xs={24} sm={12} lg={6}>
                            <Card title={<span className="text-[14px] font-semibold text-(--pk-text)">客服工单</span>} className="h-full">
                                <div className="flex flex-col gap-3 pt-1">
                                    <div className="flex items-baseline justify-between"><span className="text-[13px] text-(--pk-text-2)">近 {range} 天新增</span><span className="text-xl font-semibold tabular-nums text-(--pk-text)">{data.support.newInRange}</span></div>
                                    <div className="flex items-baseline justify-between"><span className="text-[13px] text-(--pk-text-2)">待处理</span><span className="text-xl font-semibold tabular-nums text-(--pk-text)" style={{ color: data.support.pending > 0 ? "#ff7d00" : undefined }}>{data.support.pending}</span></div>
                                    <div className="flex items-baseline justify-between"><span className="text-[13px] text-(--pk-text-2)">累计</span><span className="text-xl font-semibold tabular-nums text-(--pk-text)">{data.support.total}</span></div>
                                </div>
                            </Card>
                        </Col>
                        <Col xs={24} sm={12} lg={6}>
                            <Card title={<span className="text-[14px] font-semibold text-(--pk-text)">税局助手 & 粘性</span>} className="h-full">
                                <div className="flex flex-col gap-3 pt-1">
                                    <div className="flex items-baseline justify-between"><span className="text-[13px] text-(--pk-text-2)">用过税局助手</span><span className="text-xl font-semibold tabular-nums text-(--pk-text)">{data.taxUsage.activeTenants}<span className="ml-1 text-[12px] font-normal text-(--pk-text-2)">账套 · {data.taxUsage.rate}%</span></span></div>
                                    <div className="flex items-baseline justify-between"><span className="text-[13px] text-(--pk-text-2)">DAU/MAU 粘性</span><span className="text-xl font-semibold tabular-nums text-(--pk-text)">{s!.stickinessDauMau}%</span></div>
                                </div>
                            </Card>
                        </Col>
                    </Row>

                    {/* 趋势图 */}
                    <Row gutter={[12, 12]}>
                        <Col xs={24} lg={12}>
                            <ChartCard title="用户增长" hint="柱=每日新增 · 线=累计用户">
                                <ResponsiveContainer width="100%" height="100%">
                                    <ComposedChart data={growth} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Legend wrapperStyle={{ fontSize: 12 }} />
                                        <Bar dataKey="new" name="新增" fill={colors.brand} radius={[3, 3, 0, 0]} barSize={18} />
                                        <Line type="monotone" dataKey="total" name="累计" stroke="#00b42a" strokeWidth={2} dot={false} />
                                    </ComposedChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="用户活跃度" hint="面积=活跃用户(登录口径) · 柱=操作次数">
                                <ResponsiveContainer width="100%" height="100%">
                                    <ComposedChart data={activity} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <defs>
                                            <linearGradient id="gActive" x1="0" y1="0" x2="0" y2="1">
                                                <stop offset="5%" stopColor={colors.brand} stopOpacity={0.35} />
                                                <stop offset="95%" stopColor={colors.brand} stopOpacity={0.02} />
                                            </linearGradient>
                                        </defs>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Legend wrapperStyle={{ fontSize: 12 }} />
                                        <Area type="monotone" dataKey="activeUsers" name="活跃用户" stroke={colors.brand} strokeWidth={2} fill="url(#gActive)" />
                                        <Bar dataKey="operations" name="操作次数" fill="#ff7d00" radius={[3, 3, 0, 0]} barSize={16} />
                                    </ComposedChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="账套（租户）增长" hint="柱=每日新建 · 线=累计账套">
                                <ResponsiveContainer width="100%" height="100%">
                                    <ComposedChart data={growth} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Legend wrapperStyle={{ fontSize: 12 }} />
                                        <Bar dataKey="tNew" name="新建账套" fill="#722ed1" radius={[3, 3, 0, 0]} barSize={18} />
                                        <Line type="monotone" dataKey="tTotal" name="累计账套" stroke="#14c9c9" strokeWidth={2} dot={false} />
                                    </ComposedChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="功能使用热度" hint={`近 ${range} 天各模块操作次数 Top`}>
                                {features.length === 0 ? (
                                    <div className="flex h-full items-center justify-center text-[13px] text-(--pk-text-2)">该时间段暂无操作记录</div>
                                ) : (
                                    <ResponsiveContainer width="100%" height="100%">
                                        <BarChart data={features} layout="vertical" margin={{ top: 4, right: 16, left: 24, bottom: 0 }}>
                                            <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} horizontal={false} />
                                            <XAxis type="number" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} allowDecimals={false} />
                                            <YAxis type="category" dataKey="module" width={72} tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} />
                                            <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} cursor={{ fill: colors.grid, opacity: 0.3 }} />
                                            <Bar dataKey="operations" name="操作" radius={[0, 3, 3, 0]} barSize={16}>
                                                {features.map((f) => (
                                                    <Cell key={f.module} fill={f.color} />
                                                ))}
                                            </Bar>
                                        </BarChart>
                                    </ResponsiveContainer>
                                )}
                            </ChartCard>
                        </Col>
                    </Row>

                    {/* 留存 / 凭证量 / 结账健康度 */}
                    <Row gutter={[12, 12]}>
                        <Col xs={24} lg={12}>
                            <ChartCard title="7 日留存率" hint={`按注册日 cohort · 留存=注册后 7 天内有登录`}>
                                <ResponsiveContainer width="100%" height="100%">
                                    <ComposedChart data={retention} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} unit="%" />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Line type="monotone" dataKey="rate" name="留存率" stroke="#00b42a" strokeWidth={2} dot={{ r: 3 }} />
                                    </ComposedChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="每日凭证录入量" hint={`近 ${range} 天 · 按凭证业务日期`}>
                                <ResponsiveContainer width="100%" height="100%">
                                    <AreaChart data={voucherVolume} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <defs>
                                            <linearGradient id="gVoucher" x1="0" y1="0" x2="0" y2="1">
                                                <stop offset="5%" stopColor="#722ed1" stopOpacity={0.35} />
                                                <stop offset="95%" stopColor="#722ed1" stopOpacity={0.02} />
                                            </linearGradient>
                                        </defs>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Area type="monotone" dataKey="count" name="凭证数" stroke="#722ed1" strokeWidth={2} fill="url(#gVoucher)" />
                                    </AreaChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="账套结账健康度" hint={`达标基准：上一自然月（${range} 天窗口）`}>
                                {closing.length === 0 ? (
                                    <div className="flex h-full items-center justify-center text-[13px] text-(--pk-text-2)">暂无账套</div>
                                ) : (
                                    <ResponsiveContainer width="100%" height="100%">
                                        <PieChart>
                                            <Pie data={closing} dataKey="value" nameKey="name" cx="50%" cy="50%" innerRadius={48} outerRadius={82} paddingAngle={2} label={(e) => `${e.value}`}>
                                                {closing.map((c) => (
                                                    <Cell key={c.name} fill={c.color} />
                                                ))}
                                            </Pie>
                                            <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                            <Legend wrapperStyle={{ fontSize: 12 }} />
                                        </PieChart>
                                    </ResponsiveContainer>
                                )}
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="客户结构 · 会计准则" hint="账套按准则占比">
                                {standards.length === 0 ? (
                                    <div className="flex h-full items-center justify-center text-[13px] text-(--pk-text-2)">暂无账套</div>
                                ) : (
                                    <ResponsiveContainer width="100%" height="100%">
                                        <BarChart data={standards} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                            <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                            <XAxis dataKey="name" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} interval={0} />
                                            <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                            <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} cursor={{ fill: colors.grid, opacity: 0.3 }} />
                                            <Bar dataKey="value" name="账套数" radius={[3, 3, 0, 0]} barSize={40}>
                                                {standards.map((x) => (
                                                    <Cell key={x.name} fill={x.color} />
                                                ))}
                                            </Bar>
                                        </BarChart>
                                    </ResponsiveContainer>
                                )}
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="纳税人类型分布" hint="账套按纳税人性质">
                                {taxpayerTypes.length === 0 ? (
                                    <div className="flex h-full items-center justify-center text-[13px] text-(--pk-text-2)">暂无账套</div>
                                ) : (
                                    <ResponsiveContainer width="100%" height="100%">
                                        <PieChart>
                                            <Pie data={taxpayerTypes} dataKey="value" nameKey="name" cx="50%" cy="50%" outerRadius={82} label={(e) => `${e.name} ${e.value}`}>
                                                {taxpayerTypes.map((x) => (
                                                    <Cell key={x.name} fill={x.color} />
                                                ))}
                                            </Pie>
                                            <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        </PieChart>
                                    </ResponsiveContainer>
                                )}
                            </ChartCard>
                        </Col>
                        <Col xs={24} lg={12}>
                            <ChartCard title="报税地区分布" hint="账套按税局省份 Top">
                                {regions.length === 0 ? (
                                    <div className="flex h-full items-center justify-center text-[13px] text-(--pk-text-2)">暂无地区数据</div>
                                ) : (
                                    <ResponsiveContainer width="100%" height="100%">
                                        <BarChart data={regions} layout="vertical" margin={{ top: 4, right: 16, left: 24, bottom: 0 }}>
                                            <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} horizontal={false} />
                                            <XAxis type="number" tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} allowDecimals={false} />
                                            <YAxis type="category" dataKey="name" width={72} tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} />
                                            <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} cursor={{ fill: colors.grid, opacity: 0.3 }} />
                                            <Bar dataKey="value" name="账套数" radius={[0, 3, 3, 0]} barSize={16}>
                                                {regions.map((x) => (
                                                    <Cell key={x.name} fill={x.color} />
                                                ))}
                                            </Bar>
                                        </BarChart>
                                    </ResponsiveContainer>
                                )}
                            </ChartCard>
                        </Col>
                        <Col xs={24}>
                            <ChartCard title="活跃时段分布" hint={`近 ${range} 天登录按小时（东八区）`} height={200}>
                                <ResponsiveContainer width="100%" height="100%">
                                    <BarChart data={hourHeat} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
                                        <CartesianGrid strokeDasharray="3 3" stroke={colors.grid} vertical={false} />
                                        <XAxis dataKey="label" tick={{ fontSize: 11, fill: colors.textMuted }} tickLine={false} axisLine={{ stroke: colors.grid }} interval={1} />
                                        <YAxis tick={{ fontSize: 12, fill: colors.textMuted }} tickLine={false} axisLine={false} allowDecimals={false} />
                                        <Tooltip contentStyle={tooltipStyle} labelStyle={{ color: colors.text }} />
                                        <Bar dataKey="value" name="操作次数" fill={colors.brand} radius={[3, 3, 0, 0]} />
                                    </BarChart>
                                </ResponsiveContainer>
                            </ChartCard>
                        </Col>
                    </Row>

                    {/* 活跃账套榜 */}
                    <Card title={<span className="text-[14px] font-semibold text-(--pk-text)">活跃账套 Top {data.topTenants.length}</span>}>
                        {data.topTenants.length === 0 ? (
                            <Empty description="该时间段暂无账套操作" />
                        ) : (
                            <div className="flex flex-col gap-2">
                                {data.topTenants.map((t, i) => {
                                    const max = data.topTenants[0].operations || 1;
                                    return (
                                        <div key={t.id} className="flex items-center gap-3">
                                            <Tag className="m-0 shrink-0" style={{ minWidth: 28, textAlign: "center" }}>{i + 1}</Tag>
                                            <span className="w-40 shrink-0 truncate text-[13px] text-(--pk-text)" title={t.name}>{t.name}</span>
                                            <div className="h-2 flex-1 overflow-hidden rounded-full bg-(--pk-gray-bg)">
                                                <div className="h-full rounded-full" style={{ width: `${Math.round((t.operations / max) * 100)}%`, background: SERIES_PALETTE[i % SERIES_PALETTE.length] }} />
                                            </div>
                                            <span className="w-24 shrink-0 text-right text-[12px] tabular-nums text-(--pk-text-2)">{t.operations} 次 · {t.members} 人</span>
                                        </div>
                                    );
                                })}
                            </div>
                        )}
                    </Card>
                </>
            )}
        </div>
    );
}
