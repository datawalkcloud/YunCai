import { apiRequest } from "./request";

/**
 * 公告展示位（位标志，与后端 AnnouncementDisplayMode 数值严格对齐）。
 * 项目 tsconfig 开启 erasableSyntaxOnly，故用 `as const` 对象替代 enum。
 */
export const AnnouncementDisplayMode = {
    TopBanner: 1,
    LoginModal: 2,
    Bell: 4,
} as const;
export type AnnouncementDisplayMode = (typeof AnnouncementDisplayMode)[keyof typeof AnnouncementDisplayMode];

export const DISPLAY_MODE_LABELS: Record<AnnouncementDisplayMode, string> = {
    [AnnouncementDisplayMode.TopBanner]: "顶部横幅",
    [AnnouncementDisplayMode.LoginModal]: "登录弹窗",
    [AnnouncementDisplayMode.Bell]: "公告栏",
};

/** 展示位 → 是否勾选。 */
export function hasMode(mask: number, mode: AnnouncementDisplayMode): boolean {
    return (mask & mode) === mode;
}

/** 勾选集合 → 位掩码。 */
export function modesToMask(modes: AnnouncementDisplayMode[]): number {
    return modes.reduce((acc, m) => acc | m, 0);
}

/** 管理端公告（全字段）。 */
export interface AnnouncementAdminDto {
    id: string;
    title: string;
    content: string;
    displayModes: number;
    isPublished: boolean;
    startAt?: string | null;
    endAt?: string | null;
    priority: number;
    createdAt: string;
    updatedAt: string;
}

/** 用户端展示用公告；isRead 仅公告栏列表返回。 */
export interface ActiveAnnouncementDto {
    id: string;
    title: string;
    content: string;
    displayModes: number;
    startAt?: string | null;
    endAt?: string | null;
    priority: number;
    createdAt: string;
    isRead?: boolean | null;
}

/** 新建 / 编辑公告请求体。 */
export interface AnnouncementPayload {
    title: string;
    content: string;
    displayModes: number;
    startAt?: string | null;
    endAt?: string | null;
    priority: number;
    isPublished: boolean;
}

// —— 管理端 ——

export function fetchAnnouncements(token: string): Promise<AnnouncementAdminDto[]> {
    return apiRequest<AnnouncementAdminDto[]>("/admin/announcements", token);
}

export function createAnnouncement(token: string, payload: AnnouncementPayload): Promise<AnnouncementAdminDto> {
    return apiRequest<AnnouncementAdminDto>("/admin/announcements", token, {
        method: "POST",
        body: JSON.stringify(payload),
    });
}

export function updateAnnouncement(
    token: string,
    id: string,
    payload: AnnouncementPayload,
): Promise<AnnouncementAdminDto> {
    return apiRequest<AnnouncementAdminDto>(`/admin/announcements/${id}`, token, {
        method: "PUT",
        body: JSON.stringify(payload),
    });
}

export function setAnnouncementPublished(token: string, id: string, published: boolean): Promise<void> {
    return apiRequest<void>(`/admin/announcements/${id}/published?published=${published}`, token, { method: "PUT" });
}

export function deleteAnnouncement(token: string, id: string): Promise<void> {
    return apiRequest<void>(`/admin/announcements/${id}`, token, { method: "DELETE" });
}

// —— 用户端 ——

export function fetchBannerAnnouncements(token: string): Promise<ActiveAnnouncementDto[]> {
    return apiRequest<ActiveAnnouncementDto[]>("/announcements/banner", token);
}

export function fetchLoginModalAnnouncements(token: string): Promise<ActiveAnnouncementDto[]> {
    return apiRequest<ActiveAnnouncementDto[]>("/announcements/login-modal", token);
}

export function fetchBellAnnouncements(token: string): Promise<ActiveAnnouncementDto[]> {
    return apiRequest<ActiveAnnouncementDto[]>("/announcements/bell", token);
}

export function markAnnouncementRead(token: string, id: string): Promise<void> {
    return apiRequest<void>(`/announcements/${id}/read`, token, { method: "PUT" });
}
