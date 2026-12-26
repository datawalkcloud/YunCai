import type { AccountSetDto, CreateAccountSetRequest } from "@/apis-gen"
import { parseDate } from "@/components/fields/date-fields"
import {
    DEFAULT_TAX_IDENTITY_TYPE,
    DEFAULT_TAX_LOGIN_TYPE,
} from "@/lib/tax-regions"

/**
 * 会计准则枚举值（与后端 AccountingStandard 对应）。每种准则在 preset_accounts 里各有一套默认科目表，
 * 建账时按所选准则预置；报表版式分「小企业会计准则（2011年） / 企业会计准则（2019年） / 其余按企业 2007 口径」三套。
 */
export const STANDARDS: { value: number; label: string }[] = [
    { value: 2, label: "小企业会计准则（2011年）" },
    { value: 5, label: "企业会计准则（2019年）" },
    { value: 4, label: "企业会计准则（2006年）" },
    { value: 1, label: "企业会计准则（2001年）" },
    { value: 3, label: "民间非营利组织会计制度（2004年）" },
    { value: 6, label: "民间非营利组织会计制度（2024年）" },
]

/** 新建账套默认准则：小企业会计准则（同时排在下拉首位）。 */
export const DEFAULT_STANDARD = 2

/**
 * 新建账套默认纳税人性质：小规模纳税人。
 * 客户以小微企业为主，建账后多数无需改；需要时在表单里切到一般纳税人即可。
 * 后端 CreateAccountSetRequest.TaxpayerType 的默认值与此保持一致。
 */
export const DEFAULT_TAXPAYER = 2

/** 纳税人性质枚举值（与后端 TaxpayerType 对应）及其显示名。 */
export const TAXPAYERS: { value: number; label: string }[] = [
    { value: DEFAULT_TAXPAYER, label: "小规模纳税人" },
    { value: 1, label: "一般纳税人" },
]

/** 单价 / 数量 / 汇率小数位的可选档。 */
export const UNIT_DECIMALS = [2, 4, 6, 8]

/** 资产负债表辅助核算余额取值方式（与后端 BalanceAssistScope 对应）。 */
export const BALANCE_ASSIST_SCOPES: { value: number; label: string }[] = [
    { value: 1, label: "仅供应商/客户辅助核算余额参与计算" },
    { value: 2, label: "所有辅助核算余额参与计算" },
]

/** 枚举值 → 显示名，列表卡片与表单共用一份。历史账套的准则已全部下架，读不到就显示占位。 */
export function standardLabel(value?: number): string {
    return STANDARDS.find((s) => s.value === value)?.label ?? "—"
}

export function taxpayerLabel(value?: number): string {
    return TAXPAYERS.find((t) => t.value === value)?.label ?? "—"
}

/** 个税申报渠道：目前服务端只走自然人电子税务局网页端。 */
export const IIT_CHANNELS = ["个税网页端"]

/** 个税登录方式，与后端 iit/login 的两种模式一一对应。 */
export const IIT_LOGIN_TYPES = ["实名账号登录", "扫码登录"]

export const DEFAULT_IIT_CHANNEL = IIT_CHANNELS[0]
export const DEFAULT_IIT_LOGIN_TYPE = IIT_LOGIN_TYPES[0]

/** 科目编码方案格式：每级 1-2 位数字、以 "-" 分隔，最多 10 级。 */
export const CODING_SCHEME_PATTERN = /^\d{1,2}(-\d{1,2}){0,9}$/

/**
 * 新建账套默认科目编码方案：4-3-2-2（一级 4 位、二级 3 位、三级 2 位、四级 2 位）。
 * 与后端 AccountSet.NewAccountSetCodingScheme 一致；不随会计准则切换，建账时固定使用，编辑账套时可在表单里调整。
 */
export const DEFAULT_CODING_SCHEME = "4-3-2-2"

/** 账套表单字段，覆盖「基本信息 / 功能参数 / 税务信息」三页。 */
export interface AccountSetForm {
    name: string
    company: string
    standard: number
    currency: string
    taxpayer: number
    startPeriod?: Date
    codingScheme: string
    // 功能参数
    assetsEnabled: boolean
    fundsEnabled: boolean
    balanceAssistScope: number
    unitDecimals: number
    // 涉税资料与税率
    taxpayerNumber?: string
    vatRate?: number
    incomeTaxRate?: number
    /** 附加税费率（计提税金结转项的基数比例），留空由后端按法定 7 / 3 / 2 处理。 */
    cityBuildTaxRate?: number
    educationSurchargeRate?: number
    localEducationSurchargeRate?: number
    isExport?: boolean
    // 企税申报登录。密码只在用户主动改写时提交，留空表示保持原值。
    taxRegion?: string
    taxLoginType?: string
    taxIdentityType?: string
    taxLoginAccount?: string
    taxLoginPassword?: string
    /** 后端已存有企税密码（密码本身不下发，仅这个布尔值下发）。 */
    taxPasswordSaved?: boolean
    // 个税申报登录
    iitChannel?: string
    iitLoginType?: string
    iitAccount?: string
    iitPassword?: string
    iitPasswordSaved?: boolean
    // 凭证字
    voucherWords?: string
}

/** 表单错误集合。 */
export type AccountSetErrors = Partial<Record<keyof AccountSetForm, string>>

/** 新建账套的初始表单。 */
export function emptyForm(): AccountSetForm {
    return {
        name: "",
        company: "",
        standard: DEFAULT_STANDARD,
        currency: "人民币",
        taxpayer: DEFAULT_TAXPAYER,
        codingScheme: DEFAULT_CODING_SCHEME,
        assetsEnabled: true,
        fundsEnabled: true,
        balanceAssistScope: BALANCE_ASSIST_SCOPES[1].value,
        unitDecimals: 8,
        isExport: false,
        // 新建账套按法定附加税费率登记，创建后可改。
        cityBuildTaxRate: 7,
        educationSurchargeRate: 3,
        localEducationSurchargeRate: 2,
    }
}

/** 用后端账套预填表单。 */
export function formFromDto(set: AccountSetDto): AccountSetForm {
    return {
        ...emptyForm(),
        name: set.name ?? "",
        company: set.companyName ?? "",
        standard: set.standard ?? DEFAULT_STANDARD,
        currency: set.baseCurrency ?? "人民币",
        taxpayer: set.taxpayerType ?? DEFAULT_TAXPAYER,
        startPeriod: set.startPeriod ? parseDate(set.startPeriod) : undefined,
        codingScheme: set.accountCodingScheme ?? DEFAULT_CODING_SCHEME,
        assetsEnabled: set.assetsModuleEnabled ?? true,
        fundsEnabled: set.fundsModuleEnabled ?? true,
        balanceAssistScope: set.balanceAssistScope ?? BALANCE_ASSIST_SCOPES[1].value,
        unitDecimals: set.unitDecimalPlaces ?? 8,
        taxpayerNumber: set.taxpayerNumber ?? "",
        vatRate: set.vatRate,
        incomeTaxRate: set.incomeTaxRate,
        cityBuildTaxRate: set.cityBuildTaxRate,
        educationSurchargeRate: set.educationSurchargeRate,
        localEducationSurchargeRate: set.localEducationSurchargeRate,
        isExport: set.isExportEnterprise ?? false,
        taxRegion: set.taxRegion ?? undefined,
        taxLoginType: set.taxLoginType ?? DEFAULT_TAX_LOGIN_TYPE,
        taxIdentityType: set.taxIdentityType ?? DEFAULT_TAX_IDENTITY_TYPE,
        taxLoginAccount: set.taxLoginAccount ?? "",
        taxLoginPassword: "",
        taxPasswordSaved: set.taxLoginPasswordSet ?? false,
        iitChannel: set.iitChannel ?? DEFAULT_IIT_CHANNEL,
        iitLoginType: set.iitLoginType ?? DEFAULT_IIT_LOGIN_TYPE,
        iitAccount: set.iitLoginAccount ?? "",
        iitPassword: "",
        iitPasswordSaved: set.iitLoginPasswordSet ?? false,
        voucherWords: set.voucherWords ?? "记,收,付,转",
    }
}

/**
 * 表单校验：只有决定账套结构、填错就得重建的字段才拦提交，
 * 税务与登录资料允许留空（一键登录税局时另有提示）。
 * 新建态的账套名称由「公司名称 + 启用年份」自动生成，没有输入口，自然不能因为它拦提交。
 */
export function validateAccountSet(values: AccountSetForm, editing = true): AccountSetErrors {
    const errors: AccountSetErrors = {}
    if (editing && !values.name) errors.name = "请填写账套名称"
    if (!values.company) errors.company = "请填写公司名称"
    if (!values.startPeriod) errors.startPeriod = "请选择启用年月"
    if (!values.codingScheme) {
        errors.codingScheme = "请填写科目编码方案"
    } else if (!CODING_SCHEME_PATTERN.test(values.codingScheme)) {
        errors.codingScheme = "格式须如 4-3-2-2，每级 1-2 位数字，最多 10 级"
    }
    return errors
}

/**
 * 建账时的账套名称：新建态只填公司名称，名称按「公司名称 + 启用年份」自动生成，
 * 同一家公司跨年度各一套也不会撞名；复制账套预填的「（副本）」这类显式名称原样保留。
 */
function accountSetName(values: AccountSetForm): string {
    const explicit = values.name.trim()
    if (explicit) return explicit
    const company = values.company.trim()
    const year = values.startPeriod?.getFullYear()
    return year ? `${company} ${year}` : company
}

/**
 * 表单字段 → 新建账套请求。启用年月拆成后端要的 startYear / startMonth，
 * 本位币固定人民币（外币在「设置 → 币别」维护），附加税费率与税务登录资料创建后再补（后端按法定 7 / 3 / 2 预置）。
 */
export function toCreateRequest(values: AccountSetForm): CreateAccountSetRequest {
    return {
        name: accountSetName(values),
        companyName: values.company.trim(),
        standard: values.standard,
        taxpayerType: values.taxpayer,
        baseCurrency: "人民币",
        startYear: values.startPeriod?.getFullYear(),
        startMonth: values.startPeriod ? values.startPeriod.getMonth() + 1 : undefined,
        accountCodingScheme: values.codingScheme?.trim() || undefined,
    }
}

/** 三个 Tab 的 key。 */
export const FORM_TABS = [
    { key: "basic", label: "基本信息" },
    { key: "function", label: "功能参数" },
    { key: "tax", label: "税务信息" },
] as const

/** 每个 Tab 需要展示哪些错误，切到别的 Tab 时不显示其它 Tab 的红字。 */
const TAB_FIELDS: Record<string, (keyof AccountSetForm)[]> = {
    basic: ["name", "startPeriod", "codingScheme"],
    function: [],
    tax: ["company"],
}

export function tabOfField(field: keyof AccountSetForm): string {
    for (const [tab, fields] of Object.entries(TAB_FIELDS)) {
        if (fields.includes(field)) return tab
    }
    return "basic"
}
