/**
 * 单据附件面板：列出已上传附件，支持上传 / 预览 / 下载 / 删除。
 * 发票与无票单据共用，只靠 baseUrl 区分归属端点：
 *   发票  /api/accountsets/{ac}/invoices/{id}
 *   无票  /api/accountsets/{ac}/uninvoiced/{id}
 * 后端四端点（GET/POST .../attachments、GET .../file、DELETE .../{attachmentId}）对所有来源通用，
 * 因此单据无论手工录入、Excel 导入还是税局取票，建好之后都能在此查看与补传附件。
 */
import { useCallback, useEffect, useRef, useState } from "react";

import { apiErrorMessage } from "@/lib/api-client";
import { Btn, HintBox, LinkAction } from "./ui";

/** 附件展示信息（与后端 InvoiceAttachmentDto / UninvoicedAttachmentDto 对齐）。 */
export type DocAttachment = {
    id?: string;
    fileName?: string;
    contentType?: string;
    sizeBytes?: number;
    uploadedAt?: string;
};

/** 单文件上限 20 MB，与后端 AttachmentService.MaxAttachmentBytes 一致。 */
const MAX_FILE_BYTES = 20 * 1024 * 1024;

const fmtSize = (bytes?: number): string => {
    const b = bytes ?? 0;
    if (b >= 1024 * 1024) return `${(b / 1024 / 1024).toFixed(1)} MB`;
    if (b >= 1024) return `${(b / 1024).toFixed(1)} KB`;
    return `${b} B`;
};

const fmtTime = (v?: string): string => {
    if (!v) return "";
    const d = new Date(v);
    return Number.isNaN(d.getTime()) ? "" : d.toLocaleString("zh-CN", { hour12: false });
};

export type AttachmentPanelProps = {
    /** 附件归属单据的资源根地址（不含 /attachments），例：`/api/accountsets/1/invoices/2`。 */
    baseUrl: string;
    token?: string | null;
    /** 无写权限或详情只读时禁用上传 / 删除，仅保留预览下载。 */
    readonly?: boolean;
    /** 上传 / 删除成功后回调，供上层刷新列表（如刷新附件数）。 */
    onChanged?: () => void;
};

export function AttachmentPanel({ baseUrl, token, readonly = false, onChanged }: AttachmentPanelProps) {
    const [items, setItems] = useState<DocAttachment[]>([]);
    const [loading, setLoading] = useState(false);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [hint, setHint] = useState<{ text: string; type: "success" | "error" | "warning" } | null>(null);
    const fileRef = useRef<HTMLInputElement>(null);

    const load = useCallback(async () => {
        if (!token || !baseUrl) return;
        setLoading(true);
        try {
            const res = await fetch(`${baseUrl}/attachments`, { headers: { Authorization: `Bearer ${token}` } });
            if (!res.ok) {
                setError(await apiErrorMessage(await res.json().catch(() => null), "加载附件失败"));
                setItems([]);
            } else {
                setItems(((await res.json()) ?? []) as DocAttachment[]);
                setError(null);
            }
        } catch (e) {
            setError(e instanceof Error ? e.message : "加载附件失败");
            setItems([]);
        } finally {
            setLoading(false);
        }
    }, [baseUrl, token]);

    useEffect(() => {
        void load();
    }, [load]);

    const flash = (text: string, type: "success" | "error" | "warning") => {
        setHint({ text, type });
        window.setTimeout(() => setHint(null), 4000);
    };

    const upload = async (file: File) => {
        if (!token) return;
        if (file.size > MAX_FILE_BYTES) {
            flash(`「${file.name}」超过 20MB，已忽略`, "warning");
            return;
        }
        setBusy(true);
        try {
            const form = new FormData();
            form.append("file", file);
            const res = await fetch(`${baseUrl}/attachments`, {
                method: "POST",
                headers: { Authorization: `Bearer ${token}` },
                body: form,
            });
            if (!res.ok) {
                flash(await apiErrorMessage(await res.json().catch(() => null), "附件上传失败"), "error");
                return;
            }
            const created = (await res.json().catch(() => null)) as DocAttachment | null;
            if (created?.id) {
                setItems((prev) => (prev.some((x) => x.id === created.id) ? prev : [...prev, created]));
            } else {
                await load();
            }
            flash("附件已上传", "success");
            onChanged?.();
        } catch (e) {
            flash(e instanceof Error ? e.message : "附件上传失败", "error");
        } finally {
            setBusy(false);
        }
    };

    /** 预览走新标签（图片 / PDF 内联）；下载用 blob + a[download]，均需带 Bearer。 */
    const openFile = async (a: DocAttachment, download: boolean) => {
        if (!token || !a.id) return;
        const res = await fetch(`${baseUrl}/attachments/${a.id}/file${download ? "?download=true" : ""}`, {
            headers: { Authorization: `Bearer ${token}` },
        });
        if (!res.ok) {
            flash("附件读取失败", "error");
            return;
        }
        const obj = URL.createObjectURL(await res.blob());
        if (download) {
            const anchor = document.createElement("a");
            anchor.href = obj;
            anchor.download = a.fileName || "附件";
            document.body.appendChild(anchor);
            anchor.click();
            anchor.remove();
            URL.revokeObjectURL(obj);
        } else {
            window.open(obj, "_blank");
            window.setTimeout(() => URL.revokeObjectURL(obj), 60_000);
        }
    };

    const remove = async (a: DocAttachment) => {
        if (!token || !a.id) return;
        if (!window.confirm(`删除附件「${a.fileName ?? ""}」？此操作不可撤销。`)) return;
        setBusy(true);
        try {
            const res = await fetch(`${baseUrl}/attachments/${a.id}`, {
                method: "DELETE",
                headers: { Authorization: `Bearer ${token}` },
            });
            if (!res.ok) {
                flash(await apiErrorMessage(await res.json().catch(() => null), "删除附件失败"), "error");
                return;
            }
            setItems((prev) => prev.filter((x) => x.id !== a.id));
            flash("附件已删除", "success");
            onChanged?.();
        } catch (e) {
            flash(e instanceof Error ? e.message : "删除附件失败", "error");
        } finally {
            setBusy(false);
        }
    };

    return (
        <section>
            <div className="mb-2 flex items-center gap-3">
                <span className="text-[14px] font-medium">附件</span>
                <span className="text-[12.5px] text-(--muted-foreground)">{items.length} 个，单个不超过 20M</span>
                {!readonly && (
                    <Btn className="ml-auto" disabled={busy} onClick={() => fileRef.current?.click()}>
                        + 上传附件
                    </Btn>
                )}
                <input
                    ref={fileRef}
                    type="file"
                    className="hidden"
                    onChange={(e) => {
                        const f = e.target.files?.[0];
                        if (f) void upload(f);
                        e.target.value = "";
                    }}
                />
            </div>

            {hint && (
                <div
                    className={
                        "mb-2 text-[12.5px] " +
                        (hint.type === "error" ? "text-(--danger)" : hint.type === "warning" ? "text-(--warn-text)" : "text-(--success)")
                    }
                >
                    {hint.text}
                </div>
            )}
            {error && <HintBox className="mb-2">{error}</HintBox>}
            {loading ? (
                <div className="px-1 py-2 text-[13px] text-(--muted-foreground)">加载中…</div>
            ) : items.length === 0 ? (
                <HintBox>暂无附件。可上传发票影像、回单等单据，单个不超过 20M。</HintBox>
            ) : (
                <div className="flex flex-col gap-1 rounded-lg border border-(--border) px-3 py-2">
                    {items.map((a) => (
                        <div key={a.id} className="flex items-center gap-3 text-[12.5px]">
                            <span className="truncate text-(--foreground)" title={a.fileName}>
                                {a.fileName}
                            </span>
                            <span className="shrink-0 tabular-nums text-(--muted-foreground)">{fmtSize(a.sizeBytes)}</span>
                            <span className="shrink-0 text-(--muted-foreground)">{fmtTime(a.uploadedAt)}</span>
                            <span className="ml-auto flex shrink-0 items-center gap-2">
                                <LinkAction onClick={() => void openFile(a, false)}>预览</LinkAction>
                                <LinkAction onClick={() => void openFile(a, true)}>下载</LinkAction>
                                {!readonly && (
                                    <LinkAction danger onClick={() => void remove(a)}>
                                        删除
                                    </LinkAction>
                                )}
                            </span>
                        </div>
                    ))}
                </div>
            )}
        </section>
    );
}
