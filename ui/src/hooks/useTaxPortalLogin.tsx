/**
 * 报税模块同步的「未登录税局」拦截：把插件返回的未登录错误从 toast 改成登录引导弹窗，
 * 检测到登录完成后自动关闭并重试刚才中断的同步操作。
 *
 * 用法：
 *   const login = useTaxPortalLogin(account);
 *   catch (err) {
 *       if (login.handleLoginError(err, () => void sync())) return; // 已弹窗引导登录，不再 toast
 *       ...原有错误提示...
 *   }
 *   {login.loginModal}   // 在组件末尾渲染一次
 */
import { useCallback, useRef, useState } from "react";
import { TaxPortalLoginModal } from "@/components/tax/TaxPortalLoginModal";
import { isTaxPortalLoginRequired } from "@/lib/tax-portal-login";

/** 只用到账套的纳税人识别号与报税地区；AccountSetDto / BrowserTaxAccount 都可直接传入。 */
export interface TaxPortalLoginAccount {
    taxpayerNumber?: string | null;
    taxRegion?: string | null;
}

export function useTaxPortalLogin(account?: TaxPortalLoginAccount | null) {
    const [open, setOpen] = useState(false);
    const retryRef = useRef<(() => void) | null>(null);
    const taxpayerNumber = account?.taxpayerNumber?.trim().toUpperCase() ?? "";

    /** 如果是「未检测到税局登录」错误，弹出登录引导（登录完成后执行 retry）并返回 true；否则返回 false。 */
    const handleLoginError = useCallback((error: unknown, retry?: () => void): boolean => {
        const text = error instanceof Error ? error.message : typeof error === "string" ? error : "";
        if (!isTaxPortalLoginRequired(text)) return false;
        retryRef.current = retry ?? null;
        setOpen(true);
        return true;
    }, []);

    const closeLogin = useCallback(() => {
        retryRef.current = null;
        setOpen(false);
    }, []);

    const handleLoggedIn = useCallback(() => {
        const retry = retryRef.current;
        retryRef.current = null;
        setOpen(false);
        retry?.();
    }, []);

    const loginModal = (
        <TaxPortalLoginModal
            open={open}
            taxpayerNumber={taxpayerNumber}
            region={account?.taxRegion}
            onClose={closeLogin}
            onLoggedIn={handleLoggedIn}
        />
    );

    return { handleLoginError, loginModal };
}
