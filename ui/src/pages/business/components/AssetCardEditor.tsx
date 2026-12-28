import { useState } from "react";
import { Alert, App, Button, Checkbox, DatePicker, Drawer, Form, Input, InputNumber, Popconfirm, Radio, Select, Upload } from "antd";
import type { FormInstance } from "antd";
import type { Dispatch, SetStateAction } from "react";
import dayjs from "dayjs";
import type { Dayjs } from "dayjs";
import type { FixedAssetCategoryDto, FixedAssetDto, FixedAssetVoucherSettingDto } from "@/apis-gen";
import { fmtAmount } from "@/lib/format";

export interface AssetAllocationFormValue {
    debitAccountId: string;
    percent?: number;
    deptId?: string | null;
    projectId?: string | null;
}

export interface AssetCardFormValues {
    code?: string;
    categoryId: string;
    name: string;
    model?: string;
    dept?: string;
    deptAssistItemIds?: string[];
    location?: string;
    manager?: string;
    occupant?: string;
    startDate: Dayjs;
    originValue: number;
    initialAccumulatedDepreciation?: number | null;
    methodOverride?: number | null;
    monthsOverride?: number | null;
    residualRateOverride?: number | null;
    totalWorkload?: number | null;
    chargeInCurrentPeriod?: boolean;
    acquisitionMethod?: number | null;
    vendorAssistItemId?: string | null;
    remark?: string;
    counterAccountId?: string;
    costAccountId?: string | null;
    accumAccountId?: string | null;
    expenseAccountId?: string | null;
    disposalAccountId?: string | null;
    deptAssistItemId?: string | null;
    projectAssistItemId?: string | null;
    allocations?: AssetAllocationFormValue[];
}

interface NamedOption {
    value: string;
    label: string;
}

interface AccountOption extends NamedOption {
    direction: number;
}

interface AttachmentMeta {
    id: string;
    fileName: string;
}

interface AssetCardEditorProps {
    form: FormInstance<AssetCardFormValues>;
    categories: FixedAssetCategoryDto[];
    methodLabels: Record<number, string>;
    editingCard: FixedAssetDto | null;
    initial: boolean;
    busy: boolean;
    error: string | null;
    onClose: () => void;
    onSave: (values: AssetCardFormValues) => void;
    v2: boolean;
    contextLoading: boolean;
    accountOptions: AccountOption[];
    vendorOptions: NamedOption[];
    departmentOptions: NamedOption[];
    projectOptions: NamedOption[];
    voucherSetting?: FixedAssetVoucherSettingDto | null;
    files: File[];
    onFilesChange: Dispatch<SetStateAction<File[]>>;
    savedAttachments: AttachmentMeta[];
    onDownloadAttachment: (id: string) => void;
    onRemoveAttachment: (id: string) => void;
    attachmentRetryOnly: boolean;
    viewOnly?: boolean;
    notice?: string;
    recordedAt?: Date | null;
}

const WORKLOAD_METHOD = 2;
const DIRECTION_DEBIT = 1;
const DIRECTION_CREDIT = 2;
const MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024;
const fieldGrid = "grid grid-cols-1 gap-x-5 sm:grid-cols-2 xl:grid-cols-3";
const heading = "text-sm font-semibold text-(--foreground)";
const fillWidth = { width: "100%" } as const;
const readonlyClass = "!bg-(--muted)/60 !text-(--muted-foreground)";

const ACQUISITION_METHOD_OPTIONS = [
    { value: 1, label: "购入" },
    { value: 2, label: "自行建造" },
    { value: 3, label: "投资者投入" },
    { value: 4, label: "接受捐赠" },
    { value: 5, label: "其他" },
];

function formatBytes(size: number) {
    if (size >= 1024 * 1024) return `${(size / 1024 / 1024).toFixed(2)} MB`;
    if (size >= 1024) return `${(size / 1024).toFixed(1)} KB`;
    return `${size} B`;
}

export function AssetCardEditor({
    form, categories, methodLabels, editingCard, initial, busy, error, onClose, onSave,
    v2, contextLoading, accountOptions, vendorOptions, departmentOptions, projectOptions,
    voucherSetting, files, onFilesChange, savedAttachments, onDownloadAttachment,
    onRemoveAttachment, attachmentRetryOnly, recordedAt, viewOnly, notice,
}: AssetCardEditorProps) {
    const { message } = App.useApp();
    const [allocationEnabled, setAllocationEnabled] = useState(() => !!form.getFieldValue("allocations")?.length);
    const categoryId = Form.useWatch("categoryId", form);
    const startDate = Form.useWatch("startDate", form);
    const origin = Form.useWatch("originValue", form);
    const method = Form.useWatch("methodOverride", form);
    const rate = Form.useWatch("residualRateOverride", form);
    const accumulated = Form.useWatch("initialAccumulatedDepreciation", form);
    const monthsOverride = Form.useWatch("monthsOverride", form);
    const allocations = Form.useWatch("allocations", form);

    const category = categories.find((item) => item.id === categoryId);
    const editingInitial = editingCard?.isInitial === true;
    const openingMode = initial || editingInitial;
    // 新增卡片（非期初、非编辑）支持使用部门多选，并自动生成折旧费用分摊表。
    const multiDeptMode = !openingMode && !editingCard;
    const effectiveRate = rate ?? category?.residualRate;
    const estimatedResidual = origin != null && effectiveRate != null ? origin * effectiveRate / 100 : null;
    const deduction = editingCard && !editingInitial ? editingCard.accumulatedDepreciation : accumulated;
    const netValue = origin == null ? null : origin - (deduction ?? 0);
    const subject = [category?.subjectCode, category?.subjectName].filter(Boolean).join(" ");
    const categoryMethod = category?.method == null ? undefined : methodLabels[category.method];
    const isIntangible = category?.attrText === "无形资产";
    const isLongTermAmort = category?.attrText === "长期待摊费用";
    const isFixedAsset = !isIntangible && !isLongTermAmort;
    const debitAccounts = accountOptions.filter((item) => item.direction === DIRECTION_DEBIT);
    const creditAccounts = accountOptions.filter((item) => item.direction === DIRECTION_CREDIT);
    const effectiveMethod = method ?? category?.method;
    const monthsTotal = monthsOverride ?? category?.months;
    const estimatedMonthly = effectiveMethod === 1 && monthsTotal && origin != null && estimatedResidual != null
        ? Math.max(0, origin - estimatedResidual) / monthsTotal : null;
    const accumulatedAccount = isIntangible ? voucherSetting?.amortizationAccountText : voucherSetting?.depreciationAccountText;
    const expenseAccount = isFixedAsset ? voucherSetting?.depreciationExpenseAccountText : voucherSetting?.amortizationExpenseAccountText;
    const recordedDate = recordedAt ? dayjs(recordedAt) : null;
    const entryDateText = recordedDate ? recordedDate.format("YYYY-MM-DD")
        : editingCard ? "" : dayjs().format("YYYY-MM-DD");
    const allocationTotal = (allocations ?? []).reduce((sum, item) => sum + (item?.percent ?? 0), 0);
    // 使用部门下拉显示档案名称（去掉编码前缀，多选标签更紧凑）。
    const deptSelectOptions = departmentOptions.map((item) => {
        const space = item.label.indexOf(" ");
        return { value: item.value, label: space > 0 ? item.label.slice(space + 1) : item.label };
    });
    const deptNameOptions = departmentOptions.map((item) => ({ value: item.label, label: item.label }));
    if (editingCard?.dept && !deptNameOptions.some((item) => item.value === editingCard.dept)) {
        deptNameOptions.unshift({ value: editingCard.dept, label: editingCard.dept });
    }

    const readOnlyRow = (label: string, value: string, tooltip?: string, placeholder?: string, required?: boolean) => (
        <Form.Item label={label} tooltip={tooltip} required={required}>
            <Input value={value} placeholder={placeholder ?? "待配置"} readOnly className={readonlyClass} />
        </Form.Item>
    );

    const disabledSelectRow = (label: string, value: string | null | undefined, options: NamedOption[],
        tooltip?: string, placeholder?: string, required?: boolean) => (
        <Form.Item label={label} tooltip={tooltip} required={required}>
            <Select disabled value={value || undefined} options={options} placeholder={placeholder ?? "待配置"} />
        </Form.Item>
    );

    const defaultExpenseAccountId = (fixed: boolean) => (fixed
        ? voucherSetting?.depreciationExpenseAccountId
        : voucherSetting?.amortizationExpenseAccountId) ?? "";

    /** 按已选使用部门重建分摊行：保留同部门旧行的比例 / 费用科目，新部门补默认费用科目；
     * 仅一个部门时比例默认 100，从单部门扩为多部门时清掉自动填的 100，待用户填写各行比例。 */
    const buildAllocationsForDepartments = (ids: string[], existing?: AssetAllocationFormValue[]): AssetAllocationFormValue[] => {
        const fallbackAccount = defaultExpenseAccountId(isFixedAsset);
        const previousMulti = (existing ?? []).length > 1;
        const rows: AssetAllocationFormValue[] = ids.map((id) => {
            const kept = (existing ?? []).find((row) => row?.deptId === id);
            if (!kept) {
                return { debitAccountId: fallbackAccount, deptId: id, projectId: null };
            }
            return ids.length === 1 || previousMulti ? kept : { ...kept, percent: undefined };
        });
        if (rows.length === 1 && rows[0].percent == null) {
            rows[0] = { ...rows[0], percent: 100 };
        }
        return rows;
    };

    const handleDepartmentsChange = (nextIds: string[]) => {
        if (!nextIds.length) {
            setAllocationEnabled(false);
            form.setFieldValue("allocations", undefined);
            return;
        }
        const existing = (form.getFieldValue("allocations") as AssetAllocationFormValue[] | undefined) ?? [];
        setAllocationEnabled(true);
        form.setFieldValue("allocations", buildAllocationsForDepartments(nextIds, existing));
    };

    const toggleAllocation = (checked: boolean) => {
        setAllocationEnabled(checked);
        if (!checked) {
            form.setFieldValue("allocations", undefined);
            return;
        }
        const ids = (form.getFieldValue("deptAssistItemIds") as string[] | undefined) ?? [];
        const existing = (form.getFieldValue("allocations") as AssetAllocationFormValue[] | undefined) ?? [];
        form.setFieldValue("allocations", ids.length
            ? buildAllocationsForDepartments(ids, existing)
            : [{ debitAccountId: "", percent: 100 }]);
    };

    const handleCategoryChange = (nextCategoryId: string) => {
        if (editingCard) return;
        const selected = categories.find((item) => item.id === nextCategoryId);
        if (!selected) return;
        const nextIntangible = selected.attrText === "无形资产";
        const nextLongTerm = selected.attrText === "长期待摊费用";
        const nextFixed = !nextIntangible && !nextLongTerm;
        const patch: Partial<AssetCardFormValues> = {
            methodOverride: selected.method ?? null,
            monthsOverride: selected.months ?? null,
            residualRateOverride: selected.residualRate ?? null,
            // 默认口径：固定资产起用当月不计提（次月起提），无形资产与长期待摊费用录入当期开始摊销。
            chargeInCurrentPeriod: !nextFixed,
        };
        if (v2) {
            patch.costAccountId = selected.subjectAccountId ?? null;
            patch.accumAccountId = nextLongTerm ? null
                : (nextIntangible ? voucherSetting?.amortizationAccountId : voucherSetting?.depreciationAccountId) ?? null;
            if (!allocationEnabled) {
                patch.expenseAccountId = (nextFixed
                    ? voucherSetting?.depreciationExpenseAccountId
                    : voucherSetting?.amortizationExpenseAccountId) ?? null;
            }
            patch.disposalAccountId = nextFixed ? (voucherSetting?.disposalAccountId ?? null) : null;
        }
        // 分摊表里尚未选择费用科目的行，随类别默认费用科目补全。
        const currentAllocations = (form.getFieldValue("allocations") as AssetAllocationFormValue[] | undefined) ?? [];
        const nextDefaultExpense = defaultExpenseAccountId(nextFixed);
        if (currentAllocations.length && nextDefaultExpense) {
            patch.allocations = currentAllocations.map((row) => (row?.debitAccountId ? row
                : { ...row, debitAccountId: nextDefaultExpense }));
        }
        form.setFieldsValue(patch);
    };

    const allocationEditor = (
        <div className="mb-3 sm:col-span-2 xl:col-span-3">
            <div className="mb-2 text-sm font-medium text-(--foreground)">折旧费用分摊表</div>
            <Form.List name="allocations">
                {(fields, { remove }) => (
                    <div className="flex flex-col gap-2">
                        {fields.length > 0 && (
                            <div className={`hidden gap-x-3 rounded-lg bg-(--muted)/50 px-3 py-1.5 text-xs text-(--muted-foreground) xl:grid ${v2
                                ? "xl:grid-cols-[1fr_120px_1fr_1fr_52px]" : "xl:grid-cols-[1fr_120px_1fr_52px]"}`}>
                                <span>使用部门</span>
                                <span>分摊比例</span>
                                <span>折旧费用科目</span>
                                {v2 && <span>项目</span>}
                                <span />
                            </div>
                        )}
                        {fields.map((field) => (
                            <div key={field.key}
                                className={`grid grid-cols-1 items-start gap-x-3 gap-y-1 sm:grid-cols-2 ${v2
                                    ? "xl:grid-cols-[1fr_120px_1fr_1fr_52px]" : "xl:grid-cols-[1fr_120px_1fr_52px]"}`}>
                                <Form.Item name={[field.name, "deptId"]} className="!mb-0"
                                    rules={[{ required: true, message: "请选择使用部门" }]}>
                                    <Select showSearch={{ optionFilterProp: "label" }} placeholder="选择使用部门"
                                        options={deptSelectOptions}
                                        onChange={(value: string) => {
                                            const rows = (form.getFieldValue("allocations") as AssetAllocationFormValue[] | undefined) ?? [];
                                            const ids = Array.from(new Set(rows
                                                .map((row, index) => (index === field.name ? value : row?.deptId))
                                                .filter((id): id is string => !!id)));
                                            form.setFieldValue("deptAssistItemIds", ids);
                                        }} />
                                </Form.Item>
                                <Form.Item name={[field.name, "percent"]} className="!mb-0" rules={[
                                    { required: true, message: "请填写分摊比例" },
                                    { type: "number", min: 0.01, max: 100, message: "比例须在 0 至 100 之间" },
                                ]}>
                                    <InputNumber style={fillWidth} min={0} max={100} precision={2} suffix="%" placeholder="比例" />
                                </Form.Item>
                                <Form.Item name={[field.name, "debitAccountId"]} className="!mb-0"
                                    rules={[{ required: true, message: "请选择折旧费用科目" }]}>
                                    <Select showSearch={{ optionFilterProp: "label" }}
                                        placeholder={isFixedAsset ? "选择折旧费用科目" : "选择摊销费用科目"}
                                        options={debitAccounts} />
                                </Form.Item>
                                {v2 && (
                                    <Form.Item name={[field.name, "projectId"]} className="!mb-0">
                                        <Select allowClear showSearch={{ optionFilterProp: "label" }}
                                            placeholder="选择项目（可选）" options={projectOptions} />
                                    </Form.Item>
                                )}
                                <div className="flex justify-end">
                                    <Button type="link" danger size="small"
                                        disabled={fields.length <= 1 || busy || attachmentRetryOnly}
                                        onClick={() => {
                                            const remaining = ((form.getFieldValue("allocations") as AssetAllocationFormValue[] | undefined) ?? [])
                                                .filter((_, index) => index !== field.name);
                                            remove(field.name);
                                            if (multiDeptMode) {
                                                const ids = Array.from(new Set(remaining.map((row) => row?.deptId)
                                                    .filter((id): id is string => !!id)));
                                                form.setFieldValue("deptAssistItemIds", ids);
                                                if (!ids.length) {
                                                    setAllocationEnabled(false);
                                                    form.setFieldValue("allocations", undefined);
                                                }
                                            }
                                        }}>移除</Button>
                                </div>
                            </div>
                        ))}
                        <div className="flex flex-wrap items-center gap-3">
                            <span className={allocationTotal === 100
                                ? "text-xs text-(--muted-foreground)" : "text-xs text-(--destructive, #d4380d)"}>
                                当前合计 {allocationTotal.toFixed(2)}%（合计须为 100%，保存时由系统复核）
                            </span>
                        </div>
                    </div>
                )}
            </Form.List>
        </div>
    );

    const beforeUpload = (file: File) => {
        if (file.size === 0) {
            message.warning(`文件「${file.name}」内容为空，已忽略`);
            return Upload.LIST_IGNORE;
        }
        if (file.size > MAX_ATTACHMENT_BYTES) {
            message.warning(`文件「${file.name}」超过 10MB，已忽略`);
            return Upload.LIST_IGNORE;
        }
        if (files.some((item) => item.name === file.name && item.size === file.size)) {
            message.warning(`文件「${file.name}」已在上传队列中`);
            return Upload.LIST_IGNORE;
        }
        onFilesChange((current) => current.some((item) => item.name === file.name && item.size === file.size)
            ? current : [...current, file]);
        return Upload.LIST_IGNORE;
    };

    return (
        <Drawer
            title={viewOnly ? "资产卡片" : editingCard ? "编辑资产卡片" : initial ? "录入期初资产卡片" : "新增资产"}
            open
            size="min(980px, 100vw)"
            closable={!busy}
            maskClosable={!busy}
            keyboard={!busy}
            onClose={onClose}
            footer={
                <div className="flex justify-center gap-3">
                    <Button type="primary" loading={busy} disabled={busy || contextLoading || (!!viewOnly && !files.length)}
                        onClick={() => attachmentRetryOnly || viewOnly ? onSave(form.getFieldsValue()) : form.submit()}>
                        {attachmentRetryOnly ? "重试上传" : viewOnly ? "上传附件" : "保存"}
                    </Button>
                    <Button disabled={busy} onClick={onClose}>取消</Button>
                </div>
            }
        >
            {error && <Alert title="保存失败" description={error} type="error" showIcon className="mb-4" />}
            {notice && <Alert title={notice} type="warning" showIcon className="mb-4" />}
            {contextLoading && !error && (
                <Alert title="正在加载科目与辅助档案" description="请稍候，加载完成后可保存。"
                    type="info" showIcon className="mb-4" />
            )}
            {attachmentRetryOnly && (
                <Alert title="卡片信息已保存，附件上传未完成"
                    description="已冻结表单字段，可在下方移除或追加文件后点击「重试上传」。"
                    type="warning" showIcon className="mb-4" />
            )}

            <Form
                form={form}
                layout="horizontal"
                labelCol={{ flex: "136px" }}
                wrapperCol={{ flex: "1 1 0%" }}
                labelAlign="right"
                disabled={busy || attachmentRetryOnly || viewOnly}
                onFinish={onSave}
                className="[&_.ant-form-item]:mb-3.5"
                scrollToFirstError={{ focus: true }}
                autoComplete="off"
            >
                <section aria-labelledby="asset-editor-details">
                    <div className="mb-4 flex items-center justify-between gap-4">
                        <h3 id="asset-editor-details" className={heading}>基本信息</h3>
                        {entryDateText && (
                            <span className="text-xs text-(--muted-foreground)">录入日期：{entryDateText}</span>
                        )}
                    </div>
                    <div className={fieldGrid}>
                        <Form.Item name="categoryId" label="资产类别" rules={[{ required: true, message: "请选择资产类别" }]}>
                            <Select showSearch={{ optionFilterProp: "label" }} placeholder="选择资产类别"
                                onChange={handleCategoryChange}
                                options={categories.flatMap((item) => item.id ? [{
                                    value: item.id, label: [item.code, item.name].filter(Boolean).join(" "),
                                }] : [])} />
                        </Form.Item>
                        {editingCard ? (
                            readOnlyRow("资产编号", editingCard.code ?? "", undefined, undefined, true)
                        ) : (
                            <Form.Item name="code" label="资产编号"
                                rules={[{ required: true, whitespace: true, message: "请填写资产编号" }]}>
                                <Input maxLength={50} placeholder="如 ZC0001" />
                            </Form.Item>
                        )}
                        <Form.Item name="name" label="资产名称"
                            rules={[{ required: true, whitespace: true, message: "请填写资产名称" }]}>
                            <Input maxLength={100} />
                        </Form.Item>

                        <Form.Item name="model" label="规格型号"><Input maxLength={100} /></Form.Item>
                        {readOnlyRow("录入期间", startDate?.format("YYYY年MM月") ?? "",
                            "取开始使用日期所在的月份", "依开始使用日期确定")}
                        <Form.Item name="startDate" label="开始使用日期" tooltip="资产达到预定可使用状态的日期"
                            rules={[{ required: true, message: "请选择开始使用日期" }]}>
                            <DatePicker className="w-full" format="YYYY-MM-DD" />
                        </Form.Item>

                        {multiDeptMode ? (
                            <Form.Item name="deptAssistItemIds" label="使用部门"
                                tooltip="可多选；选择使用部门后自动生成「折旧费用分摊表」"
                                rules={[{ required: true, type: "array", min: 1, message: "请选择使用部门" }]}>
                                <Select mode="multiple" allowClear maxTagCount="responsive"
                                    showSearch={{ optionFilterProp: "label" }} options={deptSelectOptions}
                                    placeholder="选择使用部门（可多选）"
                                    onChange={(ids: string[]) => handleDepartmentsChange(ids)} />
                            </Form.Item>
                        ) : v2 ? (
                            <Form.Item name="deptAssistItemId" label="使用部门"
                                rules={[{ required: true, message: "请选择使用部门" }]}>
                                <Select showSearch={{ optionFilterProp: "label" }} options={departmentOptions} placeholder="选择使用部门" />
                            </Form.Item>
                        ) : (
                            <Form.Item name="dept" label="使用部门"
                                rules={[{ required: true, message: "请选择使用部门" }]}>
                                <Select showSearch={{ optionFilterProp: "label" }} options={deptNameOptions} placeholder="选择使用部门" />
                            </Form.Item>
                        )}
                        <Form.Item name="acquisitionMethod" label="增加方式">
                            <Select allowClear placeholder="请选择" options={ACQUISITION_METHOD_OPTIONS} />
                        </Form.Item>
                        <Form.Item name="vendorAssistItemId" label="供应商">
                            <Select allowClear showSearch={{ optionFilterProp: "label" }} placeholder="请选择"
                                options={vendorOptions} />
                        </Form.Item>

                        <Form.Item name="occupant" label="使用人"><Input maxLength={100} /></Form.Item>
                        <Form.Item name="location" label="存放位置"><Input maxLength={100} /></Form.Item>
                        <Form.Item name="manager" label="管理员"><Input maxLength={100} /></Form.Item>
                    </div>
                </section>

                <section aria-labelledby="asset-editor-policy" className="mt-2 border-t border-(--border) pt-5">
                    <h3 id="asset-editor-policy" className={`${heading} mb-4`}>折旧/摊销方式</h3>
                    <div className={fieldGrid}>
                        <Form.Item name="methodOverride" label="折旧方法" tooltip="默认带出资产类别的折旧方法"
                            rules={[{ required: true, message: "请选择折旧方法" }]}>
                            <Select placeholder={categoryMethod ? `沿用类别 · ${categoryMethod}` : "选择折旧方法"}
                                options={Object.entries(methodLabels).map(([value, label]) => ({ value: Number(value), label }))} />
                        </Form.Item>
                        {!openingMode && !editingCard ? (
                            <Form.Item name="chargeInCurrentPeriod" label="录入当期是否折旧" required
                                rules={[{ required: true, message: "请选择录入当期是否折旧" }]}>
                                <Radio.Group options={[{ value: true, label: "是" }, { value: false, label: "否" }]} />
                            </Form.Item>
                        ) : <div className="hidden xl:block" />}
                        {(method ?? category?.method) === WORKLOAD_METHOD ? (
                            <Form.Item name="totalWorkload" label="预计总工作量" rules={[
                                { required: true, message: "请填写预计总工作量" },
                                { type: "number", min: 0.0001, message: "预计总工作量须大于零" },
                            ]}>
                                <InputNumber style={fillWidth} precision={4} min={0} />
                            </Form.Item>
                        ) : <div className="hidden xl:block" />}

                        {!openingMode && (v2 ? (
                            <>
                                <Form.Item name="costAccountId" label="资产科目"
                                    tooltip={subject ? `默认带出资产类别科目：${subject}` : "选择资产原值科目"}
                                    rules={[{ required: true, message: "请选择资产科目" }]}>
                                    <Select showSearch={{ optionFilterProp: "label" }}
                                        placeholder={subject ? `沿用类别 · ${subject}` : "选择资产科目"}
                                        options={debitAccounts} />
                                </Form.Item>
                                {!isLongTermAmort && (
                                    <Form.Item name="accumAccountId" label="累计折旧科目" tooltip="默认带出账套配置"
                                        rules={[{ required: true, message: "请选择累计折旧科目" }]}>
                                        <Select showSearch={{ optionFilterProp: "label" }}
                                            placeholder="选择累计折旧科目" options={creditAccounts} />
                                    </Form.Item>
                                )}
                                {isFixedAsset && (
                                    <Form.Item name="disposalAccountId" label="资产处置科目" tooltip="资产处置单的默认对方科目"
                                        rules={[{ required: true, message: "请选择资产处置科目" }]}>
                                        <Select showSearch={{ optionFilterProp: "label" }}
                                            placeholder="选择资产处置科目" options={debitAccounts} />
                                    </Form.Item>
                                )}

                                {!allocationEnabled && (
                                    <Form.Item name="expenseAccountId" label="折旧费用科目"
                                        rules={[{ required: true, message: "请选择折旧费用科目" }]}>
                                        <Select showSearch={{ optionFilterProp: "label" }}
                                            placeholder="选择费用科目" options={debitAccounts} />
                                    </Form.Item>
                                )}
                                <Form.Item label="分摊" tooltip="按使用部门分摊折旧费用（选择使用部门后自动生成分摊表）">
                                    <Checkbox checked={allocationEnabled} disabled={busy || attachmentRetryOnly}
                                        onChange={(event) => toggleAllocation(event.target.checked)}>
                                        按部门分摊折旧费用
                                    </Checkbox>
                                </Form.Item>
                                <Form.Item name="counterAccountId" label="入账对方科目"
                                    tooltip="取得资产时的贷方对方科目，如银行存款、应付款项"
                                    rules={[{ required: true, message: "请选择入账对方科目" }]}>
                                    <Select showSearch={{ optionFilterProp: "label" }} placeholder="选择对方科目"
                                        options={accountOptions} />
                                </Form.Item>
                                {!allocationEnabled && (
                                    <Form.Item name="projectAssistItemId" label="费用项目">
                                        <Select allowClear showSearch={{ optionFilterProp: "label" }}
                                            placeholder="选择项目（可选）" options={projectOptions} />
                                    </Form.Item>
                                )}

                                {allocationEnabled && allocationEditor}
                            </>
                        ) : (
                            <>
                                {disabledSelectRow("资产科目", category?.subjectAccountId, accountOptions,
                                    "按资产类别配置", subject || "由资产类别确定", true)}
                                {!isLongTermAmort && disabledSelectRow(
                                    isIntangible ? "累计摊销科目" : "累计折旧科目",
                                    isIntangible ? voucherSetting?.amortizationAccountId : voucherSetting?.depreciationAccountId,
                                    creditAccounts, "取账套凭证设置", accumulatedAccount ?? "待配置", true)}
                                {isFixedAsset && disabledSelectRow("资产处置科目",
                                    voucherSetting?.disposalAccountId, debitAccounts,
                                    "取账套凭证设置", voucherSetting?.disposalAccountText ?? "待配置", true)}
                                {disabledSelectRow(isFixedAsset ? "折旧费用科目" : "摊销费用科目",
                                    isFixedAsset ? voucherSetting?.depreciationExpenseAccountId : voucherSetting?.amortizationExpenseAccountId,
                                    debitAccounts, "取账套凭证设置", expenseAccount ?? "待配置", true)}
                                {multiDeptMode && (
                                    <Form.Item label="分摊" tooltip="按使用部门分摊折旧费用（选择使用部门后自动生成分摊表）">
                                        <Checkbox checked={allocationEnabled} disabled={busy || attachmentRetryOnly}
                                            onChange={(event) => toggleAllocation(event.target.checked)}>
                                            按部门分摊折旧费用
                                        </Checkbox>
                                    </Form.Item>
                                )}
                                {multiDeptMode && allocationEnabled && allocationEditor}
                            </>
                        ))}
                    </div>
                </section>

                <section aria-labelledby="asset-editor-amounts" className="mt-2 border-t border-(--border) pt-5">
                    <h3 id="asset-editor-amounts" className={`${heading} mb-4`}>资产数据</h3>
                    <div className={fieldGrid}>
                        <Form.Item name="originValue" label="资产原值" rules={[
                            { required: true, message: "请填写资产原值" },
                            v2
                                ? { type: "number", min: 0.01, message: "资产原值须大于零" }
                                : { type: "number", min: 0, message: "资产原值不能为负数" },
                        ]}>
                            <InputNumber style={fillWidth} precision={2} min={v2 ? 0.01 : 0} />
                        </Form.Item>
                        <Form.Item name="residualRateOverride" label="残值率" rules={[
                            { required: true, message: "请填写残值率" },
                            { type: "number", min: 0, max: 100, message: "残值率须在 0% 至 100% 之间" },
                        ]}>
                            <InputNumber style={fillWidth} min={0} max={100} precision={2} suffix="%"
                                placeholder={category?.residualRate != null ? `沿用类别 · ${category.residualRate}` : "沿用资产类别"} />
                        </Form.Item>
                        {readOnlyRow("预计残值", estimatedResidual == null ? "" : fmtAmount(estimatedResidual, true),
                            undefined, "自动计算")}

                        <Form.Item name="monthsOverride" label="预计使用月份" rules={[
                            { required: true, message: "请填写预计使用月份" },
                            { type: "integer", min: 1, message: "预计使用月份须为正整数" },
                        ]}>
                            <InputNumber style={fillWidth} min={1} precision={0}
                                placeholder={category?.months ? `沿用类别 · ${category.months}` : "沿用资产类别"} />
                        </Form.Item>
                        {readOnlyRow("已折旧月份", editingCard ? "—" : "0", undefined, "0", true)}
                        {readOnlyRow("剩余使用月份",
                            !editingCard && monthsTotal != null ? `${monthsTotal}` : "", undefined, "自动计算")}

                        {openingMode || (!v2 && !editingCard) ? (
                            <Form.Item name="initialAccumulatedDepreciation" label="累计折旧" rules={[
                                { required: true, message: "请填写累计折旧" },
                                { type: "number", min: 0, message: "累计折旧不能为负数" },
                            ]}>
                                <InputNumber style={fillWidth} min={0} precision={2} placeholder="0.00" />
                            </Form.Item>
                        ) : (
                            readOnlyRow("累计折旧",
                                editingCard ? fmtAmount(editingCard.accumulatedDepreciation, true) : "0.00",
                                v2 && !editingCard ? "新版卡片日常新增不携带历史累计折旧" : undefined, undefined, true)
                        )}
                        {readOnlyRow("本年累计折旧", editingCard ? "—" : "0.00")}
                        {readOnlyRow("以前年度累计折旧", editingCard ? "—" : "0.00")}

                        {readOnlyRow(isFixedAsset ? "月折旧额" : "月摊销额",
                            estimatedMonthly == null ? "" : fmtAmount(estimatedMonthly, true), undefined, "0.00", true)}
                        {readOnlyRow("净值", netValue == null ? "0.00" : fmtAmount(netValue, true), undefined, "0.00")}
                        <Form.Item name="remark" label="备注">
                            <Input maxLength={500} placeholder="补充说明，最多 500 字" />
                        </Form.Item>
                    </div>
                    <p className="mt-1 text-xs text-(--muted-foreground)">
                        {openingMode ? "期初卡片保存后，请与总账期初余额核对。"
                            : editingCard ? "累计折旧调整请通过资产变动登记。"
                                : v2 ? "保存后取得单据进入凭证中心，请在凭证中心确认制证。"
                                    : "保存后登记资产卡片，取得凭证需按实际入账情况另行处理。"}
                    </p>
                </section>
            </Form>

            <section aria-labelledby="asset-editor-attachments" className="mt-5 border-t border-(--border) pt-5">
                <h3 id="asset-editor-attachments" className={`${heading} mb-3`}>附件</h3>
                <Upload.Dragger multiple showUploadList={false} beforeUpload={beforeUpload}
                    disabled={busy} className="mb-3 max-w-xs">
                    <p className="text-xs text-(--muted-foreground)">点击或拖拽上传，单个文件不超过 10MB</p>
                </Upload.Dragger>
                {files.length > 0 && (
                    <ul className="mb-3 flex flex-col gap-1 text-sm">
                        {files.map((file, index) => (
                            <li key={`${file.name}-${file.size}-${index}`}
                                className="flex items-center justify-between gap-3 rounded-md border border-(--border) px-3 py-1.5">
                                <span className="truncate">{file.name}（{formatBytes(file.size)}，待上传）</span>
                                <Button type="link" size="small" danger disabled={busy}
                                    onClick={() => onFilesChange((current) => current.filter((_, itemIndex) => itemIndex !== index))}>
                                    移除
                                </Button>
                            </li>
                        ))}
                    </ul>
                )}
                {savedAttachments.length > 0 && (
                    <ul className="flex flex-col gap-1 text-sm">
                        {savedAttachments.map((item) => (
                            <li key={item.id}
                                className="flex items-center justify-between gap-3 rounded-md border border-(--border) px-3 py-1.5">
                                <span className="truncate">{item.fileName}</span>
                                <span className="flex shrink-0 items-center gap-2">
                                    <Button type="link" size="small" onClick={() => onDownloadAttachment(item.id)}>下载</Button>
                                    {!viewOnly && (
                                        <Popconfirm title="确认删除这个附件吗？" okText="删除" cancelText="取消"
                                            onConfirm={() => onRemoveAttachment(item.id)}>
                                            <Button type="link" size="small" danger disabled={busy}>删除</Button>
                                        </Popconfirm>
                                    )}
                                </span>
                            </li>
                        ))}
                    </ul>
                )}
            </section>
        </Drawer>
    );
}
