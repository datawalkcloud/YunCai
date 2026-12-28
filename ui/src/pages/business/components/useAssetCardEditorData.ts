import { useEffect, useState } from "react";
import { AccountsApi, AssistItemsApi, FixedAssetsApi, type FixedAssetVoucherSettingDto } from "@/apis-gen";
import { faV2Api } from "@/api/fixed-assets-v2";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";

type Option = { value: string; label: string };
type AccountOption = Option & { direction: number };

interface EditorData {
    v2: boolean;
    accountOptions: AccountOption[];
    vendorOptions: Option[];
    departmentOptions: Option[];
    projectOptions: Option[];
    voucherSetting: FixedAssetVoucherSettingDto | null;
}

const emptyData: EditorData = {
    v2: false,
    accountOptions: [],
    vendorOptions: [],
    departmentOptions: [],
    projectOptions: [],
    voucherSetting: null,
};

export function useAssetCardEditorData(open: boolean, accountSetId: string, token: string | null, period: number) {
    const [result, setResult] = useState<{ accountSetId: string; data?: EditorData; error?: string; notice?: string }>();

    useEffect(() => {
        if (!open || !accountSetId || !token) return;
        const controller = new AbortController();
        const init = { signal: controller.signal };
        setResult(undefined);
        const accounts = new AccountsApi(apiConfig(token));
        const assists = new AssistItemsApi(apiConfig(token));
        const assets = new FixedAssetsApi(apiConfig(token));
        void Promise.allSettled([
            faV2Api(token).accountsetsAccountSetIdFixedassetsV2WorkbenchGet({ accountSetId, period }, init),
            accounts.accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true }, init),
            assists.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type: 2 }, init),
            assists.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type: 4 }, init),
            assists.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type: 5 }, init),
            assets.accountsetsAccountSetIdFixedassetsVoucherSettingGet({ accountSetId }, init),
        ]).then(async ([book, accountResult, vendorResult, deptResult, projectResult, setting]) => {
            if (controller.signal.aborted) return;
            if (book.status === "rejected" || (book.value.openingConfirmed && accountResult.status === "rejected")) {
                const reason = book.status === "rejected" ? book.reason : accountResult.status === "rejected" ? accountResult.reason : null;
                const error = await apiErrorMessage(reason, "加载资产账簿或会计科目失败");
                if (!controller.signal.aborted) setResult({ accountSetId, error });
                return;
            }
            const toOptions = (res: typeof vendorResult) => res.status === "fulfilled"
                ? res.value.flatMap((item) => item.id && item.isLeaf && item.isEnabled
                    ? [{ value: item.id, label: [item.code, item.name].filter(Boolean).join(" ") }] : [])
                : [];
            const assistFailed = [vendorResult, deptResult, projectResult].some((r) => r.status === "rejected");
            setResult({
                accountSetId,
                data: {
                    v2: !!book.value.openingConfirmed,
                    accountOptions: accountResult.status === "fulfilled"
                        ? accountResult.value.flatMap((item) => item.id && item.direction != null
                            ? [{ value: item.id, label: [item.code, item.name].filter(Boolean).join(" "), direction: item.direction }] : [])
                        : [],
                    vendorOptions: toOptions(vendorResult),
                    departmentOptions: toOptions(deptResult),
                    projectOptions: toOptions(projectResult),
                    voucherSetting: setting.status === "fulfilled" ? setting.value : null,
                },
                notice: assistFailed ? "未能完整加载辅助核算档案，请核对辅助核算启用状态或查看权限。" : undefined,
            });
        });
        return () => controller.abort();
    }, [open, accountSetId, token, period]);

    const current = result?.accountSetId === accountSetId ? result : undefined;
    return {
        ...emptyData,
        ...current?.data,
        loading: open && !current,
        blocked: open && !current?.data,
        error: current?.error,
        notice: current?.notice,
    };
}
