import { Modal, Button } from "antd";
import { SoundFilledIcon } from "tdesign-icons-react";

import { useAnnouncements } from "@/lib/announcements";

/**
 * 登录成功后首页公告弹窗：本次登录内首次展示当前生效的登录弹窗公告，关闭后不再重复。
 * 多条时逐条展示（看完一条进下一条），全部看完即记为已展示。
 */
export function AnnouncementLoginModal() {
    const { loginModal, markLoginModalShown } = useAnnouncements();
    const current = loginModal[0];
    const open = current !== undefined;

    function close() {
        // 一次性把本次拉到的登录弹窗公告全部记为已展示，避免刷新后重复弹。
        markLoginModalShown();
    }

    if (!current) return null;

    return (
        <Modal
            open={open}
            onCancel={close}
            footer={
                <Button type="primary" onClick={close}>
                    我知道了
                </Button>
            }
            centered
            width={520}
            title={
                <span className="flex items-center gap-2">
                    <SoundFilledIcon className="text-(--pk-brand-text)" />
                    {current.title}
                </span>
            }
        >
            <div className="max-h-[50vh] overflow-y-auto whitespace-pre-wrap text-[14px] leading-7 text-(--pk-text)">
                {current.content}
            </div>
        </Modal>
    );
}
