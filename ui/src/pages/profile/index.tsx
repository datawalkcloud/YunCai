import { useCallback, useState } from "react";
import { App, Button, Card, Input, Tag, Tooltip } from "antd";
import { CopyIcon, KeyIcon, HelpCircleIcon } from "tdesign-icons-react";
import dayjs from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { fetchMe } from "@/api/auth";
import { ChangePasswordModal } from "@/components/auth/ChangePasswordModal";

/* ------------------------------------------------------------------ */
/*  个人中心：参考「账号信息」版式——基本信息（头像 + 两栏字段）、        */
/*  登录方式（方法｜说明｜值 + 操作）。只展示真实存在的数据与能力。        */
/* ------------------------------------------------------------------ */

/** 基本信息里的单个字段：上标签、下值（两栏排布）。 */
function Field({ label, hint, children }: { label: string; hint?: string; children: React.ReactNode }) {
    return (
        <div className="flex flex-col gap-1 py-2">
            <span className="flex items-center gap-1 text-[13px] text-(--muted-foreground)">
                {label}
                {hint && (
                    <Tooltip title={hint}>
                        <HelpCircleIcon className="size-[13px]" />
                    </Tooltip>
                )}
            </span>
            <span className="flex items-center gap-1.5 text-[14px] text-(--pk-text)">{children}</span>
        </div>
    );
}

/** 登录方式行：方法名 + 说明 + 值 + 操作。 */
function LoginRow({
    name,
    desc,
    value,
    action,
}: {
    name: string;
    desc: string;
    value: React.ReactNode;
    action?: React.ReactNode;
}) {
    return (
        <div className="flex items-center gap-4 border-b border-(--pk-border) py-3.5 last:border-b-0">
            <span className="w-[92px] shrink-0 text-[14px] text-(--pk-text)">{name}</span>
            <span className="w-[200px] shrink-0 text-[13px] text-(--muted-foreground)">{desc}</span>
            <span className="flex flex-1 items-center gap-3 text-[14px] text-(--pk-text)">
                {value}
                {action}
            </span>
        </div>
    );
}

export default function ProfilePage() {
    const { user, token, updateDisplayName } = useAuth();
    const { message } = App.useApp();
    const [pwdOpen, setPwdOpen] = useState(false);
    const [refreshing, setRefreshing] = useState(false);
    const [editingName, setEditingName] = useState(false);
    const [nameDraft, setNameDraft] = useState("");
    const [nameSaving, setNameSaving] = useState(false);

    const startEditName = useCallback(() => {
        setNameDraft(user?.displayName ?? "");
        setEditingName(true);
    }, [user?.displayName]);

    const saveName = useCallback(async () => {
        const name = nameDraft.trim();
        if (!name) {
            message.warning("昵称不能为空。");
            return;
        }
        setNameSaving(true);
        try {
            await updateDisplayName(name);
            message.success("昵称已更新");
            setEditingName(false);
        } catch (err) {
            message.error(err instanceof Error ? err.message : "保存失败，请重试。");
        } finally {
            setNameSaving(false);
        }
    }, [nameDraft, updateDisplayName, message]);

    const reload = useCallback(async () => {
        if (!token) return;
        setRefreshing(true);
        try {
            await fetchMe(token);
            message.success("账号信息已刷新");
        } catch (err) {
            message.error(err instanceof Error ? err.message : "刷新失败，请重试。");
        } finally {
            setRefreshing(false);
        }
    }, [token, message]);

    const copy = useCallback(
        (v?: string | null) => {
            if (!v) return;
            navigator.clipboard?.writeText(v).then(
                () => message.success("已复制"),
                () => message.error("复制失败"),
            );
        },
        [message],
    );

    const fmt = (v?: string | null) => (v ? dayjs(v).format("YYYY-MM-DD HH:mm:ss") : "—");
    const initial = (user?.displayName || user?.username || "—").slice(0, 1);

    return (
        <div className="flex flex-col gap-4">
            {/* 基本信息 */}
            <Card
                variant="borderless"
                styles={{ header: { borderBottom: "none" } }}
                title={<span className="text-[15px] font-semibold">基本信息</span>}
                extra={
                    <Button type="link" size="small" loading={refreshing} onClick={() => void reload()}>
                        刷新
                    </Button>
                }
            >
                <div className="flex flex-col gap-6 sm:flex-row">
                    {/* 头像 */}
                    <div className="flex shrink-0 items-start">
                        <span className="flex size-[72px] items-center justify-center rounded-full bg-(--pk-brand) text-[30px] font-medium text-white">
                            {initial}
                        </span>
                    </div>
                    {/* 两栏字段 */}
                    <div className="grid min-w-0 flex-1 grid-cols-1 gap-x-10 sm:grid-cols-2">
                        <Field label="账号昵称">
                            {editingName ? (
                                <>
                                    <Input
                                        autoFocus
                                        size="small"
                                        maxLength={100}
                                        value={nameDraft}
                                        style={{ width: 180 }}
                                        onChange={(e) => setNameDraft(e.target.value)}
                                        onPressEnter={() => void saveName()}
                                        disabled={nameSaving}
                                    />
                                    <Button type="link" size="small" className="px-0" loading={nameSaving} onClick={() => void saveName()}>
                                        保存
                                    </Button>
                                    <Button type="link" size="small" className="px-0" disabled={nameSaving} onClick={() => setEditingName(false)}>
                                        取消
                                    </Button>
                                </>
                            ) : (
                                <>
                                    {user?.displayName || "—"}
                                    <Button type="link" size="small" className="px-0" onClick={startEditName}>
                                        修改
                                    </Button>
                                </>
                            )}
                        </Field>
                        <Field label="认证状态">{user?.isActive === false ? <span className="text-(--pk-red)">已停用</span> : <span className="text-(--pk-green)">正常</span>}</Field>
                        <Field label="账号ID" hint="系统内唯一标识">
                            {user?.id || "—"}
                            {user?.id && (
                                <Button
                                    type="text"
                                    size="small"
                                    className="!h-auto !p-0 text-(--muted-foreground) hover:!text-(--pk-brand-text)"
                                    icon={<CopyIcon className="size-[14px]" />}
                                    onClick={() => copy(user?.id)}
                                    aria-label="复制账号ID"
                                />
                            )}
                        </Field>
                        <Field label="身份">{user?.isSystemAdmin ? <Tag color="blue">系统管理员</Tag> : "普通用户"}</Field>
                        <Field label="手机号">{user?.phone || "—"}</Field>
                        <Field label="注册时间">{fmt(user?.createdAt)}</Field>
                        <Field label="最后登录">{fmt(user?.lastLoginAt)}</Field>
                    </div>
                </div>
            </Card>

            {/* 登录方式 */}
            <Card variant="borderless" styles={{ header: { borderBottom: "none" } }} title={<span className="text-[15px] font-semibold">登录方式</span>}>
                <p className="-mt-1 mb-2 text-[13px] text-(--muted-foreground)">账号支持以下登录方式，手机号即登录账号。</p>
                <LoginRow name="手机号" desc="支持短信验证码登录" value={user?.phone || "未绑定"} />
                <LoginRow
                    name="密码"
                    desc="支持账号密码登录"
                    value={user?.hasPassword ? "已设置" : "未设置"}
                    action={
                        <Button type="link" size="small" className="px-0" icon={<KeyIcon />} onClick={() => setPwdOpen(true)}>
                            {user?.hasPassword ? "修改密码" : "设置密码"}
                        </Button>
                    }
                />
            </Card>

            <ChangePasswordModal open={pwdOpen} onClose={() => setPwdOpen(false)} />
        </div>
    );
}
