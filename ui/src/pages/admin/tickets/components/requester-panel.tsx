import { useCallback, useEffect, useState } from "react";
import { Alert, Button, Descriptions, Space, Spin, Tag, Tooltip, Typography, message } from "antd";
import { BrowseIcon, CopyIcon, RefreshIcon } from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext";
import { adminGetRequester, adminGetRequesterPhone, type TicketRequesterDto } from "@/api/tickets";

const fmtDate = (v: string | null) => (v ? new Date(v).toLocaleString("zh-CN") : "—");

/**
 * 提交人资料面板：脱敏手机号默认展示，点击眼睛按权限拉取完整号码（服务端单独审计，不落明文日志）。
 * 用户资料加载失败不影响对话展示——本面板独立降级为提示，可重试。
 * 工单切换（ticketId 变化）时自动重新加载，绝不残留上一位用户的信息。
 */
export function RequesterPanel({ ticketId }: { ticketId: string }) {
    const { token } = useAuth();
    const [data, setData] = useState<TicketRequesterDto | null>(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [fullPhone, setFullPhone] = useState<string | null>(null);
    const [revealing, setRevealing] = useState(false);

    const load = useCallback(async () => {
        if (!token) return;
        setLoading(true);
        setError(null);
        setFullPhone(null);
        try {
            setData(await adminGetRequester(token, ticketId));
        } catch (err) {
            setData(null);
            setError(err instanceof Error ? err.message : "提交人资料加载失败");
        } finally {
            setLoading(false);
        }
    }, [token, ticketId]);

    useEffect(() => {
        void load();
    }, [load]);

    const reveal = async () => {
        if (!token) return;
        setRevealing(true);
        try {
            const { phone } = await adminGetRequesterPhone(token, ticketId);
            setFullPhone(phone);
        } catch (err) {
            message.error(err instanceof Error ? err.message : "无权查看完整手机号");
        } finally {
            setRevealing(false);
        }
    };

    const copyId = async () => {
        if (!data) return;
        try {
            await navigator.clipboard.writeText(data.userId);
            message.success("已复制用户 ID");
        } catch {
            message.error("复制失败");
        }
    };

    if (loading) return <div className="flex justify-center py-6"><Spin /></div>;
    if (error || !data)
        return (
            <Alert
                type="warning"
                showIcon
                message={error ?? "提交人资料不可用"}
                action={<Button size="small" icon={<RefreshIcon />} onClick={() => void load()}>重试</Button>}
            />
        );

    return (
        <div className="space-y-4">
            <div className="flex items-center gap-3">
                <div className="flex h-11 w-11 items-center justify-center rounded-full bg-(--primary) text-[15px] font-medium text-white">
                    {(data.displayName || "?").slice(0, 1)}
                </div>
                <div className="min-w-0">
                    <div className="truncate font-medium">{data.displayName || "（已注销）"}</div>
                    <Space size={4}>
                        {data.isSystemAdmin ? <Tag color="blue">系统管理员</Tag> : <Tag>普通用户</Tag>}
                        {data.isActive ? <Tag color="green">正常</Tag> : <Tag color="red">已停用</Tag>}
                    </Space>
                </div>
            </div>

            <Descriptions
                column={1}
                size="small"
                styles={{ label: { width: 84 } }}
                items={[
                    {
                        key: "phone",
                        label: "手机号",
                        children: fullPhone ? (
                            <span className="tabular-nums">{fullPhone}</span>
                        ) : (
                            <Space size={4}>
                                <span className="tabular-nums">{data.maskedPhone ?? "—"}</span>
                                {data.maskedPhone && (
                                    <Tooltip title="查看完整手机号">
                                        <Button
                                            type="text"
                                            size="small"
                                            loading={revealing}
                                            icon={<BrowseIcon />}
                                            onClick={() => void reveal()}
                                        />
                                    </Tooltip>
                                )}
                            </Space>
                        ),
                    },
                    {
                        key: "id",
                        label: "用户 ID",
                        children: (
                            <Space size={4}>
                                <Typography.Text className="max-w-[150px]" ellipsis={{ tooltip: data.userId }}>
                                    {data.userId}
                                </Typography.Text>
                                <Button type="text" size="small" icon={<CopyIcon />} onClick={() => void copyId()} />
                            </Space>
                        ),
                    },
                    { key: "created", label: "注册时间", children: fmtDate(data.createdAt) },
                    { key: "lastLogin", label: "最后登录", children: fmtDate(data.lastLoginAt) },
                ]}
            />
        </div>
    );
}
