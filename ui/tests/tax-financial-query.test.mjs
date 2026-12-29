import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";
import ts from "typescript";
import * as reportRows from "../src/lib/tax-report-rows.ts";

function load(name, modules) {
    const source = readFileSync(new URL("../src/lib/" + name + ".ts", import.meta.url), "utf8");
    const { outputText } = ts.transpileModule(source, {
        compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
    });
    const exports = {};
    vm.runInNewContext(outputText, { exports, require: (id) => modules[id] ?? {} });
    return exports;
}

const snapshots = load("tax-browser-snapshots", {});
const report = {
    key: "report", declareKind: "财务报表", status: "已申报", payable: 0, feedback: "独立查询",
    periodStart: "2023-01-01", periodEnd: "2023-12-31", declareDate: "2024-04-16",
};

function fixture(financial, failSync = false) {
    const calls = [];
    function read(dataset, scopes, sync) {
        calls.push([dataset, ...scopes]);
        if (dataset === "financialReports" && sync && failSync) throw new Error("插件版本过低");
        return scopes.flatMap((scope) => {
            const rows = dataset === "financialReports" ? financial[scope] : dataset === "corrections"
                ? [{ ...report, declaredOn: report.declareDate, form: report.declareKind }] : [];
            return rows ? [{ scope, rows, savedAt: "2024-05-01" }] : [];
        });
    }
    const queries = load("tax-browser-queries", {
        "./tax-report-rows": reportRows,
        "./tax-browser-snapshots": {
            ...snapshots,
            readTaxSnapshots: async (_, token, dataset, scopes) => read(dataset, scopes, false),
            syncTaxSnapshots: async (_, token, account, dataset, scopes) => read(dataset, scopes, true),
        },
    });
    return { calls, ...queries };
}

test("上年年报按次年录入日进入报表，按上年十二月进入申报", async () => {
    const api = fixture({ 2023: [], 2024: [report] });
    const annual = await api.queryTaxReports("test", null, "2024-01-01", "2024-12-31", {});
    assert.equal(annual.rows[0].key, "report");
    const december = await api.queryTaxDeclarations("test", null, "202312", {});
    assert.equal(december.rows[0].key, "report");
    assert.deepEqual(api.calls.filter(([name]) => name === "financialReports"),
        [["financialReports", "2024"], ["financialReports", "2023", "2024"]]);
});

test("同步失败时沿用独立财报快照，确认空结果不被更正清单覆盖", async () => {
    for (const rows of [[], [report]]) {
        const api = fixture({ 2024: rows }, true);
        const result = await api.queryTaxReports("test", null, "2024-01-01", "2024-12-31", {}, true);
        assert.equal(result.rows.length, rows.length);
        assert.match(result.message, /当前显示已保存/);
        assert.equal(api.calls.some(([name]) => name === "corrections"), false);
    }
});

test("跨年缺失部分财报时只补缺失年份，提示不完整", async () => {
    const api = fixture({ 2023: [] });
    const result = await api.queryTaxDeclarations("test", null, "202312", {});
    assert.match(result.rows[0].feedback, /更正/);
    assert.match(result.message, /可能不完整/);
    const empty = await fixture({ 2024: [] }).queryTaxDeclarations("test", null, "202312", {});
    assert.equal(empty.rows.length, 0);
});

test("同日更正只展示新表，按有效申报关联原实缴额，旧快照不变", async () => {
    const current = { ...report, declareKind: "印花税", status: "已更正", feedback: "更正后新产生的申报表（全量模式）", payable: 8.51 };
    const old = { ...current, key: "old", feedback: "被更正的申报表", payable: 8.52 };
    const forms = [old, current];
    const api = load("tax-browser-queries", {
        "./tax-report-rows": reportRows,
        "./tax-browser-snapshots": {
            ...snapshots,
            readTaxSnapshots: async (_, token, dataset, scopes) => scopes.map((scope) => ({
                scope, savedAt: "2024-05-01", rows: dataset === "declarations" ? forms : dataset === "payments"
                    ? [{ ...current, paidOn: current.declareDate, amount: old.payable, project: "印花税", taxKind: "正税" }] : [],
            })),
        },
    });
    const result = await api.queryTaxReports("test", null, "2024-01-01", "2024-12-31", {});
    assert.equal(result.rows.length, 1);
    assert.equal(result.rows[0].payable, current.payable);
    assert.equal(result.rows[0].paidAmount, old.payable);
    assert.equal((await api.queryTaxDeclarations("test", null, "202312", {})).rows.length, 1);
    assert.equal((await api.queryTaxPayables("test", null, "202312", {})).rows.length, 1);
    assert.equal(forms.length, 2);
});
