import test from "node:test";
import assert from "node:assert/strict";
import { parseEnterpriseRow } from "../src/actions/enterpriseQueryRows.ts";

const record = { zsxmMc: "测试税种", jkrq: "2024-02-28 15:25:00", sjje: "12.35" };
test("缴款和入退库日期同时返回时各自保留", () => {
    const row = parseEnterpriseRow("payments", { ...record, rkrq: "2024-02-29 09:30:00" });
    assert.equal(row.paidOn, "2024-02-28");
    assert.equal(row.treasuryDate, "2024-02-29");
});
test("无入库记录不补日期，错误日期不能写入快照", () => {
    assert.equal(parseEnterpriseRow("payments", record).treasuryDate, undefined);
    assert.throws(() => parseEnterpriseRow("payments", { ...record, rkrq: "2024-02-30" }), /日期/);
});

test("完税证明的入库日、缴款日和开具日分别读取", () => {
    const row = parseEnterpriseRow("certificates", {
        pzhm: "TEST-001", kjje: 10, kjrq: "2024-04-16", rkrq: "2024-04-12", jkrq: "2024-04-11",
    });
    assert.deepEqual([row.issuedOn, row.treasuryDate, row.paidOn], ["2024-04-16", "2024-04-12", "2024-04-11"]);
});
