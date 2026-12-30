import test from "node:test";
import assert from "node:assert/strict";
import { zipSync, strToU8 } from "fflate";
import { readXlsxRows } from "../src/lib/xlsx-read.ts";

/** 用最小 XML 部件拼一个真实 zip 结构的 xlsx。 */
function buildXlsx({ sheetXml, shared = "", relTarget = "worksheets/sheet1.xml", sheetTag = '<sheet name="Sheet1" sheetId="1" r:id="rId1"/>' }) {
    const files = {
        "[Content_Types].xml": strToU8('<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"/>'),
        "xl/workbook.xml": strToU8(`<?xml version="1.0"?><workbook><sheets>${sheetTag}</sheets></workbook>`),
        "xl/_rels/workbook.xml.rels": strToU8(`<Relationships><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="${relTarget}"/></Relationships>`),
        ["xl/" + relTarget]: strToU8(`<?xml version="1.0"?><worksheet><sheetData>${sheetXml}</sheetData></worksheet>`),
    };
    if (shared) files["xl/sharedStrings.xml"] = strToU8(`<sst>${shared}</sst>`);
    return new File([zipSync(files)], "客户档案.xlsx");
}

test("共享字符串 + 数值 + 空列缺口，按列位对齐", async () => {
    const shared = "<si><t>编码</t></si><si><t>名称</t></si><si><t>上级编码</t></si><si><t>阿玛建筑设计事务所（深圳）有限公司</t></si>";
    const sheetXml = [
        '<row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="s"><v>2</v></c><c r="D1" t="s"><v>3</v></c></row>',
        // 编码列被 Excel 存成数字 1，C 列（上级编码）整个缺失，D 列有值。
        '<row r="2"><c r="A2"><v>1</v></c><c r="D2" t="s"><v>3</v></c></row>',
        '<row r="3"><c r="A3"/><c r="B3" t="s"><v>3</v></c></row>',
        "<row r=\"4\"/>",
    ].join("");
    const rows = await readXlsxRows(buildXlsx({ sheetXml, shared }));
    assert.deepEqual(rows, [
        ["编码", "名称", "上级编码", "阿玛建筑设计事务所（深圳）有限公司"],
        ["1", "", "", "阿玛建筑设计事务所（深圳）有限公司"],
        ["", "阿玛建筑设计事务所（深圳）有限公司"],
    ]);
});

test("inlineStr 与 XML 实体还原", async () => {
    const sheetXml =
        '<row r="1"><c r="A1" t="inlineStr"><is><t>编码 &amp; 名&#31216;</t></is></c>' +
        '<c r="B1" t="inlineStr"><is><t>前</t><t>后</t></is></c></row>';
    const rows = await readXlsxRows(buildXlsx({ sheetXml }));
    assert.deepEqual(rows, [["编码 & 名称", "前后"]]);
});

test("首个工作表按 workbook rels 定位，而非固定 sheet1.xml", async () => {
    const rows = await readXlsxRows(
        buildXlsx({
            relTarget: "worksheets/sheetA.xml",
            sheetXml: '<row r="1"><c r="A1" t="inlineStr"><is><t>0001</t></is></c></row>',
        }),
    );
    assert.deepEqual(rows, [["0001"]]);
});

test("旧版 .xls（OLE 复合文件）给出可操作提示", async () => {
    const bytes = new Uint8Array([0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1, 1, 2, 3]);
    await assert.rejects(() => readXlsxRows(new File([bytes], "old.xls")), /另存为 \.xlsx 或 \.csv/);
});

test("损坏 zip 报读取失败而不是崩溃", async () => {
    const junk = new Uint8Array([0x50, 0x4b, 0x03, 0x04, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9]);
    await assert.rejects(() => readXlsxRows(new File([junk], "bad.xlsx")), /无法读取/);
});
