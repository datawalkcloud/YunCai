/**
 * 一键更新源（/downloads/tax-updater）的静态清单读取与当前系统识别。
 *
 * 清单 installers.json 由插件仓库 updater/package.mjs 产出，随站点静态资源发布；
 * 文件缺失或格式不符时返回空列表，由调用方决定是否展示下载入口（不提供假链接）。
 */
export type ManagedInstallerOs = "windows" | "macos" | "linux";

export interface ManagedInstaller {
    file: string;
    os: ManagedInstallerOs;
    arch: "x64" | "arm64";
    label: string;
    url: string;
}

const INSTALLERS_MANIFEST = "/downloads/tax-updater/installers.json";
const INSTALLER_NAME_RE = /^yuncai-setup-(windows|macos|linux)-(x64|arm64)\.zip$/;
const OS_LABEL: Record<ManagedInstallerOs, string> = { windows: "Windows", macos: "macOS", linux: "Linux" };
const OS_ORDER: Record<ManagedInstallerOs, number> = { windows: 0, macos: 1, linux: 2 };

/** 按 UA 识别当前操作系统；识别不到返回 null。 */
export function detectInstallerOs(userAgent: string = typeof navigator !== "undefined" ? navigator.userAgent : ""): ManagedInstallerOs | null {
    if (!userAgent) return null;
    if (/Windows/i.test(userAgent)) return "windows";
    if (/Macintosh|Mac OS X/i.test(userAgent)) return "macos";
    if (/Linux/i.test(userAgent) && !/Android/i.test(userAgent)) return "linux";
    return null;
}

/** 下载地址统一由清单文件名派生，过滤路径分隔符。 */
export function installerUrl(fileName: string): string {
    const base = fileName.split(/[\\/]/).pop() ?? fileName;
    return `/downloads/tax-updater/${encodeURIComponent(base)}`;
}

/** 读取一键更新安装包清单，当前系统排在前面，其余按 Windows → macOS → Linux。 */
export async function fetchManagedInstallers(): Promise<ManagedInstaller[]> {
    const resp = await fetch(INSTALLERS_MANIFEST);
    if (!resp.ok) return [];
    const data = (await resp.json()) as { files?: unknown };
    if (!Array.isArray(data.files)) return [];
    const list: ManagedInstaller[] = [];
    for (const raw of data.files) {
        if (typeof raw !== "string") continue;
        const m = raw.match(INSTALLER_NAME_RE);
        if (!m) continue;
        const os = m[1] as ManagedInstallerOs;
        const arch = m[2] as "x64" | "arm64";
        list.push({ file: raw, os, arch, label: `${OS_LABEL[os]} ${arch}`, url: installerUrl(raw) });
    }
    const current = detectInstallerOs();
    return list.sort((a, b) => {
        const ac = a.os === current ? 0 : 1;
        const bc = b.os === current ? 0 : 1;
        return ac - bc || OS_ORDER[a.os] - OS_ORDER[b.os] || a.arch.localeCompare(b.arch);
    });
}
