import { useState } from "react";
import { Button, Form, Input, Modal, Radio, message } from "antd";

import { useAuth } from "@/auth/AuthContext";
import { useTicketUnread } from "@/lib/ticket-unread";
import { createTicket, TicketCategory } from "@/api/tickets";

const { TextArea } = Input;

/**
 * 工单提交弹窗。从 FeedbackMenu 打开，填写标题、分类、详细描述后提交。
 */
export function TicketModal({ open, onClose }: { open: boolean; onClose: () => void }) {
    const { token } = useAuth();
    const { refresh: refreshBadge } = useTicketUnread();
    const [form] = Form.useForm();
    const [submitting, setSubmitting] = useState(false);

    const handleSubmit = async () => {
        try {
            const values = await form.validateFields();
            setSubmitting(true);
            await createTicket(token!, {
                title: values.title,
                description: values.description,
                category: values.category,
            });
            message.success("工单已提交，我们会尽快处理。");
            form.resetFields();
            onClose();
            refreshBadge();
        } catch (err: unknown) {
            if (err instanceof Error && !("errorFields" in err)) {
                message.error(err.message || "提交失败，请稍后重试。");
            }
        } finally {
            setSubmitting(false);
        }
    };

    return (
        <Modal
            title="提交工单"
            open={open}
            onCancel={onClose}
            footer={
                <div className="flex justify-end gap-2">
                    <Button onClick={onClose}>取消</Button>
                    <Button type="primary" loading={submitting} onClick={handleSubmit}>
                        提交
                    </Button>
                </div>
            }
            destroyOnClose
        >
            <Form form={form} layout="vertical" initialValues={{ category: TicketCategory.Feature }}>
                <Form.Item
                    name="title"
                    label="标题"
                    rules={[
                        { required: true, message: "请填写标题" },
                        { max: 200, message: "标题不超过 200 个字符" },
                    ]}
                >
                    <Input placeholder="简要描述你的需求或问题" />
                </Form.Item>
                <Form.Item name="category" label="分类" rules={[{ required: true }]}>
                    <Radio.Group>
                        <Radio.Button value={TicketCategory.Feature}>功能需求</Radio.Button>
                        <Radio.Button value={TicketCategory.Bug}>问题反馈</Radio.Button>
                        <Radio.Button value={TicketCategory.Question}>使用咨询</Radio.Button>
                        <Radio.Button value={TicketCategory.Other}>其他</Radio.Button>
                    </Radio.Group>
                </Form.Item>
                <Form.Item
                    name="description"
                    label="详细描述"
                    rules={[
                        { required: true, message: "请填写详细描述" },
                        { max: 4000, message: "描述不超过 4000 个字符" },
                    ]}
                >
                    <TextArea
                        rows={5}
                        placeholder="请详细描述你的需求、遇到的问题或使用疑问，方便我们快速定位和回复"
                        showCount
                        maxLength={4000}
                    />
                </Form.Item>
            </Form>
        </Modal>
    );
}
