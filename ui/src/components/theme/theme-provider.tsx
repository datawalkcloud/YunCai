import { createContext, useContext, useEffect, useState, type ReactNode } from "react"

/** light / dark 为固定主题，system 跟随操作系统偏好。 */
export type Theme = "light" | "dark" | "system"

/** default 为 antd 标准密度，compact 启用 antd 紧凑算法。 */
export type Density = "default" | "compact"

/**
 * 导航布局：
 * - side  侧边导航：全部菜单收在左侧栏（分类作为分组标题），顶栏不放分类标签。
 * - top   顶部导航：分类与分组都排在顶栏，无左侧栏。
 * - mixed 混合导航（默认）：分类在顶栏、分组的二级菜单在左侧栏。
 */
export const NAV_LAYOUTS = ["side", "top", "mixed"] as const
export type NavLayout = (typeof NAV_LAYOUTS)[number]
export const DEFAULT_NAV_LAYOUT: NavLayout = "mixed"

/** 圆角档位（px）：0 为全站直角，其余同时是 antd borderRadius 与 CSS --radius 的基准值。 */
export const RADIUS_STEPS = [0, 4, 8, 12] as const
export type Radius = (typeof RADIUS_STEPS)[number]

/**
 * 面板风格开关：
 * - minimal 极简无框（默认）：卡片/内容区去描边，靠背景色差与留白分层（去线留白）。
 * - framed  经典线框：卡片与头部恢复 1px 描边，侧栏/标题带/页签条恢复分隔线。
 * 落到 <html> 的 `panel-framed` class，main.tsx 的 Card token 与 index.css 的分隔线都据此切换。
 */
export const PANEL_STYLES = ["minimal", "framed"] as const
export type PanelStyle = (typeof PANEL_STYLES)[number]
export const DEFAULT_PANEL_STYLE: PanelStyle = "minimal"

/** 主题色种子（十六进制）：预设之外的颜色由取色器给出。 */
export const DEFAULT_PRIMARY = "#0064ff"
const HEX_COLOR = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/

interface ThemeContextValue {
  /** 用户选择的主题（可能为 system）。 */
  theme: Theme
  /** 实际生效的主题，始终为 light 或 dark。 */
  resolvedTheme: "light" | "dark"
  setTheme: (theme: Theme) => void
  /** 在 light / dark 之间切换（基于当前生效主题）。 */
  toggleTheme: () => void
  /** 用户选择的密度。 */
  density: Density
  setDensity: (density: Density) => void
  /** 圆角档位，落到 antd token 与 --radius 两处。 */
  radius: Radius
  setRadius: (radius: Radius) => void
  /** 主题色，落到 antd colorPrimary 与 --seed-primary。 */
  primary: string
  setPrimary: (primary: string) => void
  /** 导航布局（侧边 / 顶部 / 混合），驱动工作区外壳的排布。 */
  navLayout: NavLayout
  setNavLayout: (layout: NavLayout) => void
  /** 是否显示顶部多标签页签条（RouteTabs）。 */
  showTabs: boolean
  setShowTabs: (show: boolean) => void
  /** 面板风格：极简无框 / 经典线框。 */
  panelStyle: PanelStyle
  setPanelStyle: (style: PanelStyle) => void
}

const THEME_KEY = "yuncai.theme"
const DENSITY_KEY = "yuncai.density"
const RADIUS_KEY = "yuncai.radius"
const PRIMARY_KEY = "yuncai.primary"
const NAV_LAYOUT_KEY = "yuncai.navLayout"
const SHOW_TABS_KEY = "yuncai.showTabs"
const PANEL_STYLE_KEY = "yuncai.panelStyle"
const DARK_QUERY = "(prefers-color-scheme: dark)"

const ThemeContext = createContext<ThemeContextValue | null>(null)

function getSystemTheme(): "light" | "dark" {
  return window.matchMedia(DARK_QUERY).matches ? "dark" : "light"
}

function readStored<T extends string>(key: string, allowed: readonly T[], fallback: T): T {
  try {
    const stored = localStorage.getItem(key)
    if (stored && (allowed as readonly string[]).includes(stored)) return stored as T
  } catch {
    // 忽略无法访问 localStorage 的情况
  }
  return fallback
}

function writeStored(key: string, value: string) {
  try {
    localStorage.setItem(key, value)
  } catch {
    // 忽略无法写入 localStorage 的情况
  }
}

/** 只接受十六进制颜色，避免存储里写进任意 CSS 值。 */
function readStoredPrimary(key: string, fallback: string): string {
  try {
    const stored = localStorage.getItem(key)
    if (stored && HEX_COLOR.test(stored)) return stored
  } catch {
    // 忽略无法访问 localStorage 的情况
  }
  return fallback
}

/** 圆角以字符串存储，读回时校验在档位表内。 */
function readStoredRadius(fallback: Radius): Radius {
  const stored = readStored(RADIUS_KEY, RADIUS_STEPS.map(String), String(fallback))
  return Number(stored) as Radius
}

/** 布尔开关以 "1"/"0" 存储，缺省时取传入默认值。 */
function readStoredBool(key: string, fallback: boolean): boolean {
  try {
    const stored = localStorage.getItem(key)
    if (stored === "1") return true
    if (stored === "0") return false
  } catch {
    // 忽略无法访问 localStorage 的情况
  }
  return fallback
}

/** 把主题落到 <html>：dark class 驱动 Tailwind/手写样式，color-scheme 让滚动条与原生控件一起变暗。 */
function applyTheme(theme: Theme): "light" | "dark" {
  const resolved = theme === "system" ? getSystemTheme() : theme
  document.documentElement.classList.toggle("dark", resolved === "dark")
  document.documentElement.style.colorScheme = resolved
  return resolved
}

/** 把面板风格落到 <html>：framed 时挂 `panel-framed` class，CSS 里的卡片描边与壳层分隔线随之出现。 */
function applyPanelStyle(style: PanelStyle) {
  document.documentElement.classList.toggle("panel-framed", style === "framed")
}

/** 把圆角与主题色落到 <html> 的 CSS 变量：index.css 的 rounded-* 档位与品牌派生色都由这两个变量算出。 */
function applyTokens(radius: Radius, primary: string) {
  document.documentElement.style.setProperty("--seed-radius", `${radius}px`)
  document.documentElement.style.setProperty("--seed-primary", primary)
}

export function ThemeProvider({
  children,
  defaultTheme = "light",
  defaultDensity = "default",
  defaultRadius = 4,
  defaultPrimary = DEFAULT_PRIMARY,
  defaultNavLayout = DEFAULT_NAV_LAYOUT,
  // 默认不展示顶部的多标签页签条：控制台的主线只留「侧栏 + 标题带」，
  // 需要的人可在「主题设置」里各自打开（打开后写 localStorage，下次仍按用户选择）。
  defaultShowTabs = false,
  // 面板风格默认极简无框（去线留白）；切到「经典线框」后写 localStorage，下次仍按用户选择。
  defaultPanelStyle = DEFAULT_PANEL_STYLE,
}: {
  children: ReactNode
  defaultTheme?: Theme
  defaultDensity?: Density
  defaultRadius?: Radius
  defaultPrimary?: string
  defaultNavLayout?: NavLayout
  defaultShowTabs?: boolean
  defaultPanelStyle?: PanelStyle
}) {
  const [theme, setThemeState] = useState<Theme>(() =>
    readStored(THEME_KEY, ["light", "dark", "system"] as const, defaultTheme),
  )
  const [density, setDensityState] = useState<Density>(() =>
    readStored(DENSITY_KEY, ["default", "compact"] as const, defaultDensity),
  )
  // 首次渲染就把 class 打上，避免刷新时先闪一帧浅色。
  const [resolvedTheme, setResolvedTheme] = useState<"light" | "dark">(() =>
    applyTheme(readStored(THEME_KEY, ["light", "dark", "system"] as const, defaultTheme)),
  )
  // 圆角与主题色同样落到 <html> 的 CSS 变量上；首帧的取值由 index.html 的防闪烁脚本抢先写好。
  const [radius, setRadiusState] = useState<Radius>(() => readStoredRadius(defaultRadius))
  const [primary, setPrimaryState] = useState<string>(() => readStoredPrimary(PRIMARY_KEY, defaultPrimary))
  const [navLayout, setNavLayoutState] = useState<NavLayout>(() =>
    readStored(NAV_LAYOUT_KEY, NAV_LAYOUTS, defaultNavLayout),
  )
  const [showTabs, setShowTabsState] = useState<boolean>(() => readStoredBool(SHOW_TABS_KEY, defaultShowTabs))
  // 面板风格：首帧就把 class 打上，避免描边/分隔线闪一帧。
  const [panelStyle, setPanelStyleState] = useState<PanelStyle>(() => {
    const stored = readStored(PANEL_STYLE_KEY, PANEL_STYLES, defaultPanelStyle)
    applyPanelStyle(stored)
    return stored
  })

  // 主题变化时更新 <html> 的 class。
  useEffect(() => {
    setResolvedTheme(applyTheme(theme))
  }, [theme])

  // 圆角 / 主题色变化时更新 <html> 上的 CSS 变量。
  useEffect(() => {
    applyTokens(radius, primary)
  }, [radius, primary])

  // 仅在 system 模式下跟随系统偏好变化。
  useEffect(() => {
    if (theme !== "system") return
    const mql = window.matchMedia(DARK_QUERY)
    const handler = () => setResolvedTheme(applyTheme("system"))
    mql.addEventListener("change", handler)
    return () => mql.removeEventListener("change", handler)
  }, [theme])

  const setTheme = (next: Theme) => {
    writeStored(THEME_KEY, next)
    setThemeState(next)
  }

  const setDensity = (next: Density) => {
    writeStored(DENSITY_KEY, next)
    setDensityState(next)
  }

  const setRadius = (next: Radius) => {
    writeStored(RADIUS_KEY, String(next))
    setRadiusState(next)
  }

  const setPrimary = (next: string) => {
    if (!HEX_COLOR.test(next)) return
    writeStored(PRIMARY_KEY, next)
    setPrimaryState(next)
  }

  const setNavLayout = (next: NavLayout) => {
    writeStored(NAV_LAYOUT_KEY, next)
    setNavLayoutState(next)
  }

  const setShowTabs = (next: boolean) => {
    writeStored(SHOW_TABS_KEY, next ? "1" : "0")
    setShowTabsState(next)
  }

  const setPanelStyle = (next: PanelStyle) => {
    writeStored(PANEL_STYLE_KEY, next)
    applyPanelStyle(next)
    setPanelStyleState(next)
  }

  const toggleTheme = () => {
    setTheme(resolvedTheme === "dark" ? "light" : "dark")
  }

  return (
    <ThemeContext
      value={{
        theme,
        resolvedTheme,
        setTheme,
        toggleTheme,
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
      }}
    >
      {children}
    </ThemeContext>
  )
}

export function useTheme(): ThemeContextValue {
  const ctx = useContext(ThemeContext)
  if (!ctx) {
    throw new Error("useTheme 必须在 ThemeProvider 内使用")
  }
  return ctx
}
