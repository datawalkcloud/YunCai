/**
 * 「未检测到税局登录」的识别与登录入口。
 *
 * 插件在没有任何官方税局标签页时返回「请在当前浏览器打开并登录所在地区电子税务局后重试」。
 * 这条错误不算同步失败，而是引导用户登录的信号：报税同步遇到它时改弹登录引导弹窗，
 * 给出账套所在省份的电子税务局入口，检测到登录完成后自动关闭并继续刚才中断的同步。
 */
import { matchTaxRegion, resolveTaxPortalHomeUrl } from "./tax-regions";

/**
 * 判断错误文案是不是「未检测到已登录税局」。
 * 已安装的旧版插件只回文字、没有错误码，这里按插件固定文案识别（含静默读取的「…电子税务局首页后重试」）。
 */
export function isTaxPortalLoginRequired(message: unknown): boolean {
    return typeof message === "string" && message.includes("打开并登录") && message.includes("电子税务局");
}

/** 纳税人识别号第 3-8 位是行政区划码，前两位定位省份。 */
const PROVINCE_BY_PREFIX: Record<string, string> = {
    "11": "北京市",
    "12": "天津市",
    "13": "河北省",
    "14": "山西省",
    "15": "内蒙古自治区",
    "21": "辽宁省",
    "22": "吉林省",
    "23": "黑龙江省",
    "31": "上海市",
    "32": "江苏省",
    "33": "浙江省",
    "34": "安徽省",
    "35": "福建省",
    "36": "江西省",
    "37": "山东省",
    "41": "河南省",
    "42": "湖北省",
    "43": "湖南省",
    "44": "广东省",
    "45": "广西壮族自治区",
    "46": "海南省",
    "50": "重庆市",
    "51": "四川省",
    "52": "贵州省",
    "53": "云南省",
    "54": "西藏自治区",
    "61": "陕西省",
    "62": "甘肃省",
    "63": "青海省",
    "64": "宁夏回族自治区",
    "65": "新疆维吾尔自治区",
};

/** 计划单列市单独分域，按行政区划码前四位优先匹配。 */
const PLAN_CITY_BY_PREFIX: Record<string, string> = {
    "2102": "大连市",
    "3302": "宁波市",
    "3502": "厦门市",
    "3702": "青岛市",
    "4403": "深圳市",
};

/**
 * 账套未维护报税地区时，按纳税人识别号的行政区划码推断所在省份。
 * 仅识别 18 位统一社会信用代码（第 3-8 位为行政区划码）；推断不出返回 undefined，不猜。
 */
export function inferTaxRegionFromTaxpayerNumber(taxpayerNumber?: string | null): string | undefined {
    const taxpayer = taxpayerNumber?.trim().toUpperCase() ?? "";
    if (!/^[0-9A-Z]{18}$/.test(taxpayer)) return undefined;
    const regionCode = taxpayer.slice(2, 8);
    if (!/^\d{6}$/.test(regionCode)) return undefined;
    const planCity = PLAN_CITY_BY_PREFIX[regionCode.slice(0, 4)];
    if (planCity) return planCity;
    if (regionCode.startsWith("659")) return "新疆生产建设兵团";
    return PROVINCE_BY_PREFIX[regionCode.slice(0, 2)];
}

export interface TaxPortalLoginLink {
    url: string;
    /** 弹窗展示的地区名称，如「浙江省电子税务局」。 */
    label: string;
    /** 最终使用的省级报税地区；推断不出时为 undefined。 */
    region?: string;
    /** 地区来源：账套维护 / 纳税人识别号行政区划 / 未识别。 */
    source: "account" | "taxpayer" | "none";
}

/**
 * 账套所在省份的电子税务局入口。
 * 优先用账套维护的报税地区，其次按纳税人识别号行政区划推断，都识别不出才退回全国统一入口。
 */
export function taxPortalLoginLink(region?: string | null, taxpayerNumber?: string | null): TaxPortalLoginLink {
    const stored = matchTaxRegion(region);
    const inferred = stored ? undefined : inferTaxRegionFromTaxpayerNumber(taxpayerNumber);
    const resolved = stored ?? inferred;
    return {
        url: resolveTaxPortalHomeUrl(resolved),
        label: resolved ? `${resolved}电子税务局` : "电子税务局",
        region: resolved,
        source: stored ? "account" : inferred ? "taxpayer" : "none",
    };
}
