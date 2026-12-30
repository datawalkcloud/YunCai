import { StrictMode, useMemo } from 'react'
import { createRoot } from 'react-dom/client'
import { App as AntdApp, ConfigProvider, theme as antdTheme } from 'antd'
import type { ThemeConfig } from 'antd'
import zhCN from 'antd/locale/zh_CN'
import dayjs from 'dayjs'
import 'dayjs/locale/zh-cn'
import './index.css'
import { AuthProvider } from './auth/AuthContext.tsx'
import { ThemeProvider, useTheme } from './components/theme/theme-provider.tsx'
import { ErrorBoundary } from './components/error/ErrorBoundary.tsx'
import { installUnauthorizedFetchGuard } from './lib/api-client.ts'
import router from './router/index.tsx'
import { RouterProvider } from "react-router/dom";

dayjs.locale('zh-cn')

/**
 * antd 主题：明暗、密度、圆角与主题色一律跟随右上角「主题设置」。
 * 明暗配色用 antd 自带的 default / dark 算法，主题色作为唯一的种子色传入；
 * 手写样式侧的同一颗种子在 index.css 里派生成 --brand 系列与 rounded-* 档位，两套口径不会分叉。
 * motion: false 把动效时长统一归零，弹层/折叠/切换都即时呈现，操作反馈更快。
 */
function ThemedRoot() {
  const { resolvedTheme, density, radius, primary, panelStyle } = useTheme()

  // antd 的派生色（colorSplit / colorFill 系列）是从 colorBorderSecondary 等种子**算**出来的，
  // 种子必须是可解析的具体色值——传 var(--border) 会让派生结果算成纯黑，
  // 表现为表格贴底那类「黑边」（tableScrollBg 取的正是 colorSplit）。
  // 因此这里按明暗给镜像的十六进制值，与 index.css 的 --border / --input 保持同一档灰。
  const surface = useMemo(
    () =>
      resolvedTheme === 'dark'
        ? { border: 'rgba(255, 255, 255, 0.16)', borderSecondary: 'rgba(255, 255, 255, 0.12)' }
        : { border: '#dcdfe6', borderSecondary: '#e5e6eb' },
    [resolvedTheme],
  )

  const themeConfig = useMemo<ThemeConfig>(
    () => ({
      algorithm: [
        resolvedTheme === 'dark' ? antdTheme.darkAlgorithm : antdTheme.defaultAlgorithm,
        ...(density === 'compact' ? [antdTheme.compactAlgorithm] : []),
      ],
      token: {
        // 圆角基准 0 为全站直角；主题色同时驱动链接与信息色，避免一个界面里出现两种主色。
        borderRadius: radius,
        colorPrimary: primary,
        colorInfo: primary,
        colorLink: primary,
        colorBorder: surface.border,
        colorBorderSecondary: surface.borderSecondary,
      },
      components: {
        // 面板风格开关：极简无框时卡片描边与头部分隔线全透明（靠背景色差/留白分层）；
        // 经典线框时恢复 1px 描边与头部下划线。antd Card 的外框与头部下划线都由这一个 token 驱动。
        Card: {
          colorBorderSecondary: panelStyle === 'framed' ? surface.borderSecondary : 'transparent',
          borderRadiusLG: radius === 0 ? 0 : Math.min(radius + 4, 12),
        },
        // 表格：表头压成浅灰一条、无分隔竖线，行悬停只染一层极淡的品牌色，正文回到 13px。
        Table: {
          headerBg: 'var(--table-head-bg)',
          headerColor: 'var(--muted-foreground)',
          headerSplitColor: 'transparent',
          borderColor: surface.borderSecondary,
          rowHoverBg: 'var(--brand-soft)',
          // 紧凑密度下再压一档行高：组件 token 会覆盖 compactAlgorithm 的默认缩减，须按 density 显式给值。
          cellPaddingBlock: density === 'compact' ? 9 : 12,
          cellPaddingInline: 14,
          cellPaddingBlockSM: density === 'compact' ? 8 : 10,
          cellPaddingInlineSM: 14,
        },
        // 按钮去掉 antd 默认的投影：控制台里按钮靠描边与色块区分，不靠浮起。
        Button: { primaryShadow: 'none', defaultShadow: 'none', dangerShadow: 'none' },
      },
    }),
    [resolvedTheme, density, radius, primary, panelStyle, surface],
  )

  return (
    /* wave 关掉点击水波纹，避免整站按钮都被一圈扩散动画拖慢手感 */
    <ConfigProvider locale={zhCN} theme={themeConfig} wave={{ disabled: true }}>
      {/* antd 的 message/notification/modal 静态方法需要挂在 App 上下文里 */}
      <AntdApp>
        <AuthProvider>
          {/* 全站最后一道防线：路由树自身出错也不能白屏 */}
          <ErrorBoundary>
            <RouterProvider router={router} />
          </ErrorBoundary>
        </AuthProvider>
      </AntdApp>
    </ConfigProvider>
  )
}

// 裸 fetch（导出/下载/导入）的 401 也走集中处理，页面无需各自关心登录态过期。
installUnauthorizedFetchGuard()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ThemeProvider>
      <ThemedRoot />
    </ThemeProvider>
  </StrictMode>,
)
