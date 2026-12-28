import { useCallback, useEffect, useRef, useState } from "react";
import { Button, Card, Empty, Input, Modal, Select, Space, Table, message } from "antd";
import type { TableColumnsType } from "antd";
import { AddIcon, RefreshIcon } from "tdesign-icons-react";
import { useNavigate } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { useAuth } from "@/auth/AuthContext";
import { PageHeader } from "@/components/page/page-header";
import { TicketStatusBadge } from "@/components/tickets/status-badge";
import {
    CATEGORY_LABELS,
    createTicket,
    listMyTickets,
    TicketCategory,
    type TicketDto,
} from "@/api/tickets";

const { TextArea } = Input;

const fmt = (v: string) => new Date(v).toLocaleString("zh-CN");

/**
 * 用户端「我的工单」列表：只看本人提交的工单。
 * 即便登录者是系统管理员，此处也只有提交人视角；全部工单的管理请到管理后台「工单管理」。
 */
export default function TicketsPage() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId();
    const navigate = useNavigate();

    const [loading, setLoading] = useState(false);
    const [myTickets, setMyTickets] = useState<TicketDto[]>([]);

    // 新建工单
    const [createOpen, setCreateOpen] = useState(false);
    const [createTitle, setCreateTitle] = useState("");
    const [createDesc, setCreateDesc] = useState("");
    const [createCategory, setCreateCategory] = useState<TicketCategory>(TicketCategory.Feature);
    const [creating, setCreating] = useState(false);
    const [createImages, setCreateImages] = useState<File[]>([]);
    const createFileRef = useRef<HTMLInputElement>(null);

    const addCreateImages = (files: File[]) => {
        const imgs = files.filter((f) => f.type.startsWith("image/"));
        if (!imgs.length) return;
        setCreateImages((prev) => {
            const next = [...prev, ...imgs];
            if (next.length > 9) message.warning("最多 9 张图片");
            return next.slice(0, 9);
        });
    };

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        try {
            setMyTickets(await listMyTickets(token));
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "加载失败");
        } finally {
            setLoading(false);
        }
    }, [token]);

    useEffect(() => {
        void load();
    }, [load]);

    const openDetail = (id: string) => navigate(setPath(accountSetId, `/settings/tickets/${id}`));

    const handleCreate = async () => {
        if (!token) return;
        const title = createTitle.trim();
        const description = createDesc.trim();
        if (!title) return message.warning("请填写标题");
        if (!description) return message.warning("请填写描述");
        setCreating(true);
        try {
            const created = await createTicket(token, { title, description, category: createCategory }, createImages);
            message.success("工单已提交");
            setCreateOpen(false);
            setCreateTitle("");
            setCreateDesc("");
            setCreateImages([]);
            // 提交后直接进详情页，方便继续补充对话。
            openDetail(created.id);
        } catch (err: unknown) {
            message.error(err instanceof Error ? err.message : "提交失败");
        } finally {
            setCreating(false);
        }
    };

    const columns: TableColumnsType<TicketDto> = [
        {
            title: "标题",
            dataIndex: "title",
            ellipsis: true,
            render: (v: string, r) => (
                <Button
                    type="link"
                    size="small"
                    className="!h-auto !p-0"
                    onClick={(e) => { e.stopPropagation(); openDetail(r.id); }}
                >
                    {v}
                </Button>
            ),
        },
        { title: "分类", dataIndex: "category", width: 100, render: (v: TicketCategory) => CATEGORY_LABELS[v] },
        { title: "状态", dataIndex: "status", width: 90, render: (v) => <TicketStatusBadge status={v} /> },
        { title: "提交时间", dataIndex: "createdAt", width: 160, render: fmt },
    ];

    return (
        <div className="flex w-full flex-col gap-4">
            <PageHeader
                actions={
                    <Space>
                        <Button icon={<AddIcon />} type="primary" onClick={() => setCreateOpen(true)}>
                            提交工单
                        </Button>
                        <Button icon={<RefreshIcon />} onClick={() => void load()}>
                            刷新
                        </Button>
                    </Space>
                }
            />
            <Card>
                <Table<TicketDto>
                    rowKey="id"
                    columns={columns}
                    dataSource={myTickets}
                    loading={loading}
                    locale={{ emptyText: <Empty description="暂无工单，点击右上角提交" /> }}
                    onRow={(record) => ({ onClick: () => openDetail(record.id), style: { cursor: "pointer" } })}
                    pagination={{ pageSize: 20, showSizeChanger: false }}
                    size="middle"
                />
            </Card>

            <Modal
                title="提交工单"
                open={createOpen}
                onCancel={() => setCreateOpen(false)}
                onOk={handleCreate}
                confirmLoading={creating}
                okText="提交"
                destroyOnHidden
            >
                <div className="space-y-4 pt-2">
                    <div>
                        <label className="block text-sm mb-1">标题 *</label>
                        <Input
                            value={createTitle}
                            onChange={(e) => setCreateTitle(e.target.value)}
                            placeholder="简要描述你的需求或问题"
                            maxLength={200}
                        />
                    </div>
                    <div>
                        <label className="block text-sm mb-1">分类</label>
                        <Select
                            value={createCategory}
                            onChange={setCreateCategory}
                            style={{ width: "100%" }}
                            options={Object.entries(CATEGORY_LABELS).map(([k, v]) => ({ value: Number(k), label: v }))}
                        />
                    </div>
                    <div>
                        <label className="block text-sm mb-1">详细描述 *</label>
                        <TextArea
                            value={createDesc}
                            onChange={(e) => setCreateDesc(e.target.value)}
                            onPaste={(e) => {
                                const files = Array.from(e.clipboardData?.files ?? []);
                                if (files.length) {
                                    e.preventDefault();
                                    addCreateImages(files);
                                }
                            }}
                            rows={5}
                            placeholder="请详细描述你的需求、遇到的问题或使用疑问（可直接粘贴截图）"
                            maxLength={4000}
                            showCount
                        />
                    </div>
                    <div>
                        <div className="mb-1 flex items-center gap-2">
                            <label className="text-sm">图片（可选）</label>
                            <Button size="small" onClick={() => createFileRef.current?.click()}>
                                上传附件
                            </Button>
                        </div>
                        {createImages.length > 0 && (
                            <div className="flex flex-wrap gap-2">
                                {createImages.map((f, i) => (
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
                                            onClick={() => setCreateImages((prev) => prev.filter((_, idx) => idx !== i))}
                                            className="absolute -right-1.5 -top-1.5 !h-5 !w-5 min-w-0 !p-0 bg-black/60 text-xs text-white"
                                        >
                                            ×
                                        </Button>
                                    </div>
                                ))}
                            </div>
                        )}
                        <input
                            ref={createFileRef}
                            type="file"
                            accept="image/*"
                            multiple
                            className="hidden"
                            onChange={(e) => {
                                addCreateImages(Array.from(e.target.files ?? []));
                                e.target.value = "";
                            }}
                        />
                    </div>
                </div>
            </Modal>
        </div>
    );
}
