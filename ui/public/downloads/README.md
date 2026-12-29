# 站内下载文件（ui/public/downloads）

这里放需要由站点直接对外分发的大文件；前端构建时由 Vite 原样拷进 `dist/downloads/`，nginx 作为静态资源托管。

## 当前文件

| 文件 | 用途 | 来源 |
| --- | --- | --- |
| `yuncai-tax-extension-1.1.0.zip` | 云财报税助手（浏览器扩展）离线安装包，压缩包名带版本号；前端页面按 `/downloads/yuncai-tax-extension-1.1.0.zip` 引用 | Edge 生产包，由插件仓库本地打包后提交入仓库 |
| `tax-updater/` | 一键更新源：`latest.json`、`extension-<版本>.zip`、`installers.json`、`yuncai-setup-<系统>-<架构>.zip`，下载页的「云财插件更新」卡片读取 | 插件仓库 `updater/` 产出（`release.mjs` → `package.mjs` → `publish.mjs`），详见 `docs/插件一键更新.md` |

## 为什么是「本地打包后上传仓库」

- 插件源码不对外公开，仓库也不在 CI 里重新构建插件；离线包是在开发机本地执行打包后，把产物 zip 直接提交到本目录随站点发布。
- 插件**未做防破解 / 混淆加固**：解压后即可查看编译后的脚本逻辑，分发包不能当作保密手段。包内不要放任何密钥、凭据或开发环境配置（打包脚本自检会拦截 localhost / 源码目录 / sourcemap）。

## 更新方式

```bash
cd src/YunCaiTaxExtension
npm run package -- --store=edge
```

打包自检通过后，`scripts/package.mjs` 会把新包复制成本目录的 `yuncai-tax-extension-<版本>.zip`（带版本号，与 `release/` 里的上传包同名）。
每版只保留当前版本的 zip；随后把 `ui/src/lib/tax-extension-download.ts` 的 `OFFLINE_PACKAGE_VERSION` 改成同一版本，
下载地址（`OFFLINE_PACKAGE_URL`）与用户保存的下载文件名（`OFFLINE_PACKAGE_FILENAME`）都由它派生。
