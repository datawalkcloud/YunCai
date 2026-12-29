/**
 * 智能报税 · 公司信息弹窗（工作台顶栏「公司税务信息」）。
 *
 * 版式对齐电子税务局的「公司信息」对话框：
 * - 工商/税务登记资料（公司名称、统一信用代码、纳税人资格类型、主管税务机关）平时只读展示，
 *   当前用户是「账套管理员」时可直接在此修改，保存写回账套（与后端 PUT /accountsets/{id}
 *   的 [RequireAccountSetAdmin] 同口径，非管理员一律禁用输入）。
 * - 「登记注册类型」「税务登记日期」由电子税务局返回、账套里没有对应字段，始终只读占位。
 * - 「是否出口企业」「总分支机构类型」是本地视图偏好，按账套存 localStorage，任何登录用户都可改。
 */
import { useEffect, useState, type ReactNode } from "react";

import { App, Button, Input, Modal, Select, Tooltip } from "antd";
import { HelpCircleIcon } from "tdesign-icons-react";

import { useAccountSets } from "@/accountSets/AccountSetsContext";
import { usePermissions } from "@/accountSets/PermissionsContext";
import { useAuth } from "@/auth/AuthContext";
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate";
import { useTaxPortalLogin } from "@/hooks/useTaxPortalLogin";
import { AccountSetsApi } from "@/apis-gen";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { syncTaxCreditGradeFromPlugin } from "@/lib/tax-credit-grade";
import { TAX_REGIONS, toOptions } from "@/lib/tax-regions";
import {
    DEFAULT_TAXPAYER,
    TAXPAYERS,
} from "@/pages/settings/account-sets/account-set-form-data";

import type { AccountSetDto } from "@/api/accountSets";

/** 尚未接入税局取数的字段占位。 */
const NOT_SYNCED = "—";

const EXPORT_OPTIONS = [
    { value: "否", label: "否" },
    { value: "是", label: "是" },
];

const BRANCH_OPTIONS = [
    { value: "非总分机构", label: "非总分机构" },
    { value: "总机构", label: "总机构" },
    { value: "分支机构", label: "分支机构" },
];

interface CompanyInfoSnapshot {
    exportEnterprise: string;
    branchType: string;
}

const DEFAULT_SNAPSHOT: CompanyInfoSnapshot = {
    exportEnterprise: "否",
    branchType: "非总分机构",
};

const storageKey = (accountSetId: string) => `yuncai.tax.company-info.${accountSetId}`;

function loadSnapshot(accountSetId: string): CompanyInfoSnapshot {
    try {
        const raw = window.localStorage.getItem(storageKey(accountSetId));
        if (!raw) return DEFAULT_SNAPSHOT;
        const saved = JSON.parse(raw) as Partial<CompanyInfoSnapshot>;
        return {
            exportEnterprise: EXPORT_OPTIONS.some((o) => o.value === saved.exportEnterprise)
                ? saved.exportEnterprise!
                : DEFAULT_SNAPSHOT.exportEnterprise,
            branchType: BRANCH_OPTIONS.some((o) => o.value === saved.branchType)
                ? saved.branchType!
                : DEFAULT_SNAPSHOT.branchType,
        };
    } catch {
        return DEFAULT_SNAPSHOT;
    }
}

/** 纳税人资格类型：账套里存的是枚举值（1 一般纳税人 / 2 小规模纳税人）。 */
function taxpayerLabel(value?: number): string {
    if (value === 1) return "一般纳税人";
    if (value === 2) return "小规模纳税人";
    return NOT_SYNCED;
}

/** 主管税务机关：账套只保存到省级/计划单列市，展示到对应税务局。 */
function taxAuthority(region?: string | null): string {
    return region ? `国家税务总局${region}税务局` : NOT_SYNCED;
}

/** 表单行：左标签右控件，与税局公司信息对话框的对齐方式一致。 */
function FieldRow({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
    return (
        <div className="flex items-center gap-4">
            <span className="flex w-[150px] shrink-0 items-center justify-end gap-1 text-[13px] text-(--foreground)">
                {hint && (
                    <Tooltip title={hint}>
                        <HelpCircleIcon className="cursor-help text-[13px] text-(--muted-foreground)" />
                    </Tooltip>
                )}
                {label}：
            </span>
            <div className="min-w-0 flex-1">{children}</div>
        </div>
    );
}

export function CompanyInfoModal({
    open,
    accountSet,
    onClose,
}: {
    open: boolean;
    accountSet?: AccountSetDto;
    onClose: () => void;
}) {
    const { message } = App.useApp();
    const { token } = useAuth();
    const { refresh } = useAccountSets();
    // 与后端 PUT /accountsets/{id} 的 [RequireAccountSetAdmin] 同口径：只有账套管理员能改登记资料。
    const { isAdmin } = usePermissions();
    // 纳税信用等级由报税助手从电子税务局首页自动读取，不需要用户填写。
    const gate = useTaxAssistantGate({ requiredCapability: "sharedTaxPortal" });
    /** 未检测到税局登录时弹登录引导，登录完成后自动继续同步。 */
    const { handleLoginError, loginModal } = useTaxPortalLogin(accountSet);
    const accountSetId = accountSet?.id ?? "";

    const [snapshot, setSnapshot] = useState<CompanyInfoSnapshot>(DEFAULT_SNAPSHOT);
    const [companyName, setCompanyName] = useState("");
    const [taxpayerNumber, setTaxpayerNumber] = useState("");
    const [taxpayerType, setTaxpayerType] = useState<number>(DEFAULT_TAXPAYER);
    const [taxRegion, setTaxRegion] = useState<string | undefined>(undefined);
    const [saving, setSaving] = useState(false);
    const [syncing, setSyncing] = useState(false);

    // 每次打开（或账套资料刷新后）按当前账套重新读取，避免残留上一次编辑。
    useEffect(() => {
        if (!open || !accountSetId) return;
        setSnapshot(loadSnapshot(accountSetId));
        setCompanyName(accountSet?.companyName ?? "");
        setTaxpayerNumber(accountSet?.taxpayerNumber ?? "");
        setTaxpayerType(accountSet?.taxpayerType ?? DEFAULT_TAXPAYER);
        setTaxRegion(accountSet?.taxRegion ?? undefined);
    }, [
        open,
        accountSetId,
        accountSet?.companyName,
        accountSet?.taxpayerNumber,
        accountSet?.taxpayerType,
        accountSet?.taxRegion,
    ]);

    const patch = (next: Partial<CompanyInfoSnapshot>) => setSnapshot((prev) => ({ ...prev, ...next }));

    const save = async () => {
        if (accountSetId) {
            window.localStorage.setItem(storageKey(accountSetId), JSON.stringify(snapshot));
        }
        // 非账套管理员：两个下拉只是本地视图偏好，保存即可；登记资料保持只读、不回写。
        if (!isAdmin) {
            message.success("公司信息已保存。");
            return;
        }
        if (!accountSetId) {
            message.info("账套资料正在加载，请稍后重试。");
            return;
        }
        const name = companyName.trim();
        if (!name) {
            message.warning("公司名称不能为空。");
            return;
        }
        setSaving(true);
        try {
            // 更新接口要求整包提交，缺字段会被后端当成默认值，所以先取回完整账套再回填。
            const api = new AccountSetsApi(apiConfig(token));
            const full = await api.accountSetsIdGet({ id: accountSetId });
            await api.accountSetsIdPut({
                id: accountSetId,
                updateAccountSetRequest: {
                    name: full.name,
                    companyName: name,
                    standard: full.standard,
                    taxpayerType,
                    baseCurrency: full.baseCurrency,
                    accountCodingScheme: full.accountCodingScheme,
                    voucherWords: full.voucherWords,
                    taxpayerNumber: taxpayerNumber.trim(),
                    vatRate: full.vatRate,
                    incomeTaxRate: full.incomeTaxRate,
                    taxRegion: taxRegion ?? "",
                    taxLoginType: full.taxLoginType,
                    taxIdentityType: full.taxIdentityType,
                    // 不传税局/个税密码，保持原密文不变。
                },
            });
            refresh();
            message.success("公司信息已保存。");
        } catch (err) {
            message.error(await apiErrorMessage(err, "保存公司信息失败，请稍后重试。"));
        } finally {
            setSaving(false);
        }
    };

    /** 通过报税助手从电子税务局首页读取纳税信用等级并写回账套。 */
    const syncCompanyInfo = async () => {
        if (syncing || !accountSetId) return;
        if (!await gate.ensureConnected()) return;
        setSyncing(true);
        try {
            const grade = await syncTaxCreditGradeFromPlugin(
                accountSetId,
                token,
                accountSet?.taxpayerNumber,
            );
            if (grade) {
                refresh();
                message.success(`已从电子税务局同步纳税信用等级：${grade}级。`);
            } else {
                message.warning("电子税务局首页未展示纳税信用等级，请确认税局已登录后重试。");
            }
        } catch (err) {
            if (handleLoginError(err, () => void syncCompanyInfo())) return;
            message.error(err instanceof Error && err.message ? err.message : "同步纳税信用等级失败，请稍后重试。");
        } finally {
            setSyncing(false);
        }
    };

    return (
        <>
        <Modal
            open={open}
            onCancel={onClose}
            width={900}
            centered
            title="公司信息"
            footer={
                <div className="flex items-center justify-center gap-3">
                    <Button loading={saving} disabled={syncing} onClick={save}>
                        保存
                    </Button>
                    <Button type="primary" loading={syncing} onClick={() => void syncCompanyInfo()}>
                        更新公司信息
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pb-1 pt-2">
                <FieldRow label="公司名称">
                    <Input
                        size="large"
                        disabled={!isAdmin}
                        value={companyName}
                        onChange={(e) => setCompanyName(e.target.value)}
                    />
                </FieldRow>
                <FieldRow label="统一信用代码">
                    <Input
                        size="large"
                        disabled={!isAdmin}
                        value={taxpayerNumber}
                        maxLength={50}
                        onChange={(e) => setTaxpayerNumber(e.target.value)}
                    />
                </FieldRow>
                <FieldRow label="纳税人资格类型">
                    {isAdmin ? (
                        <Select
                            size="large"
                            className="w-full"
                            options={TAXPAYERS}
                            value={taxpayerType}
                            onChange={(value) => setTaxpayerType(value)}
                        />
                    ) : (
                        <Input size="large" disabled value={taxpayerLabel(accountSet?.taxpayerType)} />
                    )}
                </FieldRow>
                <FieldRow label="纳税信用等级" hint="由报税助手从电子税务局首页自动读取，点击「更新公司信息」可重新同步">
                    <Input
                        aria-label="纳税信用等级"
                        size="large"
                        disabled
                        value={accountSet?.taxCreditGrade ? `${accountSet.taxCreditGrade}级` : "未同步"}
                    />
                </FieldRow>
                <FieldRow label="登记注册类型">
                    <Input size="large" disabled value={NOT_SYNCED} />
                </FieldRow>
                <FieldRow label="税务登记日期">
                    <Input size="large" disabled value={NOT_SYNCED} />
                </FieldRow>
                <FieldRow label="主管税务机关">
                    {isAdmin ? (
                        <Select
                            size="large"
                            className="w-full"
                            showSearch
                            allowClear
                            placeholder="请选择"
                            options={toOptions(TAX_REGIONS)}
                            value={taxRegion}
                            onChange={(value) => setTaxRegion(value)}
                        />
                    ) : (
                        <Input size="large" disabled value={taxAuthority(accountSet?.taxRegion)} />
                    )}
                </FieldRow>
                <FieldRow label="是否出口企业" hint="出口企业需先办理出口退（免）税备案，是否出口以电子税务局登记为准。">
                    <Select
                        size="large"
                        className="w-full"
                        options={EXPORT_OPTIONS}
                        value={snapshot.exportEnterprise}
                        onChange={(value) => patch({ exportEnterprise: value })}
                    />
                </FieldRow>
                <FieldRow label="总分支机构类型">
                    <Select
                        size="large"
                        className="w-full"
                        options={BRANCH_OPTIONS}
                        value={snapshot.branchType}
                        onChange={(value) => patch({ branchType: value })}
                    />
                </FieldRow>
            </div>
            <p className="mt-2 text-[12px] leading-5 text-(--muted-foreground)">
                {isAdmin
                    ? "公司名称、统一信用代码、纳税人资格类型、主管税务机关可在此修改并保存到账套；纳税信用等级由报税助手从电子税务局首页自动读取；登记注册类型与税务登记日期由电子税务局返回，完成「一键登录税局」后自动同步。"
                    : "工商/税务登记资料仅账套管理员可修改。纳税信用等级由报税助手从电子税务局首页自动读取；登记注册类型与税务登记日期由电子税务局返回，完成「一键登录税局」后自动同步。"}
            </p>
        </Modal>
        {gate.installModal}
        {loginModal}
        </>
    );
}
