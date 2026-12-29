import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";
import ts from "typescript";

function load(name, modules) {
    const source = readFileSync(new URL("../src/lib/" + name + ".ts", import.meta.url), "utf8");
    const { outputText } = ts.transpileModule(source, {
        compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
    });
    const exports = {};
    vm.runInNewContext(outputText, { exports, require: (id) => modules[id] ?? {} });
    return exports;
}

const regions = load("tax-regions", {});
const login = load("tax-portal-login", { "./tax-regions": regions });

test("识别插件返回的未登录税局文案", () => {
    assert.equal(login.isTaxPortalLoginRequired("请在当前浏览器打开并登录所在地区电子税务局后重试。"), true);
    assert.equal(login.isTaxPortalLoginRequired("请在当前浏览器打开并登录所在地区电子税务局首页后重试。"), true);
    assert.equal(login.isTaxPortalLoginRequired("第 2 段取票失败（2026-01-01 至 2026-06-30）。请在当前浏览器打开并登录所在地区电子税务局后重试。"), true);
});

test("其他报税错误不当作未登录处理", () => {
    assert.equal(login.isTaxPortalLoginRequired("请在当前浏览器登录电子税务局，并确认登录的纳税人与当前云财账套一致。"), false);
    assert.equal(login.isTaxPortalLoginRequired("税局暂时无法完成查询，请在电子税务局核对登录和查询权限。"), false);
    assert.equal(login.isTaxPortalLoginRequired("电子税务局没有返回申报待办，请稍后重试。"), false);
    assert.equal(login.isTaxPortalLoginRequired(""), false);
    assert.equal(login.isTaxPortalLoginRequired(undefined), false);
    assert.equal(login.isTaxPortalLoginRequired({ message: "请在当前浏览器打开并登录所在地区电子税务局后重试。" }), false);
});

test("按账套报税地区给出省份电子税务局入口", () => {
    const zhejiang = login.taxPortalLoginLink("浙江省");
    assert.equal(zhejiang.url, "https://etax.zhejiang.chinatax.gov.cn:8443/loginb/");
    assert.equal(zhejiang.label, "浙江省电子税务局");
    assert.equal(zhejiang.source, "account");
    assert.equal(zhejiang.region, "浙江省");

    const shenzhen = login.taxPortalLoginLink("深圳市");
    assert.equal(shenzhen.url, "https://etax.shenzhen.chinatax.gov.cn:8443/loginb/");
    assert.equal(shenzhen.label, "深圳市电子税务局");

    // 兼容早期账套保存的省份简称。
    assert.equal(login.taxPortalLoginLink("浙江").url, zhejiang.url);
});

test("账套未维护报税地区时按纳税人识别号行政区划推断省份", () => {
    // 91330105…：行政区划码 330105，属于浙江省。
    const inferred = login.taxPortalLoginLink(undefined, "91330105MAG0R8L09G");
    assert.equal(inferred.url, "https://etax.zhejiang.chinatax.gov.cn:8443/loginb/");
    assert.equal(inferred.label, "浙江省电子税务局");
    assert.equal(inferred.region, "浙江省");
    assert.equal(inferred.source, "taxpayer");

    // 计划单列市按行政区划码前四位单独分域：3302 宁波、4403 深圳、3502 厦门。
    assert.equal(login.inferTaxRegionFromTaxpayerNumber("91330203MA2AB0000X"), "宁波市");
    assert.equal(login.inferTaxRegionFromTaxpayerNumber("91440300MA5AB0000X"), "深圳市");
    assert.equal(login.inferTaxRegionFromTaxpayerNumber("91350200MA2AB0000X"), "厦门市");
    // 兵团（6590xx）与新疆其他地区区分。
    assert.equal(login.inferTaxRegionFromTaxpayerNumber("91659001MA2AB0000X"), "新疆生产建设兵团");
    assert.equal(login.inferTaxRegionFromTaxpayerNumber("91650100MA2AB0000X"), "新疆维吾尔自治区");
});

test("纳税人识别号无效时不猜地区，退回全国统一入口", () => {
    for (const taxpayerNumber of [undefined, null, "", "9133010", "AAAAAAAAAAAAAAAAAA", "91330105MAG0R8L09"]) {
        assert.equal(login.inferTaxRegionFromTaxpayerNumber(taxpayerNumber), undefined);
    }
    const link = login.taxPortalLoginLink(undefined, "91330105MAG0R8L09");
    assert.equal(link.url, "https://etax.chinatax.gov.cn/");
    assert.equal(link.label, "电子税务局");
    assert.equal(link.region, undefined);
    assert.equal(link.source, "none");
});

test("账套维护的报税地区优先于纳税人识别号推断", () => {
    // 跨省经营的账套：报税地区维护的是深圳市，不被纳税人识别号（浙江）覆盖。
    const link = login.taxPortalLoginLink("深圳市", "91330105MAG0R8L09G");
    assert.equal(link.url, "https://etax.shenzhen.chinatax.gov.cn:8443/loginb/");
    assert.equal(link.source, "account");
});
