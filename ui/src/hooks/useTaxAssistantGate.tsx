/**
 * 报税助手「操作前置门禁」：把「先确保插件已连接、否则弹安装引导」这段逻辑收在一处，
 * 避免每个报税页各写一套弹窗状态。
 *
 * 用法：
 *   const gate = useTaxAssistantGate();
 *   <Button onClick={async () => { if (!await gate.ensureConnected()) return; ...真实业务... }}>同步</Button>
 *   {gate.installModal}   // 在组件末尾渲染一次
 *
 * 只负责连接检测与安装引导，绝不触发申报 / 缴款等业务动作；ensureConnected 返回 false 时调用方应中止本次操作。
 */
import { useCallback, useState } from "react";
import { useTaxAssistant, type TaxAssistantState } from "./useTaxAssistant";
import type { ExtensionCapability } from "@/lib/tax-extension";
import { TaxAssistantInstallModal } from "@/components/tax/TaxAssistantInstallModal";

export interface TaxAssistantGate extends TaxAssistantState {
    /** 确保插件已连接：未连接时自动弹安装引导并返回 false（调用方据此中止业务操作）。 */
    ensureConnected: () => Promise<boolean>;
    /** 主动打开安装引导弹窗（如底层取数报错时兜底引导）。 */
    openInstall: () => void;
    /** 预接好开关的安装弹窗，渲染一次即可。 */
    installModal: React.ReactNode;
}

export function useTaxAssistantGate(options?: {
    requiredCapability?: ExtensionCapability;
}): TaxAssistantGate {
    const assistant = useTaxAssistant(options);
    const [installOpen, setInstallOpen] = useState(false);

    const ensureConnected = useCallback(async () => {
        let next = assistant.status;
        if (next !== "connected") next = await assistant.recheck();
        if (next !== "connected") {
            setInstallOpen(true);
            return false;
        }
        return true;
    }, [assistant]);

    const openInstall = useCallback(() => setInstallOpen(true), []);

    return {
        ...assistant,
        ensureConnected,
        openInstall,
        installModal: (
            <TaxAssistantInstallModal open={installOpen} onClose={() => setInstallOpen(false)} assistant={assistant} />
        ),
    };
}
