import { useCallback, useEffect, useMemo, useState } from "react";
import {
    Alert,
    App,
    Button,
    Card,
    Checkbox,
    DatePicker,
    Form,
    Input,
    InputNumber,
    Modal,
    Popconfirm,
    Space,
    Switch,
    Table,
    Tag,
} from "antd";
import type { TableColumnsType } from "antd";
import { AddIcon, EditIcon, DeleteIcon, RefreshIcon } from "tdesign-icons-react";
import dayjs from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import {
    createAnnouncement,
    deleteAnnouncement,
    fetchAnnouncements,
    setAnnouncementPublished,
    updateAnnouncement,
    AnnouncementDisplayMode,
    DISPLAY_MODE_LABELS,
    hasMode,
    modesToMask,
    type AnnouncementAdminDto,
} from "@/api/announcements";

const { RangePicker } = DatePicker;

const MODE_OPTIONS: AnnouncementDisplayMode[] = [
    AnnouncementDisplayMode.TopBanner,
    AnnouncementDisplayMode.LoginModal,
    AnnouncementDisplayMode.Bell,
];

/** 位掩码 → 中文标签串。 */
function modesLabel(mask: number): React.ReactNode {
    const picked = MODE_OPTIONS.filter((m) => hasMode(mask, m));
    if (picked.length === 0) return "—";
    return (
        <Space size={4} wrap>
            {picked.map((m) => (
                <Tag key={m}>{DISPLAY_MODE_LABELS[m]}</Tag>
            ))}
        </Space>
    );
}

type FormValues = {
    title: string;
    content: string;
    modes: AnnouncementDisplayMode[];
    range?: [dayjs.Dayjs, dayjs.Dayjs] | null;
    priority: number;
    isPublished: boolean;
};

/** 平台公告管理：发布 / 编辑 / 上下架 / 删除，每条可勾选多个展示位并设生效时间。 */
export default function AnnouncementsPage() {
    const { token, user } = useAuth();
    const { message } = App.useApp();
    const [rows, setRows] = useState<AnnouncementAdminDto[]>([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [busyId, setBusyId] = useState<string | null>(null);

    const [editing, setEditing] = useState<AnnouncementAdminDto | null>(null);
    const [open, setOpen] = useState(false);
    const [submitting, setSubmitting] = useState(false);
    const [form] = Form.useForm<FormValues>();

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        setError(null);
        try {
            setRows(await fetchAnnouncements(token));
        } catch (err) {
            setRows([]);
            setError(err instanceof Error ? err.message : "加载公告失败，请重试。");
        } finally {
            setLoading(false);
        }
    }, [token]);

    useEffect(() => {
        void load();
    }, [load]);

    function openCreate() {
        setEditing(null);
        form.setFieldsValue({ modes: [AnnouncementDisplayMode.Bell], priority: 0, isPublished: true, range: null });
        setOpen(true);
    }

    function openEdit(row: AnnouncementAdminDto) {
        setEditing(row);
        form.setFieldsValue({
            title: row.title,
            content: row.content,
            modes: MODE_OPTIONS.filter((m) => hasMode(row.displayModes, m)),
            range: row.startAt && row.endAt ? [dayjs(row.startAt), dayjs(row.endAt)] : null,
            priority: row.priority,
            isPublished: row.isPublished,
        });
        setOpen(true);
    }

    async function submit() {
        if (!token) return;
        const values = await form.validateFields();
        const payload = {
            title: values.title,
            content: values.content,
            displayModes: modesToMask(values.modes ?? []),
            startAt: values.range?.[0] ? values.range[0].toISOString() : null,
            endAt: values.range?.[1] ? values.range[1].toISOString() : null,
            priority: values.priority ?? 0,
            isPublished: values.isPublished,
        };
        setSubmitting(true);
        try {
            if (editing) await updateAnnouncement(token, editing.id, payload);
            else await createAnnouncement(token, payload);
            message.success(editing ? "公告已保存" : "公告已创建");
            setOpen(false);
            await load();
        } catch (err) {
            message.error(err instanceof Error ? err.message : "保存失败，请重试。");
        } finally {
            setSubmitting(false);
        }
    }

    async function togglePublish(row: AnnouncementAdminDto) {
        if (!token) return;
        setBusyId(row.id);
        try {
            await setAnnouncementPublished(token, row.id, !row.isPublished);
            message.success(row.isPublished ? "已下架" : "已上架");
            await load();
        } catch (err) {
            message.error(err instanceof Error ? err.message : "操作失败，请重试。");
        } finally {
            setBusyId(null);
        }
    }

    async function remove(row: AnnouncementAdminDto) {
        if (!token) return;
        try {
            await deleteAnnouncement(token, row.id);
            message.success("公告已删除");
            await load();
        } catch (err) {
            message.error(err instanceof Error ? err.message : "删除失败，请重试。");
        }
    }

    const columns: TableColumnsType<AnnouncementAdminDto> = useMemo(
        () => [
            { title: "标题", dataIndex: "title", width: 200, render: (v: string) => <span className="font-medium">{v}</span> },
            { title: "展示位", dataIndex: "displayModes", width: 200, render: (v: number) => modesLabel(v) },
            {
                title: "状态",
                dataIndex: "isPublished",
                width: 90,
                render: (_, row) =>
                    row.isPublished ? <Tag color="green">已上架</Tag> : <Tag>草稿</Tag>,
            },
            {
                title: "生效时间",
                key: "range",
                width: 220,
                render: (_, row) =>
                    row.startAt && row.endAt ? (
                        <span className="text-[12px] text-(--muted-foreground)">
                            {dayjs(row.startAt).format("YYYY-MM-DD HH:mm")} ~ {dayjs(row.endAt).format("YYYY-MM-DD HH:mm")}
                        </span>
                    ) : (
                        <span className="text-[12px] text-(--muted-foreground)">长期有效</span>
                    ),
            },
            { title: "优先级", dataIndex: "priority", width: 80 },
            {
                title: "操作", fixed: "right",
                key: "actions",
                width: 200,
                render: (_, row) => (
                    <Space size={4}>
                        <Button type="link" size="small" icon={<EditIcon />} onClick={() => openEdit(row)}>
                            编辑
                        </Button>
                        <Button type="link" size="small" loading={busyId === row.id} onClick={() => void togglePublish(row)}>
                            {row.isPublished ? "下架" : "上架"}
                        </Button>
                        <Popconfirm title="删除该公告？" okText="确定" cancelText="取消" onConfirm={() => void remove(row)}>
                            <Button type="link" size="small" danger icon={<DeleteIcon />}>
                                删除
                            </Button>
                        </Popconfirm>
                    </Space>
                ),
            },
        ],
        // eslint-disable-next-line react-hooks/exhaustive-deps
        [busyId],
    );

    if (!user?.isSystemAdmin) {
        return (
            <Card>
                <Alert type="warning" showIcon message="仅系统管理员可以管理公告。" />
            </Card>
        );
    }

    return (
        <Card>
            <div className="flex flex-wrap items-start justify-between gap-3 px-4 pt-4">
                <p className="text-[12.5px] leading-5 text-(--muted-foreground)">
                    发布面向全体用户的平台公告，可勾选顶部横幅、登录弹窗、右上角公告栏等展示位（可多选），并设置生效时间与优先级。
                </p>
                <Space>
                    <Button icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />} onClick={() => void load()}>
                        刷新
                    </Button>
                    <Button type="primary" icon={<AddIcon />} onClick={openCreate}>
                        发布公告
                    </Button>
                </Space>
            </div>

            {error && (
                <div className="px-4 pb-3 pt-3">
                    <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} />
                </div>
            )}

            <div className="px-3 pt-3">
                <Table
                    rowKey="id"
                    size="middle"
                    columns={columns}
                    dataSource={rows}
                    loading={loading}
                    scroll={{ x: 900 }}
                    pagination={{ pageSize: 20, showTotal: (total) => `共 ${total} 条公告` }}
                />
            </div>

            <Modal
                open={open}
                title={editing ? "编辑公告" : "发布公告"}
                okText="保存"
                cancelText="取消"
                confirmLoading={submitting}
                onOk={() => void submit()}
                onCancel={() => setOpen(false)}
                destroyOnHidden
            >
                <Form form={form} layout="vertical" className="pt-2" initialValues={{ priority: 0, isPublished: true }}>
                    <Form.Item name="title" label="标题" rules={[{ required: true, message: "请填写标题" }]}>
                        <Input maxLength={200} placeholder="公告标题" />
                    </Form.Item>
                    <Form.Item name="content" label="内容" rules={[{ required: true, message: "请填写内容" }]}>
                        <Input.TextArea rows={4} maxLength={5000} showCount placeholder="公告正文" />
                    </Form.Item>
                    <Form.Item
                        name="modes"
                        label="展示位"
                        rules={[{ required: true, type: "array", min: 1, message: "请至少选择一个展示位" }]}
                    >
                        <Checkbox.Group
                            options={MODE_OPTIONS.map((m) => ({ label: DISPLAY_MODE_LABELS[m], value: m }))}
                        />
                    </Form.Item>
                    <Form.Item
                        name="range"
                        label="生效时间（留空为长期有效）"
                        extra="仅在所选时间区间内展示；结束时间需晚于开始时间。"
                    >
                        <RangePicker showTime format="YYYY-MM-DD HH:mm" style={{ width: "100%" }} />
                    </Form.Item>
                    <Form.Item name="priority" label="优先级" extra="数值越大越靠前展示。">
                        <InputNumber min={0} max={9999} style={{ width: 160 }} />
                    </Form.Item>
                    <Form.Item name="isPublished" label="立即上架" valuePropName="checked">
                        <Switch />
                    </Form.Item>
                </Form>
            </Modal>
        </Card>
    );
}
