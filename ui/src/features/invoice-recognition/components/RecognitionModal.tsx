import React, { useCallback, useState } from "react";
import { Modal, Button, Table, Tag, Tabs, Select, Space, Typography, Upload, Alert, Checkbox, Input } from "antd";
import { InboxOutlined } from "@ant-design/icons";
import type { ColumnsType } from "antd/es/table";
import { useInvoiceRecognition } from "../useInvoiceRecognition";
import type { StatusItem, InvoiceStatus, InvoiceDraft, RecognitionIssue } from "../types";
import type { InvoiceDirection } from "../api";

const { Text } = Typography;
const { Dragger } = Upload;

interface RecognitionModalProps {
  open: boolean;
  onClose: () => void;
  accountSetId: string;
  direction: InvoiceDirection;
  onImported?: (result: { created: number }) => void;
}

const STATUS_TAG: Record<InvoiceStatus, { color: string; label: string }> = {
  queued: { color: "default", label: "排队中" },
  parsing: { color: "processing", label: "解析中" },
  validating: { color: "processing", label: "校验中" },
  checking: { color: "processing", label: "查重中" },
  ready: { color: "success", label: "可导入" },
  "needs-review": { color: "warning", label: "待确认" },
  duplicate: { color: "error", label: "已存在" },
  failed: { color: "error", label: "失败" },
  submitting: { color: "processing", label: "提交中" },
  submitted: { color: "success", label: "已导入" },
};

const FILTERS = [
  { key: "all", label: "全部" },
  { key: "ready", label: "可导入" },
  { key: "needs-review", label: "待确认" },
  { key: "duplicate", label: "重复" },
  { key: "failed", label: "失败" },
] as const;

export const RecognitionModal: React.FC<RecognitionModalProps> = ({
  open,
  onClose,
  accountSetId,
  direction,
  onImported,
}) => {
  const [filter, setFilter] = useState<string>("all");
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [editingRow, setEditingRow] = useState<StatusItem | null>(null);

  const {
    items,
    summary,
    processing,
    parseFiles,
    submitSelected,
    updateDraft,
    toggleConfirmation,
    removeItem,
    reset,
  } = useInvoiceRecognition({
    accountSetId,
    direction,
    onComplete: (r) => {
      if (r.created > 0) onImported?.(r);
    },
  });

  const filtered = filter === "all" ? items : items.filter((x) => {
    if (filter === "ready") return x.status === "ready";
    if (filter === "needs-review") return x.status === "needs-review";
    if (filter === "duplicate") return x.status === "duplicate";
    if (filter === "failed") return x.status === "failed";
    return true;
  });

  const handleFiles = useCallback(
    (fileList: File[]) => {
      setSelectedIds(new Set());
      setEditingRow(null);
      parseFiles(fileList);
    },
    [parseFiles],
  );

  const handleDrop = useCallback(
    (info: { fileList: unknown[] }) => {
      const files = (info.fileList as Array<{ originFileObj?: File }>)
        .map((f) => f.originFileObj)
        .filter(Boolean) as File[];
      if (files.length > 0) handleFiles(files);
    },
    [handleFiles],
  );

  const handleSubmit = useCallback(() => {
    if (selectedIds.size === 0) return;
    submitSelected(selectedIds);
  }, [selectedIds, submitSelected]);

  const toggleSelect = useCallback((clientId: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(clientId)) next.delete(clientId);
      else next.add(clientId);
      return next;
    });
  }, []);

  const selectAllSubmittable = useCallback(() => {
    // 设计 §3：默认只勾选校验通过（可导入）且预检无冲突的票；待确认票须逐票处理，不随全选批量提交。
    const submittable = items
      .filter((x) => x.status === "ready")
      .map((x) => x.draft.clientId);
    setSelectedIds(new Set(submittable));
  }, [items]);

  const handleClose = useCallback(() => {
    reset();
    setSelectedIds(new Set());
    setEditingRow(null);
    onClose();
  }, [reset, onClose]);

  const columns: ColumnsType<StatusItem> = [
    {
      title: "",
      width: 40,
      render: (_, row) => (
        <Checkbox
          checked={selectedIds.has(row.draft.clientId)}
          disabled={row.status === "duplicate" || row.status === "failed" || row.status === "submitted"}
          onChange={() => toggleSelect(row.draft.clientId)}
        />
      ),
    },
    {
      title: "发票号码",
      dataIndex: ["draft", "invoiceNo"],
      width: 180,
      ellipsis: true,
      render: (no: string, row) =>
        row.status !== "failed" ? (
          <Typography.Link onClick={() => setEditingRow(row)}>{no || "(空)"}</Typography.Link>
        ) : (
          <Text type="danger">{no || "(解析失败)"}</Text>
        ),
    },
    {
      title: "开票日期",
      dataIndex: ["draft", "issueDate"],
      width: 110,
    },
    {
      title: "票种",
      dataIndex: ["draft", "invoiceType"],
      width: 150,
      ellipsis: true,
      render: (t: string, row) =>
        row.draft.recognizedBy === "ocr" ? (
          <span>{t || "-"} <Tag color="purple" style={{ marginInlineStart: 4 }}>OCR</Tag></span>
        ) : (t || "-"),
    },
    {
      title: "往来单位",
      render: (_, row) => {
        const partner = direction === 2 ? row.draft.seller.name : row.draft.buyer.name;
        return partner || "-";
      },
      ellipsis: true,
      width: 160,
    },
    {
      title: "价税合计",
      render: (_, row) => row.draft.totals.withTax || "-",
      width: 100,
      align: "right",
    },
    {
      title: "状态",
      dataIndex: "status",
      width: 80,
      render: (s: InvoiceStatus) => {
        const t = STATUS_TAG[s];
        return <Tag color={t.color}>{t.label}</Tag>;
      },
    },
    {
      title: "原因",
      width: 200,
      ellipsis: true,
      render: (_, row) => {
        const issues = row.serverIssues.length > 0
          ? row.serverIssues.map((i) => i.message).join("; ")
          : row.draft.issues.length > 0
            ? row.draft.issues[0].message
            : "";
        return issues || "-";
      },
    },
    {
      title: "操作",
      width: 60,
      render: (_, row) => (
        <Button type="link" size="small" danger onClick={() => removeItem(row.draft.clientId)}>
          移除
        </Button>
      ),
    },
  ];

  if (editingRow) {
    return (
      <Modal
        title="校对发票"
        open={open}
        onCancel={() => setEditingRow(null)}
        width={900}
        footer={null}
      >
        <DraftEditor
          draft={editingRow.draft}
          direction={direction}
          serverIssues={editingRow.serverIssues}
          onChange={(patch) => {
            updateDraft(editingRow.draft.clientId, patch);
            setEditingRow({ ...editingRow, draft: { ...editingRow.draft, ...patch } });
          }}
          onToggleConfirm={(key) => toggleConfirmation(editingRow.draft.clientId, key)}
        />
      </Modal>
    );
  }

  return (
    <Modal
      title="发票文件识别导入"
      open={open}
      onCancel={handleClose}
      width={1000}
      footer={
        <Space>
          <Text type="secondary">
            {summary.totalInvoices > 0
              ? `共 ${summary.totalInvoices} 张，可导入 ${summary.ready}，待确认 ${summary.needsReview}，重复 ${summary.duplicate}，失败 ${summary.failed}`
              : `支持 XML、OFD、PDF、ZIP、JPG、PNG 格式发票`}
          </Text>
          {items.length > 0 && (
            <>
              <Button onClick={selectAllSubmittable} disabled={processing}>全选可导入</Button>
              <Button
                type="primary"
                onClick={handleSubmit}
                disabled={selectedIds.size === 0 || processing}
                loading={processing}
              >
                确认导入 ({selectedIds.size} 张)
              </Button>
            </>
          )}
        </Space>
      }
    >
      {items.length === 0 && !processing ? (
        <Dragger
          multiple
          accept=".pdf,.ofd,.xml,.zip,.jpg,.jpeg,.png"
          showUploadList={false}
          beforeUpload={() => false}
          onChange={handleDrop}
        >
          <p className="ant-upload-drag-icon"><InboxOutlined /></p>
          <p>拖放或点击选择发票文件</p>
          <p className="ant-upload-hint">支持 XML、OFD、PDF（含扫描件本地 OCR）、JPG、PNG（含 ZIP 打包），单次最多 100 个文件</p>
        </Dragger>
      ) : (
        <>
          {processing && <Alert title="正在解析文件..." type="info" showIcon style={{ marginBottom: 12 }} />}
          <Tabs
            activeKey={filter}
            onChange={setFilter}
            size="small"
            items={FILTERS.map((f) => ({
              key: f.key,
              label: `${f.label}${f.key !== "all" ? ` (${items.filter((x) => x.status === f.key).length})` : ` (${items.length})`}`,
            }))}
          />
          <Table<StatusItem>
            rowKey={(r) => r.draft.clientId}
            dataSource={filtered}
            columns={columns}
            size="small"
            pagination={filtered.length > 50 ? { pageSize: 50 } : false}
            scroll={{ y: 400 }}
          />
        </>
      )}
    </Modal>
  );
};

// ─── 内联草稿编辑器 ────────────────────────────────────────────────────────

interface DraftEditorProps {
  draft: InvoiceDraft;
  direction: InvoiceDirection;
  serverIssues: RecognitionIssue[];
  onChange: (patch: Partial<InvoiceDraft>) => void;
  onToggleConfirm: (key: "missingTaxNo" | "taxRounding") => void;
}

const DraftEditor: React.FC<DraftEditorProps> = ({ draft, direction, serverIssues, onChange, onToggleConfirm }) => {
  const partnerLabel = direction === 2 ? "销售方（供应商）" : "购买方（客户）";
  const partner = direction === 2 ? draft.seller : draft.buyer;
  const selfLabel = direction === 2 ? "购买方（本单位）" : "销售方（本单位）";
  const self = direction === 2 ? draft.buyer : draft.seller;

  // 服务端确认类拒绝（field 空 = 税号类；field 含 taxAmount = 尾差类）也要能在校对里勾选，否则失败无门可回。
  const serverTaxNoConfirm = serverIssues.some((i) => i.code === "CONFIRMATION_REQUIRED" && !i.field);
  const serverRoundingConfirm = serverIssues.some(
    (i) => i.code === "CONFIRMATION_REQUIRED" && (i.field ?? "").includes("taxAmount"),
  );
  const draftTaxNoMissing = !draft.buyer.taxNo || !draft.seller.taxNo;

  return (
    <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 16 }}>
      <div>
        <Text strong>票头信息</Text>
        <div style={{ display: "grid", gridTemplateColumns: "120px 1fr", gap: 8, marginTop: 8 }}>
          <Label>发票号码</Label>
          <Input value={draft.invoiceNo} onChange={(e) => onChange({ invoiceNo: e.target.value })} />
          <Label>发票代码</Label>
          <Input value={draft.invoiceCode ?? ""} onChange={(e) => onChange({ invoiceCode: e.target.value || null })} placeholder="数电票留空" />
          <Label>开票日期</Label>
          <Input value={draft.issueDate} onChange={(e) => onChange({ issueDate: e.target.value })} placeholder="YYYY-MM-DD" />
          <Label>票种</Label>
          <Select
            value={draft.invoiceType}
            onChange={(v) => onChange({ invoiceType: v })}
            style={{ width: "100%" }}
            options={[
              { value: "增值税专用发票", label: "增值税专用发票" },
              { value: "增值税普通发票", label: "增值税普通发票" },
            ]}
          />
          <Label>{partnerLabel}</Label>
          <Input value={partner.name} onChange={(e) => onChange(direction === 2 ? { seller: { ...partner, name: e.target.value } } : { buyer: { ...partner, name: e.target.value } })} />
          <Label>对方税号</Label>
          <Input value={partner.taxNo ?? ""} onChange={(e) => onChange(direction === 2 ? { seller: { ...partner, taxNo: e.target.value || null } } : { buyer: { ...partner, taxNo: e.target.value || null } })} />
          <Label>{selfLabel}</Label>
          <Text>{self.name || "-"}</Text>
          <Label>不含税金额</Label>
          <Input value={draft.totals.amount} onChange={(e) => onChange({ totals: { ...draft.totals, amount: e.target.value } })} />
          <Label>税额</Label>
          <Input value={draft.totals.taxAmount} onChange={(e) => onChange({ totals: { ...draft.totals, taxAmount: e.target.value } })} />
          <Label>价税合计</Label>
          <Input value={draft.totals.withTax} onChange={(e) => onChange({ totals: { ...draft.totals, withTax: e.target.value } })} />
          <Label>备注</Label>
          <Input value={draft.remark ?? ""} onChange={(e) => onChange({ remark: e.target.value || null })} />
        </div>

        {(draft.issues.some((i) => i.code === "PARSE_INCOMPLETE" && i.field?.includes("taxAmount")) || serverRoundingConfirm) && (
          <div style={{ marginTop: 8 }}>
            <Checkbox
              checked={draft.confirmations.has("taxRounding")}
              onChange={() => onToggleConfirm("taxRounding")}
            >
              确认保留票面税额（接受单行 1 分 / 累计尾差，票面原值优先）
            </Checkbox>
          </div>
        )}

        {(draftTaxNoMissing || serverTaxNoConfirm) && (
          <div style={{ marginTop: 8 }}>
            <Checkbox
              checked={draft.confirmations.has("missingTaxNo")}
              onChange={() => onToggleConfirm("missingTaxNo")}
            >
              确认买卖双方税号缺失不影响入账，继续导入本票
            </Checkbox>
          </div>
        )}
      </div>

      <div>
        <Text strong>商品明细（{draft.lines.length} 行）</Text>
        <Table
          rowKey={(_, idx) => String(idx)}
          dataSource={draft.lines}
          size="small"
          pagination={false}
          scroll={{ y: 340 }}
          style={{ marginTop: 8 }}
          columns={[
            { title: "#", render: (_, __, i) => i + 1, width: 36 },
            { title: "品名", dataIndex: "goodsName", ellipsis: true, width: 120 },
            { title: "金额", dataIndex: "amount", width: 80, align: "right" as const },
            { title: "税率", dataIndex: "taxRate", width: 50, align: "right" as const },
            { title: "税额", dataIndex: "taxAmount", width: 70, align: "right" as const },
          ]}
        />
      </div>
    </div>
  );
};

function Label({ children }: { children: React.ReactNode }) {
  return <Text type="secondary" style={{ textAlign: "right", lineHeight: "32px" }}>{children}</Text>;
}
