/**
 * 复刻区资金模块：
 * 现金/银行日记账（行内编辑网格 + 生成凭证交互链路）、票据管理（按期间查询 / 新增 / 删除已接后端）、
 * 资金报表（六页签汇总）、核对总账、收支类别（收入/支出 + 新增表单）、账户设置（现金/银行存款，启停用/编辑/删除/新增已接后端）。
 * 视觉遵循全站统一风格（云财蓝）：主色 #273cf3、白卡 + slate 灰阶文字、收入 #10b981 / 支出与错误 #ef4444。
 */
import { useCallback, useEffect, useState } from "react";
import { Alert, Form, Input, InputNumber, Popconfirm, Select as AntSelect } from "antd";
import type { FormInstance } from "antd";
import { useAuth } from "@/auth/AuthContext";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { BankSelectField, HANGZHOU_BANK_CODE } from "@/components/funds-bank-select";
import { ImportDialog } from "@/components/import-dialog";
import { JournalLedgerPage } from "@/pages/funds/journal-ledger";
import { BillLedgerPage } from "@/pages/funds/bill-ledger";
import {
    Btn,
    Dialog,
    EmptyTip,
    FakeInput,
    LinkAction,
    Page,
    Pager,
    RefreshIcon,
    StateBar,
    Table,
    TextInput,
    Toast,
    Toggle,
    ToolRow,
    WipBtn,
} from "./components/ui";
import type { Col, Row } from "./components/ui";
import { JournalsApi, AccountsApi, type JournalAccountImportResultDto, type JournalListItemDto, type AccountDto } from "@/apis-gen";

/** 资金账户（日记账）列表数据 Hook（供账户设置页使用）。 */
function useJournals() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [journals, setJournals] = useState<JournalListItemDto[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const reload = useCallback(async () => {
        if (!accountSetId) {
            setLoading(false);
            return;
        }
        setLoading(true);
        try {
            setJournals(await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsGet({ accountSetId }));
            setError(null);
        } catch (err) {
            setError(await apiErrorMessage(err, "加载资金账户失败。"));
        } finally {
            setLoading(false);
        }
    }, [accountSetId, token]);

    useEffect(() => {
        void reload();
    }, [reload]);

    return { journals, loading, error, reload };
}

/* ---------- 现金/银行日记账：账页见 @/pages/funds/journal-ledger（与现金日记账共用） ---------- */

/** 银行日记账。journalType=2 是本页的固定语义（2 = 银行存款类日记账）。 */
export function DepositJournal() {
    return <JournalLedgerPage journalType={2} seqPrefix="2-001" />;
}


/* ---------- 票据管理：账页见 @/pages/funds/bill-ledger（「票据台账」） ---------- */

/** 票据管理（票据台账）。 */
export function Draft() {
    return <BillLedgerPage />;
}

/* ---------- 账户设置（现金/银行存款，启停用/编辑/删除/新增已接后端） ---------- */

const CURRENCIES = ["人民币", "美元", "欧元", "港币", "日元", "英镑"];

/** 按账户类型筛选可绑定的末级货币资金科目（1=现金 1001 开头，2=银行存款 1002 / 1012 开头，即其他货币资金）。 */
function subjectOptionsOf(accounts: AccountDto[], type: number) {
    const prefixes = type === 2 ? ["1002", "1012"] : ["1001"];
    return accounts
        .filter((a) => prefixes.some((p) => a.code?.startsWith(p)))
        .map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` }));
}

/** 账户新增/编辑共用的表单字段（编码 / 名称 / 币别 / 会计科目 / 期初余额 / 开户行·账号）。 */
function AccountFormFields({
    form,
    accounts,
    type,
    hideBank,
    accountReadOnly,
    subjectText,
}: {
    form: FormInstance;
    accounts: AccountDto[];
    type: number;
    hideBank?: boolean;
    accountReadOnly?: boolean;
    /** 只读态直接展示的已绑定科目文本（编辑态账户科目不可改，用列表已知的编码+名称，避免反查失败显示「—」）。 */
    subjectText?: string;
}) {
    const accountId = Form.useWatch("accountId", form);
    const currentSubject = accounts.find((a) => a.id === accountId);
    return (
        <Form
            form={form}
            layout="horizontal"
            labelAlign="right"
            labelCol={{ style: { width: 80 } }}
            wrapperCol={{ style: { flex: 1 } }}
            className="px-1 text-[13px] text-(--foreground)"
        >
            <Form.Item label="编码" name="code">
                <Input placeholder="留空自动生成" />
            </Form.Item>
            <Form.Item label="名称" name="name" rules={[{ required: true, whitespace: true, message: "请填写账户名称" }]}>
                <Input />
            </Form.Item>
            <Form.Item label="币别" name="currency">
                <AntSelect options={CURRENCIES.map((v) => ({ value: v, label: v }))} />
            </Form.Item>
            <Form.Item label="会计科目" extra={accountReadOnly ? "该账户已有流水，绑定的会计科目不可更改" : undefined}>
                {accountReadOnly ? (
                    <FakeInput className="w-full" text={subjectText || (currentSubject ? `${currentSubject.code} ${currentSubject.name}` : "—")} />
                ) : (
                    <Form.Item name="accountId" noStyle>
                        <AntSelect
                            options={[{ value: "", label: "（不指定，自动建明细科目）" }, ...subjectOptionsOf(accounts, type)]}
                        />
                    </Form.Item>
                )}
            </Form.Item>
            <Form.Item label="期初余额" name="openingBalance">
                <InputNumber className="w-full" min={0} controls={false} />
            </Form.Item>
            {!hideBank && (
                <>
                    <BankSelectField />
                    <Form.Item label="开户行" name="bankName">
                        <Input />
                    </Form.Item>
                    <Form.Item label="银行账号" name="bankAccountNo">
                        <Input />
                    </Form.Item>
                </>
            )}
        </Form>
    );
}


export function AccountSettings() {
    const { token } = useAuth();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [tab, setTab] = useState(0);
    const { journals, loading, error, reload } = useJournals();
    const [toast, setToast] = useState<string | null>(null);
    const [keyword, setKeyword] = useState("");
    const [applied, setApplied] = useState("");
    const [editTarget, setEditTarget] = useState<JournalListItemDto | null>(null);
    const [editForm] = Form.useForm();
    const [showAdd, setShowAdd] = useState(false);
    const [addForm] = Form.useForm();
    const [accounts, setAccounts] = useState<AccountDto[]>([]);
    const [importOpen, setImportOpen] = useState(false);
    const [importing, setImporting] = useState(false);
    const [importResult, setImportResult] = useState<JournalAccountImportResultDto | null>(null);

    /** 下载资金账户导入模板（仅表头 + 示例）。 */
    const downloadAccountTemplate = async () => {
        if (!token || !accountSetId) return;
        try {
            const res = await fetch(`/api/accountsets/${accountSetId}/journals/accounts/import-template`, {
                headers: { Authorization: `Bearer ${token}` },
            });
            if (!res.ok) {
                setToast("模板下载失败，请重试。");
                return;
            }
            const url = URL.createObjectURL(await res.blob());
            const a = document.createElement("a");
            a.href = url;
            a.download = "资金账户导入模板.xlsx";
            document.body.appendChild(a);
            a.click();
            a.remove();
            URL.revokeObjectURL(url);
        } catch {
            setToast("模板下载失败，请重试。");
        }
    };

    /** 资金账户批量导入：同名同类型更新，否则新建。 */
    const doImportAccounts = async (file: File) => {
        if (!token || !accountSetId) return;
        setImporting(true);
        try {
            const form = new FormData();
            form.append("file", file);
            const res = await fetch(`/api/accountsets/${accountSetId}/journals/accounts/import`, {
                method: "POST",
                headers: { Authorization: `Bearer ${token}` },
                body: form,
            });
            const body = await res.json().catch(() => null);
            if (!res.ok) {
                const message = body && typeof body === "object" && "message" in body ? String((body as { message?: unknown }).message ?? "") : "";
                setToast(message || `导入失败（HTTP ${res.status}）`);
                return;
            }
            setImportResult(body as JournalAccountImportResultDto);
            setToast(`导入完成：新增 ${body.imported ?? 0} 个，更新 ${body.updated ?? 0} 个`);
            await reload();
        } catch {
            setToast("导入失败，请检查文件格式。");
        } finally {
            setImporting(false);
        }
    };

    // 加载末级货币资金科目（1001 现金 / 1002 银行 / 1012 其他货币资金）供「会计科目」下拉选择。
    useEffect(() => {
        if (!accountSetId) return;
        new AccountsApi(apiConfig(token))
            .accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true })
            .then((list) => setAccounts(list.filter((a) => ["1001", "1002", "1012"].some((p) => a.code?.startsWith(p)))))
            .catch(() => setAccounts([]));
    }, [accountSetId, token]);

    const asJournal = (row: Record<string, unknown>) => row.__j as JournalListItemDto;

    /** 启用 / 停用：PATCH /journals/{id}/enabled。 */
    const toggleEnabled = async (j: JournalListItemDto, enabled: boolean) => {
        if (!token || !accountSetId) return;
        try {
            await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsIdEnabledPatch({
                accountSetId,
                id: j.id ?? "",
                setJournalEnabledRequest: { enabled },
            });
            setToast(enabled ? "账户已启用" : "账户已停用（仅拦截新流水）");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "操作失败"));
        }
    };

    /** 删除资金账户：DELETE /journals/{id}。 */
    const removeJournal = async (j: JournalListItemDto) => {
        if (!token || !accountSetId) return;
        try {
            await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsIdDelete({ accountSetId, id: j.id ?? "" });
            setToast("账户已删除");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "删除失败"));
        }
    };

    const openEdit = (j: JournalListItemDto) => {
        setEditTarget(j);
        editForm.setFieldsValue({
            code: j.code ?? "",
            name: j.name ?? "",
            currency: j.currency ?? "人民币",
            accountId: j.accountId ?? "",
            openingBalance: j.openingBalance ?? 0,
            bankName: j.bankName ?? "",
            bankCode: j.bankCode ?? "",
            bankAccountNo: j.bankAccountNo ?? "",
        });
    };

    /** 保存编辑（编码/名称/币别/科目/期初/开户行/银行账号）：PUT /journals/{id}。 */
    const saveEdit = async () => {
        if (!token || !accountSetId || !editTarget) return;
        const v = await editForm.validateFields().catch(() => null);
        if (!v) return;
        try {
            await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsIdPut({
                accountSetId,
                id: editTarget.id ?? "",
                updateJournalRequest: {
                    name: String(v.name).trim(),
                    code: String(v.code ?? "").trim() || null,
                    currency: String(v.currency ?? "").trim() || null,
                    accountId: v.accountId ? v.accountId : null,
                    openingBalance: Number(v.openingBalance) || 0,
                    bankCode: editTarget.type === 2 ? String(v.bankCode ?? "") : null,
                    bankName: editTarget.type === 2 ? String(v.bankName ?? "").trim() || null : null,
                    bankAccountNo: editTarget.type === 2 ? String(v.bankAccountNo ?? "").trim() || null : null,
                },
            });
            setEditTarget(null);
            setToast("账户已更新");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "更新失败"));
        }
    };

    /** 新增账户：POST /journals，类型跟随当前页签（现金=1 / 银行=2）。 */
    const createAccount = async () => {
        if (!token || !accountSetId) return;
        const v = await addForm.validateFields().catch(() => null);
        if (!v) return;
        try {
            await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsPost({
                accountSetId,
                createJournalRequest: {
                    name: String(v.name).trim(),
                    type: tab === 0 ? 1 : 2,
                    code: String(v.code ?? "").trim() || null,
                    currency: String(v.currency ?? "").trim() || null,
                    accountId: v.accountId ? v.accountId : null,
                    openingBalance: Number(v.openingBalance) || 0,
                    bankCode: tab === 1 ? String(v.bankCode ?? "") : null,
                    bankName: tab === 1 ? String(v.bankName ?? "").trim() || null : null,
                    bankAccountNo: tab === 1 ? String(v.bankAccountNo ?? "").trim() || null : null,
                },
            });
            setShowAdd(false);
            addForm.resetFields();
            setToast("账户已新增");
            await reload();
        } catch (e) {
            setToast(await apiErrorMessage(e, "新增失败"));
        }
    };

    const kw = applied.trim();
    const accountRows = journals
        .filter((j) => (tab === 0 ? j.type === 1 : j.type === 2))
        .filter((j) => !kw || (j.name ?? "").includes(kw) || (j.accountCode ?? "").includes(kw) || (j.accountName ?? "").includes(kw));
    const rows: Row[] = accountRows.map((j) =>
        tab === 0
            ? {
                  __j: j,
                  code: j.code || "",
                  name: j.name,
                  currency: j.currency || "人民币",
                  opening: j.openingBalance != null ? String(j.openingBalance) : "0",
                  subject: `${j.accountCode ?? ""} ${j.accountName ?? ""}`.trim(),
              }
            : {
                  __j: j,
                  code: j.code || "",
                  name: j.name,
                  bank: j.bankName ?? "",
                  bankNo: j.bankAccountNo ?? "",
                  currency: j.currency || "人民币",
                  opening: j.openingBalance != null ? String(j.openingBalance) : "0",
                  subject: `${j.accountCode ?? ""} ${j.accountName ?? ""}`.trim(),
              },
    );

    const statusCol: Col = {
        key: "status",
        title: "启用状态",
        width: "110px",
        render: (row) => {
            const j = asJournal(row);
            return <Toggle on={j.isEnabled !== false} onClick={() => void toggleEnabled(j, j.isEnabled === false)} />;
        },
    };
    const opsCol: Col = {
        key: "ops",
        title: "操作", fixed: "right",
        width: "150px",
        render: (row) => {
            const j = asJournal(row);
            return (
                <span className="flex items-center gap-2 whitespace-nowrap">
                    <LinkAction onClick={() => openEdit(j)}>编辑</LinkAction>
                    <Popconfirm
                        title={`确定删除账户「${j.name}」吗？`}
                        description="删除后该账户的期初余额与既有流水将一并清除，且不可恢复。"
                        okText="确定"
                        cancelText="取消"
                        onConfirm={() => void removeJournal(j)}
                    >
                        <LinkAction danger>删除</LinkAction>
                    </Popconfirm>
                </span>
            );
        },
    };
    const cols: Col[] =
        tab === 0
            ? [
                  { key: "code", title: "编码", width: "90px" },
                  { key: "name", title: "账户名称", width: "200px" },
                  { key: "currency", title: "币别", width: "110px" },
                  { key: "subject", title: "会计科目", width: "200px" },
                  statusCol,
                  opsCol,
              ]
            : [
                  { key: "code", title: "编码", width: "70px" },
                  { key: "name", title: "账户名称", width: "180px" },
                  { key: "bank", title: "开户行", width: "150px" },
                  { key: "bankNo", title: "银行账号", width: "170px" },
                  { key: "currency", title: "币别", width: "90px" },
                  { key: "subject", title: "会计科目", width: "170px" },
                  statusCol,
                  opsCol,
              ];
    return (
        <Page tabs={["现金", "银行存款"]} active={tab} onTabChange={setTab}>
            <ToolRow
                left={
                    <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                        <div className="flex items-center gap-2">
                            <span className="whitespace-nowrap text-[13px] text-(--muted-foreground)">编码 / 名称</span>
                            <TextInput
                                value={keyword}
                                onChange={setKeyword}
                                placeholder="编码 / 名称"
                                style={{ width: 200 }}
                            />
                        </div>
                        <Btn variant="primary" onClick={() => setApplied(keyword)}>查询</Btn>
                    </div>
                }
                right={
                    <>
                        {tab === 1 && <WipBtn title="预约开户建设中，后端未提供端点">预约开户</WipBtn>}
                        <Btn onClick={() => setImportOpen(true)} disabled={importing}>{importing ? "导入中…" : "导入"}</Btn>
                        <Btn variant="primary" onClick={() => { addForm.setFieldsValue({ code: "", name: "", currency: "人民币", accountId: "", openingBalance: 0, bankName: "", bankAccountNo: "", bankCode: HANGZHOU_BANK_CODE }); setShowAdd(true); }}>新增</Btn>
                        <RefreshIcon onClick={() => void reload()} />
                    </>
                }
            />
            <StateBar loading={loading} error={error} />
            <div className="flex-1 px-4">
                {importResult && (importResult.failures ?? []).length > 0 && (
                    <div className="mb-2">
                        <Alert
                            type="error"
                            showIcon
                            title={`有 ${importResult.failures?.length} 行未导入`}
                            description={
                                <div className="text-[12.5px] leading-5">
                                    {(importResult.failures ?? []).slice(0, 8).map((f, i) => (
                                        <div key={i}>· 第 {f.row} 行「{f.name || "—"}」：{f.reason}</div>
                                    ))}
                                </div>
                            }
                        />
                    </div>
                )}
                <Table cols={cols} rows={rows} empty={<EmptyTip />} />
            </div>
            <Pager total={rows.length} />
            {/* 编辑账户弹窗 */}
            {editTarget && (
                <Dialog
                    title={`编辑账户（${editTarget.type === 2 ? "银行存款" : "现金"}）`}
                    width={520}
                    onClose={() => setEditTarget(null)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" onClick={() => void saveEdit()}>保存</Btn>
                            <Btn onClick={() => setEditTarget(null)}>取消</Btn>
                        </div>
                    }
                >
                    <AccountFormFields
                        form={editForm}
                        accounts={accounts}
                        type={editTarget.type ?? 1}
                        hideBank={editTarget.type !== 2}
                        accountReadOnly={(editTarget.entryCount ?? 0) > 0}
                        subjectText={`${editTarget.accountCode ?? ""} ${editTarget.accountName ?? ""}`.trim()}
                    />
                </Dialog>
            )}
            {/* 新增账户弹窗 */}
            {showAdd && (
                <Dialog
                    title={`新增账户（${tab === 0 ? "现金" : "银行存款"}）`}
                    width={520}
                    onClose={() => setShowAdd(false)}
                    footer={
                        <div className="flex justify-center gap-3">
                            <Btn variant="primary" onClick={() => void createAccount()}>保存</Btn>
                            <Btn onClick={() => setShowAdd(false)}>取消</Btn>
                        </div>
                    }
                >
                    <AccountFormFields form={addForm} accounts={accounts} type={tab === 0 ? 1 : 2} hideBank={tab !== 1} />
                </Dialog>
            )}
            {importOpen && (
                <ImportDialog
                    title="导入资金账户"
                    description="按同一类型下的账户名称匹配：已存在则更新，不存在则新增。"
                    busy={importing}
                    onDownloadTemplate={() => void downloadAccountTemplate()}
                    onImport={(file) => {
                        setImportOpen(false);
                        void doImportAccounts(file);
                    }}
                    onClose={() => setImportOpen(false)}
                />
            )}
            {toast && <Toast text={toast} onClose={() => setToast(null)} />}
        </Page>
    );
}
