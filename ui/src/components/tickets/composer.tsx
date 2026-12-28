import { useRef, useState } from "react";
import { Button, Input, message } from "antd";

const { TextArea } = Input;
const MAX_IMAGES = 9;

/**
 * 工单消息输入框：文本 + 图片（粘贴 / 附件上传）。用户端与管理端共用。
 * 提交行为由父级 `onSend` 决定（追问 / 回复走不同接口），组件不感知身份。
 */
export function TicketComposer({
    placeholder,
    submitLabel,
    sending,
    onSend,
}: {
    placeholder: string;
    submitLabel: string;
    sending: boolean;
    onSend: (content: string, images: File[]) => void | Promise<void>;
}) {
    const [draft, setDraft] = useState("");
    const [images, setImages] = useState<File[]>([]);
    const fileInputRef = useRef<HTMLInputElement>(null);

    const addImages = (files: File[]) => {
        const imgs = files.filter((f) => f.type.startsWith("image/"));
        if (!imgs.length) return;
        setImages((prev) => {
            const next = [...prev, ...imgs];
            if (next.length > MAX_IMAGES) message.warning(`最多 ${MAX_IMAGES} 张图片`);
            return next.slice(0, MAX_IMAGES);
        });
    };

    const onPaste = (e: React.ClipboardEvent) => {
        const files = Array.from(e.clipboardData?.files ?? []);
        if (files.length) {
            e.preventDefault();
            addImages(files);
        }
    };

    const send = async () => {
        const text = draft.trim();
        if (!text && images.length === 0) return;
        await onSend(text, images);
        setDraft("");
        setImages([]);
    };

    return (
        <div className="flex flex-col gap-2">
            {images.length > 0 && (
                <div className="flex flex-wrap gap-2">
                    {images.map((f, i) => (
                        <div key={i} className="relative">
                            <img
                                src={URL.createObjectURL(f)}
                                alt={f.name}
                                className="h-16 w-16 rounded border border-gray-200 object-cover"
                            />
                            <Button
                                shape="circle"
                                size="small"
                                aria-label="移除图片"
                                onClick={() => setImages((prev) => prev.filter((_, idx) => idx !== i))}
                                className="absolute -right-1.5 -top-1.5 !h-5 !w-5 min-w-0 !p-0 bg-black/60 text-xs text-white"
                            >
                                ×
                            </Button>
                        </div>
                    ))}
                </div>
            )}
            <div className="flex gap-2">
                <TextArea
                    autoSize={{ minRows: 2, maxRows: 6 }}
                    value={draft}
                    onChange={(e) => setDraft(e.target.value)}
                    onPaste={onPaste}
                    placeholder={`${placeholder}（可直接粘贴图片）`}
                    maxLength={4000}
                    onPressEnter={(e) => {
                        if (!e.shiftKey) {
                            e.preventDefault();
                            void send();
                        }
                    }}
                />
                <div className="flex flex-col gap-2">
                    <Button type="primary" loading={sending} disabled={!draft.trim() && images.length === 0} onClick={() => void send()}>
                        {submitLabel}
                    </Button>
                    <Button onClick={() => fileInputRef.current?.click()}>上传附件</Button>
                </div>
            </div>
            <input
                ref={fileInputRef}
                type="file"
                accept="image/*"
                multiple
                className="hidden"
                onChange={(e) => {
                    addImages(Array.from(e.target.files ?? []));
                    e.target.value = "";
                }}
            />
        </div>
    );
}
