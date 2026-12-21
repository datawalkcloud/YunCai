import { useState } from "react";
import { ChatBubble1Icon, LogoGithubFilledIcon, OrderListIcon, ServiceIcon } from "tdesign-icons-react";
import type { MenuProps } from "antd";
import { Badge, Button, Dropdown } from "antd";
import { useNavigate } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { getSiteConfig } from "@/lib/site-config";
import { useTicketUnread } from "@/lib/ticket-unread";
import { SupportModal } from "./SupportModal";

/** Gitee 官方标志（simple-icons 路径），antd 图标库里没有 Gitee。 */
function GiteeIcon() {
    return (
        <svg
            viewBox="0 0 24 24"
            width="1em"
            height="1em"
            fill="#C71D23"
            aria-hidden
            focusable="false"
            style={{ marginInlineEnd: 8 }}
        >
            <path d="M11.984 0A12 12 0 0 0 0 12a12 12 0 0 0 12 12 12 12 0 0 0 12-12A12 12 0 0 0 12 0a12 12 0 0 0-.016 0zm6.09 5.333c.328 0 .593.266.592.593v1.482a.594.594 0 0 1-.593.592H9.777c-.982 0-1.778.796-1.778 1.778v5.63c0 .327.266.592.593.592h5.63c.982 0 1.778-.796 1.778-1.778v-.296a.593.593 0 0 0-.592-.593h-4.15a.592.592 0 0 1-.592-.592v-1.482a.593.593 0 0 1 .593-.592h6.815c.327 0 .593.265.593.592v3.408a4 4 0 0 1-4 4H5.926a.593.593 0 0 1-.593-.593V9.778a4.444 4.444 0 0 1 4.445-4.444h8.296Z" />
        </svg>
    );
}

/**
 * 顶栏「工单」入口：
 * - 我的工单（跳转列表页，提交工单在列表页内完成）
 * - 技术支持（站内弹窗，展示微信 / QQ 联系方式）
 * - GitHub / Gitee 跳转（可选，按站点配置隐藏）
 */
export function FeedbackMenu() {
    const [supportOpen, setSupportOpen] = useState(false);
    const navigate = useNavigate();
    const accountSetId = useCurrentAccountSetId();
    const config = getSiteConfig();
    const giteeUrl = config.feedbackGiteeUrl.trim();
    const githubUrl = config.feedbackGithubUrl.trim();

    const openInNewWindow = (url: string) => window.open(url, "_blank", "noopener,noreferrer");

    const items: MenuProps["items"] = [
        {
            key: "my-tickets",
            icon: <OrderListIcon style={{ marginInlineEnd: 8 }} />,
            label: "我的工单",
            onClick: () => navigate(setPath(accountSetId, "/settings/tickets")),
        },
        {
            key: "support",
            icon: <ChatBubble1Icon style={{ marginInlineEnd: 8 }} />,
            label: "技术支持",
            onClick: () => setSupportOpen(true),
        },
        { type: "divider" },
        ...(giteeUrl
            ? [
                  {
                      key: "gitee",
                      icon: <GiteeIcon />,
                      label: "Gitee 反馈",
                      onClick: () => openInNewWindow(giteeUrl),
                  },
              ]
            : []),
        ...(githubUrl
            ? [
                  {
                      key: "github",
                      icon: <LogoGithubFilledIcon />,
                      label: "GitHub 反馈",
                      onClick: () => openInNewWindow(githubUrl),
                  },
              ]
            : []),
    ];

    const { userUnread } = useTicketUnread();
    // 工作区反馈入口只提示「本人未读回复」；待处理工单数改在管理后台「工单管理」菜单显示，两端提醒彻底分离。
    const badgeCount = userUnread;

    return (
        <>
            <Dropdown trigger={["click"]} placement="bottomRight" menu={{ items }}>
                <span>
                    <Badge count={badgeCount} size="small" offset={[-2, 2]}>
                        <Button type="text" icon={<ServiceIcon />}>
                            工单
                        </Button>
                    </Badge>
                </span>
            </Dropdown>
            <SupportModal open={supportOpen} onClose={() => setSupportOpen(false)} />
        </>
    );
}
