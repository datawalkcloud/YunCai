/**
 * 税局登录资料的候选项，设置页与「一键登录税局」弹窗共用一份。
 *
 * 这些取值都是电子税务局页面上的文案，后端按字符串原样存储（不做本地枚举收敛）：
 * 税局改了叫法只需要动这里，不必跟着改库和迁移。
 */

/** 省级税务局（31 个省自治区直辖市 + 5 个计划单列市 + 新疆兵团），电子税务局按此分域部署。 */
export const TAX_REGIONS = [
    "北京市",
    "天津市",
    "河北省",
    "山西省",
    "内蒙古自治区",
    "辽宁省",
    "吉林省",
    "黑龙江省",
    "上海市",
    "江苏省",
    "浙江省",
    "安徽省",
    "福建省",
    "江西省",
    "山东省",
    "河南省",
    "湖北省",
    "湖南省",
    "广东省",
    "广西壮族自治区",
    "海南省",
    "重庆市",
    "四川省",
    "贵州省",
    "云南省",
    "西藏自治区",
    "陕西省",
    "甘肃省",
    "青海省",
    "宁夏回族自治区",
    "新疆维吾尔自治区",
    "新疆生产建设兵团",
    "大连市",
    "宁波市",
    "厦门市",
    "青岛市",
    "深圳市",
]

/** 只有已知的报税地区才用于选择省级通道。兼容早期账套保存的省市简称。 */
export function matchTaxRegion(value?: string | null): string | undefined {
    const text = value?.normalize("NFKC").replace(/\s/g, "");
    if (!text) return undefined;
    return TAX_REGIONS.find((region) => region === text || region.replace(/(?:省|市|自治区)$/, "") === text);
}

/**
 * 省级电子税务局子域，与后端 `TaxPortalRegions.Subdomains` 同口径（两边共用一套拼接规则）。
 * 后端只在浙江省实机验证过直连取数，其余省份按同一子域规则拼接。
 */
const TAX_PORTAL_SUBDOMAINS: Record<string, string> = {
    北京市: "beijing",
    天津市: "tianjin",
    河北省: "hebei",
    山西省: "shanxi",
    内蒙古自治区: "neimenggu",
    辽宁省: "liaoning",
    吉林省: "jilin",
    黑龙江省: "heilongjiang",
    上海市: "shanghai",
    江苏省: "jiangsu",
    浙江省: "zhejiang",
    安徽省: "anhui",
    福建省: "fujian",
    江西省: "jiangxi",
    山东省: "shandong",
    河南省: "henan",
    湖北省: "hubei",
    湖南省: "hunan",
    广东省: "guangdong",
    广西壮族自治区: "guangxi",
    海南省: "hainan",
    重庆市: "chongqing",
    四川省: "sichuan",
    贵州省: "guizhou",
    云南省: "yunnan",
    西藏自治区: "xizang",
    陕西省: "shaanxi",
    甘肃省: "gansu",
    青海省: "qinghai",
    宁夏回族自治区: "ningxia",
    新疆维吾尔自治区: "xinjiang",
    新疆生产建设兵团: "xinjiangbt",
    大连市: "dalian",
    宁波市: "ningbo",
    厦门市: "xiamen",
    青岛市: "qingdao",
    深圳市: "shenzhen",
}

/**
 * 企业电子税务局「省份后台」（登录 / 首页入口）：按账套维护的报税地区换到对应省份子域，
 * 未识别地区退回全国统一入口。镜像后端 `TaxPortalRegions.ResolveEtaxHomeUrl`。
 */
export function resolveTaxPortalHomeUrl(region?: string | null): string {
    const canonical = matchTaxRegion(region);
    const subdomain = canonical ? TAX_PORTAL_SUBDOMAINS[canonical] : undefined;
    return subdomain
        ? `https://etax.${subdomain}.chinatax.gov.cn:8443/loginb/`
        : "https://etax.chinatax.gov.cn/";
}

/** 登录方式：决定助手打开税局后停在哪个登录页签。只提供企业业务与代理业务两种。 */
export const TAX_LOGIN_TYPES = ["企业业务登录", "代理业务登录"]

/** 身份类型：企业登录时要以哪种身份进入。 */
export const TAX_IDENTITY_TYPES = ["法定代表人", "财务负责人", "办税员", "开票员", "税务代理人"]

export const DEFAULT_TAX_LOGIN_TYPE = TAX_LOGIN_TYPES[0]
export const DEFAULT_TAX_IDENTITY_TYPE = TAX_IDENTITY_TYPES[2]

/** 转成 antd Select 的 options。 */
export function toOptions(values: string[]) {
    return values.map((v) => ({ value: v, label: v }))
}
