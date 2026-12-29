// 仅向独立安装渠道的固定 ID 发送更新请求，不使用网页广播的扩展 ID。
const managedId = "bhojnfnnlgjnhmlimincfceimfkifkeg";

type Result = { version: string; latest: string; available: boolean; browserManaged?: boolean };
type Runtime = {
    lastError?: unknown;
    sendMessage(id: string, data: object, reply: (result?: Partial<Result> & { ok?: boolean; error?: string }) => void): void;
};

export function managedRequest(action: "check" | "status" | "update", target?: string): Promise<Result> {
    return new Promise((resolve, reject) => {
        const runtime = (globalThis as { chrome?: { runtime?: Runtime } }).chrome?.runtime;
        if (!runtime?.sendMessage) return reject(new Error("未检测到一键更新版插件"));
        const timer = window.setTimeout(() => reject(new Error("连接更新助手超时")), action === "status" ? 1500 : 60000);
        try {
            runtime.sendMessage(managedId, { type: "YUNCAI_MANAGED_UPDATE", action, target }, (r) => {
                window.clearTimeout(timer);
                if (runtime.lastError || !r?.ok || !r.version || !r.latest) {
                    reject(new Error(r?.error || "未检测到一键更新版插件"));
                } else {
                    resolve({ version: r.version, latest: r.latest, available: !!r.available, browserManaged: !!r.browserManaged });
                }
            });
        } catch {
            window.clearTimeout(timer);
            reject(new Error("无法连接一键更新版插件"));
        }
    });
}
