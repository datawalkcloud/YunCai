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
