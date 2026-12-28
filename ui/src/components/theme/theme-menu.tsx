import {
    PaletteIcon,
    CheckIcon,
    ShrinkHorizontalIcon,
    MoonIcon,
    CardIcon,
    SunnyIcon,
    RefreshIcon,
} from "tdesign-icons-react";
import { Button, ColorPicker, Dropdown, Segmented, Switch, Tooltip } from "antd"

import {
    DEFAULT_PRIMARY,
    NAV_LAYOUTS,
    RADIUS_STEPS,
    useTheme,
    type NavLayout,
    type PanelStyle,
    type Radius,
    type Theme,
} from "./theme-provider"

/** 预设主题色：默认云财蓝，其余按色相均匀排开，供不同业务外壳挑选。 */
const PRIMARY_PRESETS: { color: string; label: string }[] = [
    { color: DEFAULT_PRIMARY, label: "云财蓝" },
    { color: "#1677ff", label: "天蓝" },
    { color: "#0fa3a3", label: "青碧" },
    { color: "#2e9e5b", label: "松绿" },
    { color: "#6d5bd0", label: "紫檀" },
    { color: "#e8801a", label: "橘橙" },
    { color: "#d6407a", label: "玫红" },
    { color: "#3b4148", label: "石墨" },
]

/** 圆角档位名：0 即全站直角，其余为 antd borderRadius 与 rounded-* 的基准值（px）。 */
const RADIUS_LABELS: Record<Radius, string> = { 0: "直角", 4: "小", 8: "中", 12: "大" }

/** 导航布局名。 */
const NAV_LAYOUT_LABELS: Record<NavLayout, string> = { side: "侧边", top: "顶部", mixed: "混合" }

/**
 * 顶栏右上角的主题设置：明暗三选一 + 紧凑密度 + 导航布局 + 圆角档位 + 主题色。
 * 各项都存 localStorage，改动即时生效，无需刷新。
 */
export function ThemeMenu() {
    return (
        <Dropdown trigger={["click"]} placement="bottomRight" popupRender={() => <ThemePanel />}>
            <Tooltip title="主题设置" placement="bottom">
                <Button type="text" icon={<PaletteIcon />}>
                    主题
                </Button>
            </Tooltip>
        </Dropdown>
    )
}

function ThemePanel() {
    const {
        theme,
        setTheme,
        density,
        setDensity,
        radius,
        setRadius,
        primary,
        setPrimary,
        navLayout,
        setNavLayout,
        showTabs,
        setShowTabs,
        panelStyle,
        setPanelStyle,
    } = useTheme()

    return (
        <div className="w-[300px] rounded-xl border border-border bg-popover p-4 shadow-lg">
            <Segmented
                block
                value={theme}
                onChange={(value) => setTheme(value as Theme)}
                options={[
                    { value: "system", label: "系统", icon: <RefreshIcon /> },
                    { value: "light", label: "浅色", icon: <SunnyIcon /> },
                    { value: "dark", label: "暗黑", icon: <MoonIcon /> },
                ]}
            />

            <div className="mt-4 flex items-center justify-between">
                <span className="flex items-center gap-2 text-sm text-muted-foreground">
                    <ShrinkHorizontalIcon />
                    紧凑主题
                </span>
                <Switch
                    checked={density === "compact"}
                    onChange={(checked) => setDensity(checked ? "compact" : "default")}
                />
            </div>

            <div className="mt-3 flex items-center justify-between">
                <span className="flex items-center gap-2 text-sm text-muted-foreground">
                    <CardIcon />
                    多标签Tab页
                </span>
                <Switch checked={showTabs} onChange={setShowTabs} />
            </div>

            <SectionLabel>面板风格</SectionLabel>
            <Segmented
                block
                value={panelStyle}
                onChange={(value) => setPanelStyle(value as PanelStyle)}
                options={[
                    { value: "minimal", label: "极简无框" },
                    { value: "framed", label: "经典线框" },
                ]}
            />

            <SectionLabel>导航布局</SectionLabel>
            <div className="flex gap-1.5">
                {NAV_LAYOUTS.map((layout) => (
                    <LayoutChip
                        key={layout}
                        layout={layout}
                        active={navLayout === layout}
                        onClick={() => setNavLayout(layout)}
                    />
                ))}
            </div>

            <SectionLabel>圆角</SectionLabel>
            <div className="flex gap-1.5">
                {RADIUS_STEPS.map((step) => (
                    <RadiusChip key={step} step={step} active={radius === step} onClick={() => setRadius(step)} />
                ))}
            </div>

            <SectionLabel>主题色</SectionLabel>
            <div className="flex flex-wrap items-center gap-1.5">
                {PRIMARY_PRESETS.map((preset) => (
                    <ColorSwatch
                        key={preset.color}
                        color={preset.color}
                        label={preset.label}
                        active={primary.toLowerCase() === preset.color.toLowerCase()}
                        onClick={() => setPrimary(preset.color)}
                    />
                ))}
                <ColorPicker
                    value={primary}
                    format="hex"
                    disabledAlpha
                    onChangeComplete={(color) => setPrimary(color.toHexString())}
                >
                    <Tooltip title="自定义颜色">
                        <span className="flex size-5 cursor-pointer items-center justify-center rounded-full border border-(--border) text-(--muted-foreground)">
                            <PaletteIcon style={{ fontSize: 12 }} />
                        </span>
                    </Tooltip>
                </ColorPicker>
            </div>
        </div>
    )
}

function SectionLabel({ children }: { children: string }) {
    return <div className="mb-1.5 mt-4 text-sm text-muted-foreground">{children}</div>
}

/** 圆角预览：用一块小方块按档位画出实际圆角，选择时看得见效果。 */
function RadiusChip({ step, active, onClick }: { step: Radius; active: boolean; onClick: () => void }) {
    return (
        <Button
            type="text"
            onClick={onClick}
            title={RADIUS_LABELS[step]}
            className="!flex !h-auto !flex-1 !flex-col !items-center !gap-1 !rounded !border !border-(--border) !px-1 !py-1.5"
            style={active ? { borderColor: "var(--brand)", color: "var(--brand)" } : undefined}
        >
            <span
                className="h-3.5 w-full bg-current opacity-25"
                style={{ borderRadius: `${step}px` }}
                aria-hidden
            />
            <span className="text-[13px] leading-none">{RADIUS_LABELS[step]}</span>
        </Button>
    )
}

/** 导航布局预览：画一个迷你窗口，用品牌色块标出菜单所在位置（侧栏 / 顶栏 / 两者）。 */
function LayoutChip({ layout, active, onClick }: { layout: NavLayout; active: boolean; onClick: () => void }) {
    const bar = active ? "var(--brand)" : "var(--muted-foreground)"
    return (
        <Button
            type="text"
            onClick={onClick}
            title={NAV_LAYOUT_LABELS[layout]}
            aria-pressed={active}
            className="!flex !h-auto !flex-1 !flex-col !items-center !gap-1 !rounded !border !border-(--border) !px-1 !py-1.5"
            style={active ? { borderColor: "var(--brand)", color: "var(--brand)" } : undefined}
        >
            <span
                className="relative h-6 w-full overflow-hidden rounded-sm bg-current opacity-20"
                aria-hidden
            >
                {layout !== "side" && (
                    <span className="absolute inset-x-0 top-0 h-2" style={{ background: bar }} />
                )}
                {layout !== "top" && (
                    <span
                        className="absolute bottom-0 left-0 w-2"
                        style={{ background: bar, top: layout === "mixed" ? "8px" : 0 }}
                    />
                )}
            </span>
            <span className="text-[13px] leading-none">{NAV_LAYOUT_LABELS[layout]}</span>
        </Button>
    )
}

function ColorSwatch({
    color,
    label,
    active,
    onClick,
}: {
    color: string
    label: string
    active: boolean
    onClick: () => void
}) {
    return (
        <Button
            type="text"
            shape="circle"
            title={label}
            aria-label={label}
            aria-pressed={active}
            onClick={onClick}
            className="!size-5 !min-w-0 !p-0 !text-white hover:!text-white"
            style={{ background: color, outline: active ? "2px solid var(--brand)" : "none", outlineOffset: 1 }}
        >
            {active && <CheckIcon style={{ fontSize: 11 }} />}
        </Button>
    )
}
