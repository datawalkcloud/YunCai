import { useState } from "react";
import { createRoot } from "react-dom/client";
import { Input } from "antd";
import { TaxDeclarationTodos } from "./src/pages/tax/TaxDeclarationTodos";
import { probeExtension } from "./src/lib/tax-extension";
import { queryEnterpriseViaPlugin, readDeclarationTodosViaPlugin } from "./src/lib/plugin-bridge";
import { readTaxKindsViaPlugin, readTaxReportsViaPlugin } from "./src/lib/tax-browser-queries";
function Verify() {
  const [code, setCode] = useState("");
  const [result, setResult] = useState("");
  const [from, setFrom] = useState("2026-01-01");
  const [to, setTo] = useState("2026-12-26");
  const [reportDateField, setReportDateField] = useState("declared");
  const taxpayerNumber = code.trim().toUpperCase();
  async function check(kind: "declarations" | "payments" | "certificates" | "taxKinds") {
    try {
      setResult(`正在验证 ${kind}`);
      const plugin = await probeExtension();
      if (!plugin.extensionId) throw new Error("未检测到插件");
      if (kind === "taxKinds") {
        if (!plugin.taxKindsQuery) throw new Error("请重新加载开发版插件，再刷新此页");
        const result = await readTaxKindsViaPlugin(plugin.extensionId, taxpayerNumber);
        setResult(`税费种认定验证成功，税局 ${result.sourceRowCount ?? 0} 条明细，云财合并为 ${result.rows.length} 条税费种`);
        return;
      }
      const rows = kind === "declarations" && reportDateField === "declared"
        ? await readTaxReportsViaPlugin(plugin.extensionId, taxpayerNumber, from, to)
        : await queryEnterpriseViaPlugin(plugin.extensionId, taxpayerNumber, kind, from, to);
      const field = kind === "declarations" ? (reportDateField === "declared" ? "申报日期" : "税款所属期")
        : kind === "payments" ? "缴款日期" : "开具日期";
      setResult(`${kind} 验证成功，${field} ${from} 至 ${to}，共 ${rows.length} 条`);
    } catch (error) {
      setResult(`${kind} ${error instanceof Error ? error.message : "验证失败"}`);
    }
  }
  return <>
    <h1>云财税局待办联调</h1>
    <label htmlFor="taxpayerNumber">纳税人识别号</label>
    <Input id="taxpayerNumber" value={code} onChange={(e) => setCode(e.target.value)} maxLength={18} autoComplete="off" style={{ margin: "12px 0", width: 250 }} />
    <TaxDeclarationTodos key={taxpayerNumber} taxpayerNumber={taxpayerNumber} read={() => readDeclarationTodosViaPlugin(taxpayerNumber)} />
    <div style={{ margin: "12px 0" }}>
      <label>起始日期 <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label>{" "}
      <label>截止日期 <input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label>
      <label> 历史申报日期口径 <select value={reportDateField} onChange={(e) => setReportDateField(e.target.value)}>
        <option value="declared">申报日期</option>
        <option value="period">税款所属期（单次最多一年）</option>
      </select></label>
      <p>缴款按缴款日期，完税证明按开具日期。</p>
    </div>
    <button onClick={() => void check("declarations")}>验证历史申报</button>{" "}
    <button onClick={() => void check("payments")}>验证缴款查询</button>{" "}
    <button onClick={() => void check("certificates")}>验证完税证明</button>{" "}
    <button onClick={() => void check("taxKinds")}>验证税费种认定</button>
    <p role="status">{result}</p>
  </>;
}
createRoot(document.getElementById("root")!).render(<Verify />);
