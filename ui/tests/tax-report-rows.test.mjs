import test from "node:test";
import assert from "node:assert/strict";
import { describeTaxKinds } from "../src/lib/tax-kind-display.ts";
import { documentRows, hasCertificateFormat, isDocumentDetail } from "../src/lib/tax-document-rows.ts";
import { historyStart, formatDate } from "../src/lib/tax-format.ts";
import { correctionHistory, comprehensiveFilings, attachPaymentDates, declarationLabel, filingMonth, includeFinancialReports } from "../src/lib/tax-report-rows.ts";

const periodStart = "2024-04-01", periodEnd = "2024-06-30";
const row = { key: "test", declareKind: "增值税及附加税费申报表（小规模纳税人适用）",
    periodStart, periodEnd, declareDate: "2024-07-10", status: "已申报", payable: 42 };
const paid = (over = {}) => ({ project: "增值税", periodStart, periodEnd, amount: 42, taxKind: "正税", paidOn: "2024-07-11", ...over });

test("九项认定补为十二项，真实名称、品目和有效期不变", () => {
    const account = { standard: 2, taxpayerType: 2 };
    const rows = ["增值税", "城市维护建设税", "教育费附加", "地方教育附加", "企业所得税",
        "个人所得税", "印花税", "印花税", "残疾人就业保障金"].map((project, i) => ({
        key: String(i), project, period: i === 5 ? "月" : i >= 7 ? "年" : "季",
        option: "", declareKind: i === 8 ? "原始表名" : "", validFrom: "2023-01-01", items: [{ name: "测试品目" }],
    }));
    const display = describeTaxKinds(rows, account);
    assert.equal(display.length, 12);
    assert.equal(display.filter((item) => item.source === "账套推算").length, 3);
    assert.deepEqual(display.slice(0, 4).map((item) => item.declareKind), Array(4).fill(declarationLabel(row)));
    assert.equal(display[5].declareKind, "居民企业（查账征收）企业所得税年度申报表");
    assert.equal(display[9].declareKind, "财务报表（小企业会计准则）_季报");
    assert.equal(display.at(-1).declareKind, "原始表名");
    assert.equal(display[8].validFrom, "2023-01-01");
    assert.deepEqual(display[8].items, rows[7].items);
    assert.equal(rows[0].declareKind, "");
    assert.equal(describeTaxKinds(display, account).length, 12);
    assert.deepEqual(describeTaxKinds([], account), []);
});

test("季度记录只在截止月出现，作废不列入", () => {
    assert.equal(filingMonth(row, "2024-05-01", "2024-05-31"), false);
    assert.equal(filingMonth(row, "2024-06-01", periodEnd), true);
    assert.equal(filingMonth({ ...row, status: "已作废" }, "2024-06-01", periodEnd), false);
    assert.equal(formatDate(historyStart(new Date(2024, 11, 19))), "2023-10-01");
});

test("更正清单只补财务报表，同日同期间不重复", () => {
    const item = { form: "财务报表报送与信息采集", periodStart, periodEnd, declaredOn: row.declareDate };
    const merged = includeFinancialReports([row], [item, item, { ...item, form: "其他税种" }]);
    assert.equal(merged.length, 2);
    assert.equal(merged[0].declareKind, item.form);
    assert.equal(includeFinancialReports(merged, [item]).length, 2);
});

test("唯一正税匹配才列缴款日期，附加税不能代替增值税", () => {
    assert.equal(attachPaymentDates([row], [paid()])[0].paidOn, "2024-07-11");
    for (const payments of [[], [paid(), paid()], [paid({ amount: 41 })], [paid({ taxKind: "滞纳金" })],
        [paid({ paidOn: "2024-07-05" })], [paid({ project: "城市维护建设税" })]]) {
        assert.equal(attachPaymentDates([row], payments)[0].paidOn, undefined);
    }
    assert.equal(attachPaymentDates([row, { ...row, key: "dup" }], [paid()])[0].paidOn, undefined);
});

test("同票多行先筛所属期，再按分合计，保留晚于所属期的缴款", () => {
    const payments = [paid({ amount: 0.1 }), paid({ amount: 0.2 }), paid({ periodStart: "2023-10-01" })]
        .map((p) => ({ ...p, eTicketNo: "TEST-001" }));
    const result = documentRows(payments, periodStart, periodEnd);
    assert.equal(result.length, 1);
    assert.equal(result[0].amount, 0.3);
    assert.equal(result[0].children.length, 2);
    assert.deepEqual(documentRows([paid()], periodStart, periodEnd), []);
});

test("个税只收当月有效申报，零申报与缺失金额分开", () => {
    const item = { key: "test", period: "2024年2月", formName: "综合所得预扣预缴表",
        declareTime: "2024-03-14 09:30", taxDue: "0.00", declareType: "正常申报" };
    const result = comprehensiveFilings([item, { ...item, taxDue: "-" }, { ...item, declareType: "已作废" },
        { ...item, period: "2024-03" }, { ...item, declareTime: "" }], "202402");
    assert.equal(result.length, 1);
    assert.equal(result[0].periodEnd, "2024-02-29");
    assert.equal(result[0].payable, 0);
    assert.equal(result[0].declareDate, "2024-03-14");
});

test("跨年申报按申报日期入报表，按所属期末月入申报页", () => {
    const quarters = [
        ["2023-10-01", "2023-12-31", "2024-01-11"],
        ["2024-01-01", "2024-03-31", "2024-04-10"],
        ["2024-04-01", "2024-06-30", "2024-07-10"],
        ["2024-07-01", "2024-09-30", "2024-10-09"],
    ];
    const reports = quarters.flatMap(([start, end, date]) =>
        ["增值税", "企业所得税", "印花税"].map((name) => ({
            ...row, key: name + end, declareKind: name, periodStart: start, periodEnd: end, declareDate: date,
        })));
    for (const name of ["印花税", "企业所得税", "残疾人就业保障金"]) {
        reports.push({ ...row, key: name + "年", declareKind: name, periodStart: "2023-01-01",
            periodEnd: "2023-12-31", declareDate: "2024-04-12" });
    }
    const financial = [...quarters, ["2023-01-01", "2023-12-31", "2024-04-12"]]
        .map(([start, end, date]) => ({ form: "财务报表报送与信息采集", periodStart: start, periodEnd: end, declaredOn: date }));
    const annual = includeFinancialReports(reports, financial);
    assert.equal(annual.length, 20);
    assert.equal(annual.filter((item) => item.periodEnd === "2023-12-31").length, 8);
    const filings = comprehensiveFilings([{ key: "m", formName: "综合所得预扣预缴表", period: "2024-09",
        declareTime: "2024-10-09", taxDue: "0.00", declareType: "正常申报" }], "202409");
    assert.equal([...annual, ...filings].filter((item) => filingMonth(item, "2024-09-01", "2024-09-30")).length, 5);
    assert.equal(annual.filter((item) => filingMonth(item, "2024-11-01", "2024-11-30")).length, 0);
});

test("缴款日和入库日独立，旧记录不以缴款日冒充入库日", () => {
    const item = paid({ eTicketNo: "TEST-002", treasuryDate: "2024-07-12" });
    const group = documentRows([item], periodStart, periodEnd)[0];
    assert.equal(group.paidOn, "2024-07-11");
    assert.equal(group.treasuryDate, "2024-07-12");
    assert.equal(group.children[0].treasuryDate, "2024-07-12");
    assert.equal(documentRows([paid({ eTicketNo: "TEST-003" })], periodStart, periodEnd)[0].treasuryDate, undefined);
});

test("印花税同日正税相差一分只关联日期，保留双方金额，拒绝歧义", () => {
    const stamp = { ...row, declareKind: "印花税纳税申报（报告）表", payable: 12.30 };
    const payment = paid({ project: "印花税", amount: 12.31, paidOn: stamp.declareDate });
    const [matched] = attachPaymentDates([stamp], [payment]);
    assert.equal(matched.paidOn, payment.paidOn);
    assert.equal(matched.payable, 12.30);
    assert.equal(matched.paidAmount, 12.31);
    for (const altered of [{ paidOn: "2024-07-11" }, { amount: 12.32 }, { taxKind: "滞纳金" }, { project: "增值税" }]) {
        assert.equal(attachPaymentDates([stamp], [{ ...payment, ...altered }])[0].paidOn, undefined);
    }
    assert.equal(attachPaymentDates([stamp], [payment, payment])[0].paidOn, undefined);
    assert.equal(attachPaymentDates([stamp, { ...stamp, key: "other" }], [payment])[0].paidOn, undefined);
});

test("独立财报按所属期及录入日去重，同日排在税种前，保留来源", () => {
    const report = { ...row, key: "report", declareKind: "财务报表", payable: 0, feedback: "财务报表查询" };
    const backup = { form: "财务报表", periodStart, periodEnd, declaredOn: row.declareDate };
    assert.deepEqual(includeFinancialReports([row], [backup], [report, report]), [report, row]);
    assert.deepEqual(includeFinancialReports([row], [], [{ ...report, payable: 1 }]), [row]);
});

test("文书式明细只用原凭证号及入库日归集，不推断缴款日", () => {
    const item = { voucherNo: "123456", treasuryDate: "2024-09-10", project: "测试", item: "甲", periodStart, periodEnd, amount: 15.30 };
    assert.ok(isDocumentDetail(item));
    assert.equal(isDocumentDetail({ ...item, treasuryDate: "" }), false);
    const [group] = documentRows([item, { ...item, item: "乙", amount: 7.56 }], "2024-01-01", "2024-11-30");
    assert.equal(group.amount, 22.86);
    assert.equal(group.paidOn, "");
    assert.equal(group.treasuryDate, item.treasuryDate);
    assert.equal(group.children.length, 2);
});

test("历史申报只读补充，保留税局原行和办理位置", () => {
    const action = { form: row.declareKind, periodStart, periodEnd, declaredOn: row.declareDate, position: 8, actions: ["更正"] };
    const result = correctionHistory([action], [row, { ...row, declareKind: "财务报表", payable: 0 }]);
    assert.equal(result.length, 2);
    assert.equal(result[0], action);
    assert.deepEqual(result[1].actions, []);
    assert.ok(result[1].position < 0);
});

test("未区分格式的票证仅在全部票证展示", () => {
    assert.equal(hasCertificateFormat({ format: "税收完税证明（非印刷）", name: "税收完税证明" }), false);
    assert.ok(hasCertificateFormat({ format: "表格式", name: "税收完税证明" }));
    assert.ok(hasCertificateFormat({ format: "", name: "税收完税证明（文书式）" }));
});
