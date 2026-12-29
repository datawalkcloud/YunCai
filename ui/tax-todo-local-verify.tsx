import { useState } from "react";
import { createRoot } from "react-dom/client";
import { Input } from "antd";
import dayjs from "dayjs";
import { probeExtension } from "./src/lib/tax-extension";
import { queryEnterpriseViaPlugin, readDeclarationTodosViaPlugin, requestDeclarationCorrection } from "./src/lib/plugin-bridge";
import { isDeclaration, readTaxKindsViaPlugin } from "./src/lib/tax-browser-queries";
import { taxSnapshotYears, taxSnapshotWindow } from "./src/lib/tax-browser-snapshots";
import { requestCertificateIssue } from "./src/lib/certificate-issue";
import { documentRows, isDocumentDetail } from "./src/lib/tax-document-rows";
import { declarationLabel, includeFinancialReports, isCurrentDeclaration } from "./src/lib/tax-report-rows";
function Verify() {
  const [focused, setFocused] = useState(false);
  const [details, setDetails] = useState<string[]>([]);
  const [code, setCode] = useState("");
  const [result, setResult] = useState("");
  const [from, setFrom] = useState(() => dayjs().startOf("year").format("YYYY-MM-DD"));
  const [to, setTo] = useState(() => dayjs().format("YYYY-MM-DD"));
  const [reportDateField, setReportDateField] = useState("declared");
  const taxpayerNumber = code.trim().toUpperCase();
  async function check(kind: "corrections" | "vouchers" | "documents" | "todos" | "declarations" | "payments" | "certificates" | "taxKinds") {
    try {
      setDetails([]);
      setResult(`正在验证 ${kind}`);
      const plugin = await probeExtension();
      if (!plugin.extensionId) throw new Error("未检测到插件");
      if (kind === "corrections") {
        const corrections = await requestDeclarationCorrection(taxpayerNumber, { action: "list", from, to });
        setDetails(corrections.map((r) => [r.form, r.periodStart, r.periodEnd, r.declaredOn, r.amount].join(" ")));
        setResult(`税局更正清单共 ${corrections.length} 条，含财报 ${corrections.filter((r) => r.form.includes("财务报表")).length} 条。`);
        return;
      }
      if (kind === "vouchers") {
        const reply = await requestCertificateIssue(plugin.extensionId, { action: "list", taxpayerNumber, from, to });
        if (!Array.isArray(reply.rows)) throw new Error("未收到表格式列表");
        setResult(`表格式可开具凭证共 ${reply.rows.length} 条。`);
        return;
      }
      if (kind === "documents") {
        if (!plugin.certificateDocuments) throw new Error("请重新加载支持文书式查询的报税助手，刷新页面后重试。");
        const reply = await requestCertificateIssue(plugin.extensionId, { action: "documents", taxpayerNumber, from, to });
        if (!Array.isArray(reply.documents) || !reply.documents.every(isDocumentDetail))
          throw new Error("未收到文书式清单，请重新加载开发版插件。");
        const groups = documentRows(reply.documents, from, to);
        const cents = groups.reduce((sum, item) => sum + Math.round(item.amount * 100), 0);
        setResult(`文书式清单 ${groups.length} 张原凭证，${reply.documents.length} 笔明细，合计 ${(cents / 100).toFixed(2)} 元。`);
        return;
      }
      if (kind === "todos") {
        const todos = await readDeclarationTodosViaPlugin(taxpayerNumber);
        setResult(`税局本期申报待办共 ${todos.length} 条`);
        return;
      }
      if (kind === "taxKinds") {
        if (!plugin.taxKindsQuery) throw new Error("请重新加载开发版插件，再刷新此页");
        const result = await readTaxKindsViaPlugin(plugin.extensionId, taxpayerNumber);
        setResult(`税费种认定验证成功，税局 ${result.sourceRowCount ?? 0} 条明细，云财合并为 ${result.rows.length} 条税费种`);
        return;
      }
      const declared = kind === "declarations" && reportDateField === "declared";
      const years = taxSnapshotYears(from, to, declared);
      if (!years.length) throw new Error("请选择有效区间，包含追溯年度后最多三个自然年。");
      const rows: unknown[] = [];
      for (const year of years) {
        const window = taxSnapshotWindow(year, kind === "declarations");
        const start = declared || window.from > from ? window.from : from;
        const end = declared || window.to < to ? window.to : to;
        if (start <= end) rows.push(...await queryEnterpriseViaPlugin(plugin.extensionId, taxpayerNumber, kind, start, end));
      }
      if (declared) {
        if (!rows.every(isDeclaration)) throw new Error("申报记录格式无效。");
        const forms = Array.from(new Map(rows.filter((row) => isCurrentDeclaration(row) &&
          row.declareDate >= from && row.declareDate <= to).map((row) => [row.key, row])).values());
        setResult(`申报信息 ${forms.length} 条，正在核对财务报表…`);
        try {
          if (!plugin.financialReports) throw new Error("请重新加载支持财务报表查询的报税助手，刷新页面后重试。");
          const reports: unknown[] = [];
          for (const year of taxSnapshotYears(from, to)) {
            const range = taxSnapshotWindow(year);
            reports.push(...await queryEnterpriseViaPlugin(plugin.extensionId, taxpayerNumber, "financialReports",
              range.from > from ? range.from : from, range.to < to ? range.to : to));
          }
          if (!reports.every(isDeclaration)) throw new Error("财务报表格式无效");
          const merged = includeFinancialReports(forms, [], reports);
          setDetails(merged.map((r) => [r.declareDate, declarationLabel(r), r.periodStart, r.periodEnd, r.status, r.payable, r.status === "已更正" ? r.feedback : ""].join(" ")));
          setResult(`申报信息 ${forms.length} 条，补充财务报表 ${merged.length - forms.length} 条，共 ${merged.length} 条。`);
        } catch (error) {
          setResult(`申报信息 ${forms.length} 条，未能核对财务报表。${error instanceof Error ? error.message : ""}`);
        }
        return;
      }
      if (kind === "certificates") {
        setDetails(rows.map((row) => {
          const item = row as Record<string, unknown>;
          return [item.name, item.format, item.issuedOn, item.periodStart, item.periodEnd, item.amount].join(" ");
        }));
      }
      if (kind === "payments") {
        setDetails(rows.map((row) => {
          const item = row as Record<string, unknown>;
          return [item.project, item.taxKind, item.periodStart, item.periodEnd, item.paidOn, item.treasuryDate, item.amount].join(" ");
        }));
      }
      const field = kind === "declarations" ? "税款所属期"
        : kind === "payments" ? "缴款日期" : "开具日期";
      setResult(`${kind} 验证成功，${field} ${from} 至 ${to}，共 ${rows.length} 条`);
    } catch (error) {
      setResult(`${kind} ${error instanceof Error ? error.message : "验证失败"}`);
    }
  }
  return <>
    <h1>云财税局待办联调</h1>
    <label htmlFor="taxpayerNumber">纳税人识别号</label>
    <Input onFocus={() => setFocused(true)} onBlur={() => setFocused(false)} id="taxpayerNumber" value={code} onChange={(e) => setCode(e.target.value)} maxLength={18} autoComplete="off" style={{ margin: "12px 0", width: 250 }} />
    {focused && <span>正在输入纳税人识别号</span>}
    <button onClick={() => void check("todos")}>验证本期待办</button>
    <div style={{ margin: "12px 0" }}>
      <label>起始日期 <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label>{" "}
      <label>截止日期 <input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label>
      <label> 历史申报日期口径 <select value={reportDateField} onChange={(e) => setReportDateField(e.target.value)}>
        <option value="declared">申报日期</option>
        <option value="period">税款所属期</option>
      </select></label>
      <p>缴款按缴款日期，完税证明按开具日期。</p>
    </div>
    <button onClick={() => void check("declarations")}>验证历史申报</button>{" "}
    <button onClick={() => void check("payments")}>验证缴款查询</button>{" "}
    <button onClick={() => void check("certificates")}>验证完税证明</button>{" "}
    <button onClick={() => void check("documents")}>验证文书式明细（按所属期）</button>{" "}
    <button onClick={() => void check("corrections")}>读取更正清单</button>{" "}
    <button onClick={() => void check("vouchers")}>读取表格式清单</button>{" "}
    <button onClick={() => void check("taxKinds")}>验证税费种认定</button>
    <p role="status">{result}</p>
    <ol>{details.map((line, index) => <li key={index}>{line}</li>)}</ol>
  </>;
}
createRoot(document.getElementById("root")!).render(<Verify />);
