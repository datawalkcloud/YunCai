import { useCallback, useEffect, useState, type ReactNode } from "react"
import { App, Alert, Button, Drawer, Empty, Spin, Tabs } from "antd"
import {
    Building1Icon,
    CheckCircleFilledIcon,
    CheckIcon,
    CopyIcon,
    EditIcon,
    AddIcon,
    RefreshIcon,
    DeleteIcon,
    TimeIcon,
} from "tdesign-icons-react";
import dayjs from "dayjs"
import { useLocation, useNavigate } from "react-router"

import { useAuth } from "@/auth/AuthContext"
import { useAccountSets, useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { setPath } from "@/accountSets/url-id"
import { AccountSetsApi, type AccountSetDto } from "@/apis-gen"
import { apiConfig, apiConfigWithHeaders, apiErrorMessage } from "@/lib/api-client"
import { useConfirm } from "@/hooks/useConfirm"
import { useStepUp } from "@/lib/step-up"
import { cn } from "@/lib/utils"
import { SectionCard } from "@/components/page/section"
import { StatusPill } from "@/components/page/status-pill"
import { ICON_STYLE } from "@/components/page/styles"
import {
    BasicInfoFields,
    FunctionParamsFields,
    TaxInfoFields,
    type AccountSetFieldsProps,
} from "./account-set-form"
import { ChangeStartPeriodModal } from "./change-start-period-modal"
import { CopyAccountSetModal } from "./copy-account-set-modal"
import {
    FORM_TABS,
    emptyForm,
    formFromDto,
    standardLabel,
    tabOfField,
    taxpayerLabel,
    toCreateRequest,
    validateAccountSet,
    type AccountSetErrors,
    type AccountSetForm,
} from "./account-set-form-data"

/** 卡片内的键值行，替代原嵌套 Row/Col 的两列布局。 */
function KeyValue({ label, children }: { label: string, children: ReactNode }) {
    return (
        <div className="flex items-start justify-between gap-2 text-[12.5px]">
            <span className="shrink-0 text-(--muted-foreground)">{label}</span>
            <span className="min-w-0 text-right text-(--foreground)">{children}</span>
        </div>
    )
}

/** 三页表单共用同一份受控字段集，按页签挑要渲染的那一页。 */
function renderTab(key: string, fields: AccountSetFieldsProps): ReactNode {
    if (key === "function") return <FunctionParamsFields {...fields} />
    if (key === "tax") return <TaxInfoFields {...fields} />
    return <BasicInfoFields {...fields} />
}

export default function AccountSetsPage() {
    const { token } = useAuth()
    const { refresh: refreshAccountSets } = useAccountSets()
    const currentAccountSetId = useCurrentAccountSetId()
    const { confirm, confirmDialog } = useConfirm()
    const { run: withStepUp } = useStepUp()
    const { message } = App.useApp()
    const navigate = useNavigate()
    const location = useLocation()

    const [sets, setSets] = useState<AccountSetDto[]>([])
    const [loading, setLoading] = useState(false)
    const [listError, setListError] = useState<string | null>(null)
    const [busyId, setBusyId] = useState<string | null>(null)

    const [submitting, setSubmitting] = useState(false)
    const [open, setOpen] = useState(false)
    const [editing, setEditing] = useState<AccountSetDto | null>(null)
    const [formValues, setFormValues] = useState<AccountSetForm>(emptyForm)
    const [formErrors, setFormErrors] = useState<AccountSetErrors>({})
    const [activeTab, setActiveTab] = useState<string>("basic")
    // 「修改启用期间」弹窗的目标账套；null 表示关闭。
    const [periodTarget, setPeriodTarget] = useState<AccountSetDto | null>(null)
    // 「复制账套」弹窗的源账套；null 表示关闭。
    const [copyTarget, setCopyTarget] = useState<AccountSetDto | null>(null)

    const load = useCallback(async () => {
        setLoading(true)
        setListError(null)
        try {
            const list = await new AccountSetsApi(apiConfig(token)).accountSetsGet()
            setSets(list)
        } catch (err) {
            setListError(await apiErrorMessage(err, "加载账套失败，请重试。"))
        } finally {
            setLoading(false)
        }
    }, [token])

    useEffect(() => {
        void load()
    }, [load])

    // 从账套切换器「添加账套」入口进来时（路由 state.create），落地即打开新增抽屉，并清掉一次性标记。
    useEffect(() => {
        if (!(location.state as { create?: boolean } | null)?.create) return
        openCreate()
        navigate(location.pathname, { replace: true, state: null })
        // openCreate / navigate / location.pathname 稳定，仅在 create 标记出现时触发一次。
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [location.state])

    /** 整体预填表单，对应原 setFieldsValue。 */
    function fillForm(next: AccountSetForm) {
        setFormValues(next)
        setFormErrors({})
        setActiveTab("basic")
    }

    /** 改单个字段，对应原控件的 onChange；已有错误时即时重算。 */
    function setFormValue<K extends keyof AccountSetForm>(key: K, value: AccountSetForm[K]) {
        const next: AccountSetForm = { ...formValues, [key]: value }
        setFormValues(next)
        if (Object.keys(formErrors).length > 0) setFormErrors(validateAccountSet(next, !!editing))
    }

    /** 提交前校验：有错时把抽屉切到出错字段所在的页签，避免改了 A 页看不见 B 页的红字。 */
    function checkForm() {
        const next = validateAccountSet(formValues, !!editing)
        setFormErrors(next)
        const first = Object.keys(next)[0] as keyof AccountSetForm | undefined
        if (first) setActiveTab(tabOfField(first))
        return !first
    }

    async function setCurrent(id?: string) {
        if (!id || busyId) return
        setBusyId(id)
        setListError(null)
        try {
            await new AccountSetsApi(apiConfig(token)).accountSetsIdCurrentPost({ id })
            refreshAccountSets()
            navigate(setPath(id, "/settings/account-sets"), { replace: true })
        } catch (err) {
            setListError(await apiErrorMessage(err, "设为当前账套失败，请重试。"))
        } finally {
            setBusyId(null)
        }
    }

    /** 删除账套（连同其下全部数据）；删的是当前账套时跳到剩下的第一套。 */
    async function removeSet(set: AccountSetDto) {
        if (!set.id || busyId) return
        const id = set.id
        const name = set.name ?? ""
        if (!(await confirm(
            "删除后会一并清除该账套的科目、凭证、账簿、资金、发票、工资、资产、档案等全部数据，且无法恢复。",
            { title: `删除账套「${name}」`, confirmText: "删除", requireText: name },
        ))) return
        setBusyId(set.id)
        setListError(null)
        try {
            await withStepUp((h) =>
                new AccountSetsApi(apiConfigWithHeaders(token, h)).accountSetsIdDelete({ id }),
            )
            message.success(`账套「${name}」已删除`)
            await load()
            refreshAccountSets()
            if (currentAccountSetId === set.id) {
                const next = sets.find((s) => s.id !== set.id)
                navigate(next?.id ? setPath(next.id, "/settings/account-sets") : "/app", { replace: true })
            }
        } catch (err) {
            message.error(await apiErrorMessage(err, "删除账套失败，请重试。"))
        } finally {
            setBusyId(null)
        }
    }

    function openCreate() {
        setEditing(null)
        fillForm({ ...emptyForm(), startPeriod: dayjs().toDate() })
        setOpen(true)
    }

    function openEdit(set: AccountSetDto) {
        setEditing(set)
        fillForm(formFromDto(set))
        setOpen(true)
    }

    async function saveSet() {
        if (!checkForm()) return
        const values = formValues
        const period = values.startPeriod
        if (!period) return
        setSubmitting(true)
        setListError(null)
        try {
            const api = new AccountSetsApi(apiConfig(token))
            if (editing) {
                // 编辑：三页字段一次提交，未改动的密码不传即保持原值。
                await api.accountSetsIdPut({
                    id: editing.id!,
                    updateAccountSetRequest: {
                        name: values.name.trim(),
                        companyName: values.company.trim(),
                        standard: values.standard,
                        taxpayerType: values.taxpayer,
                        baseCurrency: values.currency.trim() || "人民币",
                        accountCodingScheme: values.codingScheme?.trim() || undefined,
                        assetsModuleEnabled: values.assetsEnabled,
                        fundsModuleEnabled: values.fundsEnabled,
                        balanceAssistScope: values.balanceAssistScope,
                        unitDecimalPlaces: values.unitDecimals,
                        taxpayerNumber: values.taxpayerNumber?.trim() || undefined,
                        vatRate: values.vatRate ?? undefined,
                        incomeTaxRate: values.incomeTaxRate ?? undefined,
                        cityBuildTaxRate: values.cityBuildTaxRate ?? undefined,
                        educationSurchargeRate: values.educationSurchargeRate ?? undefined,
                        localEducationSurchargeRate: values.localEducationSurchargeRate ?? undefined,
                        isExportEnterprise: values.isExport ?? false,
                        taxRegion: values.taxRegion || undefined,
                        taxLoginType: values.taxLoginType || undefined,
                        taxIdentityType: values.taxIdentityType || undefined,
                        taxLoginAccount: values.taxLoginAccount?.trim() || undefined,
                        // 密码留空表示不修改：已保存的密码不会因为打开过一次编辑抽屉就被清掉。
                        taxLoginPassword: values.taxLoginPassword?.length ? values.taxLoginPassword : undefined,
                        iitChannel: values.iitChannel || undefined,
                        iitLoginType: values.iitLoginType || undefined,
                        iitLoginAccount: values.iitAccount?.trim() || undefined,
                        iitLoginPassword: values.iitPassword?.length ? values.iitPassword : undefined,
                    },
                })
            } else {
                // 新增（含复制）
                await api.accountSetsPost({ createAccountSetRequest: toCreateRequest(values) })
            }
            setOpen(false)
            await load()
            refreshAccountSets()
        } catch (err) {
            setListError(await apiErrorMessage(err, editing ? "更新账套失败，请重试。" : "创建账套失败，请重试。"))
        } finally {
            setSubmitting(false)
        }
    }

    const fields: AccountSetFieldsProps = {
        values: formValues,
        errors: formErrors,
        editing: !!editing,
        // 只有小企业准则账套能切换（升级为企业准则）；企业准则与历史其他准则一律锁定。
        standardLocked: !!editing && editing.standard !== 2,
        onChange: setFormValue,
    }

    return (
        <div className="flex w-full flex-col gap-5">
            <SectionCard
                action={
                    <div className="flex items-center gap-2">
                        <Button
                            icon={loading ? <RefreshIcon className="animate-spin" /> : <RefreshIcon />}
                            disabled={loading}
                            onClick={() => void load()}
                        >
                            刷新
                        </Button>
                        <Button type="primary" icon={<AddIcon />} onClick={openCreate}>
                            新建账套
                        </Button>
                    </div>
                }
                bodyClassName="flex flex-col gap-4"
            >
                {listError && <Alert type="error" showIcon title={listError} />}

                {loading && sets.length === 0 ? (
                    <div className="flex justify-center py-10">
                        <Spin />
                    </div>
                ) : sets.length === 0 ? (
                    <Empty
                        image={<Building1Icon className="text-[40px]" style={ICON_STYLE.placeholder} />}
                        description="暂无账套，点击“新建账套”创建"
                    />
                ) : (
                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-3">
                        {sets.map((set) => (
                            <div
                                key={set.id}
                                className={cn(
                                    // 账套瓦片：白色内容卡内用极浅底色成块，不描边、不投影；「当前」账套靠品牌色内环标识。
                                    "flex flex-col gap-3 rounded-xl bg-(--table-zebra-bg) p-4",
                                    set.id === currentAccountSetId && "ring-1 ring-(--brand-border)",
                                )}
                            >
                                <div className="flex items-start justify-between gap-2">
                                    <div className="flex min-w-0 items-center gap-2">
                                        <div className="flex size-9 shrink-0 items-center justify-center bg-(--brand-soft) text-[20px] text-(--brand)">
                                            <Building1Icon />
                                        </div>
                                        <div className="flex min-w-0 flex-col">
                                            <span className="truncate text-[13px] font-medium text-(--foreground)">{set.name}</span>
                                            <span className="truncate text-[12px] text-(--muted-foreground)">{set.companyName}</span>
                                        </div>
                                    </div>
                                    {set.id === currentAccountSetId && (
                                        <StatusPill tone="green">
                                            <CheckCircleFilledIcon className="text-[12px]" />
                                            当前
                                        </StatusPill>
                                    )}
                                </div>

                                <div className="flex flex-col gap-1">
                                    <KeyValue label="会计准则">{standardLabel(set.standard)}</KeyValue>
                                    <KeyValue label="本位币">{set.baseCurrency}</KeyValue>
                                    <KeyValue label="纳税人性质">{taxpayerLabel(set.taxpayerType)}</KeyValue>
                                    <KeyValue label="纳税人识别号">{set.taxpayerNumber || "—"}</KeyValue>
                                    <KeyValue label="报税地区">{set.taxRegion || "—"}</KeyValue>
                                    <KeyValue label="增值税 / 所得税">{set.vatRate ?? "—"}% / {set.incomeTaxRate ?? "—"}%</KeyValue>
                                    <KeyValue label="附加税（城建 / 教育 / 地方）">
                                        {set.cityBuildTaxRate ?? "—"}% / {set.educationSurchargeRate ?? "—"}% /{" "}
                                        {set.localEducationSurchargeRate ?? "—"}%
                                    </KeyValue>
                                    <KeyValue label="凭证字">{set.voucherWords || "—"}</KeyValue>
                                    <KeyValue label="启用期间">{set.startPeriod}</KeyValue>
                                    <KeyValue label="已结至">{set.closedPeriod || "未结账"}</KeyValue>
                                    <KeyValue label="编码方案">{set.accountCodingScheme ?? "—"}</KeyValue>
                                </div>

                                <div className="mt-auto flex items-center justify-between gap-2 pt-1">
                                    <Button
                                        icon={
                                            busyId === set.id ? (
                                                <RefreshIcon className="animate-spin" />
                                            ) : (
                                                <CheckIcon />
                                            )
                                        }
                                        disabled={set.id === currentAccountSetId || busyId !== null}
                                        onClick={() => void setCurrent(set.id)}
                                    >
                                        {set.id === currentAccountSetId ? "当前账套" : "切换到此账套"}
                                    </Button>
                                    <div className="flex items-center gap-0">
                                        <Button
                                            type="text"
                                            onClick={() => setPeriodTarget(set)}
                                            title="修改启用期间"
                                            icon={<TimeIcon />}
                                        />
                                        <Button
                                            type="text"
                                            onClick={() => openEdit(set)}
                                            title="编辑账套"
                                            icon={<EditIcon />}
                                        />
                                        <Button
                                            type="text"
                                            onClick={() => setCopyTarget(set)}
                                            title="复制账套"
                                            icon={<CopyIcon />}
                                        />
                                        <Button
                                            type="text"
                                            danger
                                            disabled={busyId === set.id}
                                            onClick={() => void removeSet(set)}
                                            title="删除账套"
                                            icon={<DeleteIcon />}
                                        />
                                    </div>
                                </div>
                            </div>
                        ))}
                    </div>
                )}
            </SectionCard>

            {/* 新增 / 编辑账套：编辑态按「基本信息 / 功能参数 / 税务信息」三页组织 */}
            <Drawer
                open={open}
                size={editing ? 700 : 512}
                title={editing ? "编辑账套" : "新增账套"}
                onClose={() => setOpen(false)}
                styles={{ body: { display: "flex", flexDirection: "column" } }}
                footer={
                    <div className="flex justify-end gap-2">
                        <Button onClick={() => setOpen(false)}>取消</Button>
                        <Button type="primary" loading={submitting} onClick={() => void saveSet()}>
                            {editing ? "保存账套" : "创建账套"}
                        </Button>
                    </div>
                }
            >
                {editing ? (
                    <Tabs
                        activeKey={activeTab}
                        onChange={setActiveTab}
                        items={FORM_TABS.map((tab) => ({
                            key: tab.key,
                            label: tab.label,
                            children: renderTab(tab.key, fields),
                        }))}
                    />
                ) : (
                    <div className="pt-1">
                        <BasicInfoFields {...fields} />
                    </div>
                )}
            </Drawer>

            <ChangeStartPeriodModal
                open={!!periodTarget}
                accountSet={periodTarget}
                onClose={() => setPeriodTarget(null)}
                onSaved={() => {
                    void load()
                    refreshAccountSets()
                }}
            />

            <CopyAccountSetModal
                open={!!copyTarget}
                accountSet={copyTarget}
                onClose={() => setCopyTarget(null)}
                onCreated={(targetId, openAfter) => {
                    void load()
                    refreshAccountSets()
                    if (openAfter && targetId) {
                        void (async () => {
                            try {
                                await new AccountSetsApi(apiConfig(token)).accountSetsIdCurrentPost({ id: targetId })
                                refreshAccountSets()
                            } catch {
                                // 设为当前失败不影响进入；路由已带账套标识。
                            }
                            navigate(setPath(targetId, "/app"))
                        })()
                    }
                }}
            />

            {confirmDialog}
        </div>
    )
}
