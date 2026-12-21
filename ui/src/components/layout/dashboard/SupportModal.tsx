import { Button, Modal, message } from "antd";
import {
    CopyIcon,
    LogoQqFilledIcon,
    LogoWechatStrokeFilledIcon,
} from "tdesign-icons-react";

/** 技术支持联系方式，与顶栏「工单 → 技术支持」弹窗展示一致。 */
const SUPPORT_CHANNELS = [
    {
        key: "wechat",
        label: "技术支持 · 微信",
        account: "sc251022",
        icon: <LogoWechatStrokeFilledIcon style={{ color: "#07C160", fontSize: 22 }} />,
        iconBg: "#E8F8EE",
    },
    {
        key: "qq",
        label: "技术支持 · QQ",
        account: "740360381",
        icon: <LogoQqFilledIcon style={{ color: "#12B7F5", fontSize: 22 }} />,
        iconBg: "#E6F6FE",
    },
];

async function copyAccount(account: string) {
    try {
        await navigator.clipboard.writeText(account);
        message.success(`已复制 ${account}`);
    } catch {
        message.error("复制失败，请手动选择号码复制。");
    }
}

/**
 * 技术支持弹窗：展示微信 / QQ 联系方式，支持一键复制号码。
 */
export function SupportModal({ open, onClose }: { open: boolean; onClose: () => void }) {
    return (
        <Modal
            title="技术支持"
            open={open}
            onCancel={onClose}
            footer={
                <div className="flex justify-end">
                    <Button type="primary" onClick={onClose}>
                        知道了
                    </Button>
                </div>
            }
            destroyOnClose
        >
            <div className="flex flex-col gap-3 py-1 sm:flex-row">
                {SUPPORT_CHANNELS.map((channel) => (
                    <div
                        key={channel.key}
                        className="flex-1 rounded-lg border border-gray-200 p-4"
                    >
                        <div className="flex items-center gap-2">
                            <span
                                className="flex h-9 w-9 items-center justify-center rounded"
                                style={{ background: channel.iconBg }}
                            >
                                {channel.icon}
                            </span>
                            <span className="text-sm text-gray-600">{channel.label}</span>
                        </div>
                        <div className="mt-3 flex items-end justify-between gap-2">
                            <span className="text-2xl font-semibold tracking-wide">
                                {channel.account}
                            </span>
                            <Button
                                size="small"
                                icon={<CopyIcon />}
                                onClick={() => copyAccount(channel.account)}
                            >
                                复制号码
                            </Button>
                        </div>
                    </div>
                ))}
            </div>
            <div className="mt-3 text-xs text-gray-400">
                添加时请备注粮站名称与具体需求，便于尽快对接。
            </div>
        </Modal>
    );
}
