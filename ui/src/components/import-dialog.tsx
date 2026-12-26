import { useRef, useState, type ReactNode } from "react";
import { Button, Modal } from "antd";
import { DownloadIcon, FileExcelIcon } from "tdesign-icons-react";

import { ICON_STYLE } from "@/components/page/styles";
import { cn } from "@/lib/utils";

/** 从 html accept 里取扩展名列表，如 ".xls,.xlsx" → [".xls", ".xlsx"]（text/csv 之类 MIME 忽略）。 */
function acceptExtensions(accept: string): string[] {
    return accept
        .split(",")
        .map((s) => s.trim().toLowerCase())
        .filter((s) => s.startsWith("."));
}

/**
 * 全站统一「导入」弹窗：说明 + 下载导入模板 + 虚线拖拽/点击上传区 + 取消/导入。
 *
 * 父组件用 `{open && <ImportDialog ... />}` 条件挂载，关闭即清空已选文件与校验提示。
 * 弹窗只管选文件与校验扩展名，上传与结果处理交给 `onImport(file)`。
 */
export function ImportDialog({
    title,
    description,
    accept = ".xlsx",
    acceptHint,
    templateLabel = "下载导入模板",
    onDownloadTemplate,
    extra,
    busy,
    onImport,
    onClose,
}: {
    title: string;
    description?: ReactNode;
    /** html accept，同时用于选择文件后的扩展名校验。 */
    accept?: string;
    /** 未选文件时拖拽区第二行提示；缺省按 accept 生成「仅支持 .xlsx」。 */
    acceptHint?: string;
    templateLabel?: string;
    onDownloadTemplate?: () => void;
    /** 额外表单内容（如导入方式单选），放在说明与上传区之间。 */
    extra?: ReactNode;
    busy?: boolean;
    onImport: (file: File) => void;
    onClose: () => void;
}) {
    const [file, setFile] = useState<File | null>(null);
    const [dragging, setDragging] = useState(false);
    const [hint, setHint] = useState<string | null>(null);
    const inputRef = useRef<HTMLInputElement>(null);
    const exts = acceptExtensions(accept);
    const extLabel = exts.join(" / ");
    const hintText = acceptHint ?? (extLabel ? `仅支持 ${extLabel}` : "");

    const pick = (f: File | null) => {
        if (f && exts.length > 0 && !exts.some((ext) => f.name.toLowerCase().endsWith(ext))) {
            setFile(null);
            setHint(`仅支持 ${extLabel} 文件`);
            return;
        }
        setHint(null);
        setFile(f);
    };

    return (
        <Modal
            open
            title={title}
            width={560}
            onCancel={onClose}
            destroyOnHidden
            footer={
                <div className="flex justify-end gap-3">
                    <Button onClick={onClose}>取消</Button>
                    <Button
                        type="primary"
                        loading={busy}
                        disabled={!file || busy}
                        onClick={() => {
                            if (file) onImport(file);
                        }}
                    >
                        导入
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 py-1 text-[13px] leading-6 text-(--foreground)">
                {description && <p className="m-0 text-[12.5px] text-(--muted-foreground)">{description}</p>}
                {extra}
                {onDownloadTemplate && (
                    <div>
                        <Button icon={<DownloadIcon />} onClick={onDownloadTemplate}>
                            {templateLabel}
                        </Button>
                    </div>
                )}
                <div
                    role="button"
                    tabIndex={0}
                    onClick={() => inputRef.current?.click()}
                    onKeyDown={(e) => {
                        if (e.key === "Enter" || e.key === " ") inputRef.current?.click();
                    }}
                    onDragOver={(e) => {
                        e.preventDefault();
                        setDragging(true);
                    }}
                    onDragLeave={() => setDragging(false)}
                    onDrop={(e) => {
                        e.preventDefault();
                        setDragging(false);
                        pick(e.dataTransfer.files?.[0] ?? null);
                    }}
                    className={cn(
                        "flex cursor-pointer flex-col items-center justify-center gap-3 rounded-lg border-2 border-dashed p-9 text-center transition-colors",
                        dragging ? "border-(--brand-border) bg-(--brand-soft)" : "border-(--border)",
                    )}
                >
                    <FileExcelIcon className="text-[40px]" style={ICON_STYLE.placeholder} />
                    {file ? (
                        <div className="flex flex-col gap-1">
                            <span className="font-medium">{file.name}</span>
                            <span className="text-[12.5px] text-(--muted-foreground)">
                                {(file.size / 1024).toFixed(1)} KB · 点击可重新选择
                            </span>
                        </div>
                    ) : (
                        <div className="flex flex-col gap-1">
                            <span className="font-medium">点击选择，或拖拽文件到此处</span>
                            <span className="text-[12.5px] text-(--muted-foreground)">{hintText}</span>
                        </div>
                    )}
                    <input
                        ref={inputRef}
                        type="file"
                        accept={accept}
                        className="hidden"
                        onChange={(e) => pick(e.target.files?.[0] ?? null)}
                    />
                </div>
                {hint && <span className="text-[12.5px] text-(--danger)">{hint}</span>}
            </div>
        </Modal>
    );
}
