/**
 * 附件抽屉：标题 + 通用附件面板。发票与无票单据共用，只靠 baseUrl 区分归属端点。
 * 列表行「附件(N)」点开此抽屉即可对任意来源（手工 / 导入 / 取票）的单据补传、预览、下载、删除附件。
 */
import { Drawer } from "antd";

import { AttachmentPanel } from "./AttachmentPanel";

export type AttachmentDrawerProps = {
    open: boolean;
    /** 附件归属单据的资源根地址（不含 /attachments）。 */
    baseUrl: string;
    title: string;
    token?: string | null;
    onClose: () => void;
    /** 上传 / 删除后回调，供列表刷新「附件(N)」计数。 */
    onChanged?: () => void;
};

export function AttachmentDrawer({ open, baseUrl, title, token, onClose, onChanged }: AttachmentDrawerProps) {
    return (
        <Drawer open={open} onClose={onClose} width={520} title={title} destroyOnHidden>
            {open && baseUrl && <AttachmentPanel baseUrl={baseUrl} token={token} onChanged={onChanged} />}
        </Drawer>
    );
}
