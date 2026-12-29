import { useMemo } from "react";
import { Button, DatePicker, Drawer, Form, Input, InputNumber, Select } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import type { AccountDto, AssistItemDto, FixedAssetCategoryDto } from "@/apis-gen";
import { fmtMoney } from "@/lib/format";
import {
    OPENING_ACQUISITION_METHODS,
    OPENING_METHODS,
    calcOpeningCard,
    emptyOpeningCard,
    type OpeningAllocationDraft,
    type OpeningCardDraft,
} from "./openingCard";

const WORKLOAD_METHOD = 2;

type Option = { value: string; label: string };

/** 已选值不在档案里（旧卡或导入待匹配）时补一条占位项，避免下拉里直接露出原始 GUID。 */
function withPending(options: Option[], value?: string | null): Option[] {
    if (!value || options.some((o) => o.value === value)) return options;
    return [...options, { value, label: "待核对（未匹配到档案）" }];
}

interface OpeningCardFormValues {
    code?: string; name?: string; categoryId?: string; startDate?: Dayjs | null;
    model?: string | null; acquisitionMethod?: number | null; vendorAssistItemId?: string | null; remark?: string | null;
    deptId?: string | null; projectId?: string | null;
    location?: string | null; manager?: string | null; occupant?: string | null;
    originValue?: number | null; accumulated?: number | null; impairment?: number | null; ytdCharge?: number | null;
    totalMonths?: number | null; residualRate?: number | null; usedMonths?: number | null; method?: number;
    totalQty?: number | null; usedQty?: number | null; debitAccountId?: string | null;
    allocations?: OpeningAllocationDraft[];
}

function toFormValues(card: OpeningCardDraft): OpeningCardFormValues {
    const parsed = card.startDate ? dayjs(card.startDate) : null;
    return {
        code: card.code, name: card.name, categoryId: card.categoryId || undefined,
        startDate: parsed && parsed.isValid() ? parsed : null,
        model: card.model ?? "", acquisitionMethod: card.acquisitionMethod ?? null,
        vendorAssistItemId: card.vendorAssistItemId ?? null, remark: card.remark ?? "",
        deptId: card.deptId ?? null, projectId: card.projectId ?? null,
        location: card.location ?? "", manager: card.manager ?? "", occupant: card.occupant ?? "",
        originValue: card.originValue, accumulated: card.accumulated, impairment: card.impairment,
        ytdCharge: card.ytdCharge, totalMonths: card.totalMonths, residualRate: card.residualRate,
        usedMonths: card.usedMonths, method: card.method,
        totalQty: card.totalQty, usedQty: card.usedQty,
        debitAccountId: card.debitAccountId ?? null,
        allocations: card.allocations.map((a) => ({ ...a })),
    };
}

const fieldGrid = "grid grid-cols-1 gap-x-5 sm:grid-cols-2 xl:grid-cols-3";
const fieldGrid4 = "grid grid-cols-1 gap-x-5 sm:grid-cols-2 xl:grid-cols-4";
const heading = "mb-3 text-sm font-semibold text-(--foreground)";
const sectionClass = "mt-1 border-t border-(--border) pt-5";
const fillWidth = { width: "100%" } as const;
const optionLabel = (item: { code?: string | null; name?: string | null }) => [item.code, item.name].filter(Boolean).join(" ");

interface OpeningCardEditorProps {
    /** 被编辑的卡片；新增时传空卡。组件按挂载时的初值建表单，切换卡片请用 key 重挂。 */
    card: OpeningCardDraft;
    isNew: boolean;
    categories: FixedAssetCategoryDto[];
    accounts: AccountDto[];
    assistItems: AssistItemDto[];
    readOnly: boolean;
    /** 开始使用日期上限（期初截止日 yyyy-MM-dd），为空时不限制。 */
    startDateMax: string | null;
    /** 按启用月给出的累计折旧/当年已提口径说明。 */
    ytdHint: string;
    onClose: () => void;
    onSave: (next: OpeningCardDraft) => void;
}

/** 期初卡片编辑抽屉：分组录入基本信息、期初金额、折旧政策与费用归属，并实时试算首月折旧。 */
export function OpeningCardEditor({
    card, isNew, categories, accounts, assistItems, readOnly, startDateMax, ytdHint, onClose, onSave,
}: OpeningCardEditorProps) {
    const [form] = Form.useForm<OpeningCardFormValues>();
    const categoryId = Form.useWatch("categoryId", form);
    const deptId = Form.useWatch("deptId", form);
    const projectId = Form.useWatch("projectId", form);
    const vendorAssistItemId = Form.useWatch("vendorAssistItemId", form);
    const debitAccountId = Form.useWatch("debitAccountId", form);
    const originValue = Form.useWatch("originValue", form);
    const accumulated = Form.useWatch("accumulated", form);
    const impairment = Form.useWatch("impairment", form);
    const residualRate = Form.useWatch("residualRate", form);
    const totalMonths = Form.useWatch("totalMonths", form);
    const usedMonths = Form.useWatch("usedMonths", form);
    const method = Form.useWatch("method", form);
    const allocations = Form.useWatch("allocations", form);

    const category = categories.find((c) => c.id === categoryId);
    const currentMethod = Number(method ?? card.method ?? 1);
    const allocRows = allocations ?? [];
    const allocSum = allocRows.reduce((sum, item) => sum + (Number(item?.percent) || 0), 0);
    const hasAlloc = allocRows.length > 0;
    const allocBalanced = Math.abs(allocSum - 100) <= 0.01;
    const calc = calcOpeningCard({
        ...emptyOpeningCard(),
        originValue: Number(originValue ?? 0), accumulated: Number(accumulated ?? 0), impairment: Number(impairment ?? 0),
        residualRate: residualRate == null ? null : Number(residualRate),
        totalMonths: totalMonths == null ? null : Number(totalMonths),
        usedMonths: Number(usedMonths ?? 0),
    });

    const accountOptions = useMemo<Option[]>(
        () => accounts.flatMap((a) => a.id ? [{ value: a.id, label: optionLabel(a) }] : []), [accounts]);
    const categoryOptions = useMemo<Option[]>(
        () => withPending(categories.flatMap((c) => c.id ? [{ value: c.id, label: optionLabel(c) }] : []), categoryId),
        [categories, categoryId]);
    const deptOptions = useMemo<Option[]>(
        () => withPending(assistItems.filter((a) => a.type === 4 && a.id).map((a) => ({ value: a.id!, label: optionLabel(a) })), deptId),
        [assistItems, deptId]);
    const projectOptions = useMemo<Option[]>(
        () => withPending(assistItems.filter((a) => a.type === 5 && a.id).map((a) => ({ value: a.id!, label: optionLabel(a) })), projectId),
        [assistItems, projectId]);
    const vendorOptions = useMemo<Option[]>(
        () => withPending(assistItems.filter((a) => a.type === 2 && a.id).map((a) => ({ value: a.id!, label: optionLabel(a) })), vendorAssistItemId),
        [assistItems, vendorAssistItemId]);
    const debitOptions = useMemo<Option[]>(() => withPending(accountOptions, debitAccountId), [accountOptions, debitAccountId]);

    function submit(values: OpeningCardFormValues) {
        const nextAllocations: OpeningAllocationDraft[] = (values.allocations ?? []).map((a) => ({
            debitAccountId: a?.debitAccountId ?? "",
            percent: Number(a?.percent ?? 0),
            deptId: a?.deptId ?? null,
            projectId: a?.projectId ?? null,
        }));
        onSave({
            ...card,
            code: (values.code ?? "").trim(),
            name: (values.name ?? "").trim(),
            categoryId: values.categoryId ?? "",
            startDate: values.startDate ? values.startDate.format("YYYY-MM-DD") : "",
            model: values.model?.trim() || null,
            acquisitionMethod: values.acquisitionMethod == null ? null : Number(values.acquisitionMethod),
            vendorAssistItemId: values.vendorAssistItemId || null,
            remark: values.remark?.trim() || null,
            deptId: values.deptId ?? null,
            projectId: values.projectId ?? null,
            location: values.location?.trim() || null,
            manager: values.manager?.trim() || null,
            occupant: values.occupant?.trim() || null,
            originValue: Number(values.originValue ?? 0),
            accumulated: Number(values.accumulated ?? 0),
            impairment: Number(values.impairment ?? 0),
            // 留空与 0 语义不同：null 表示待补，0 表示本年确无计提。
            ytdCharge: values.ytdCharge == null ? null : Number(values.ytdCharge),
            usedMonths: Number(values.usedMonths ?? 0),
            totalMonths: values.totalMonths == null ? null : Number(values.totalMonths),
            residualRate: values.residualRate == null ? null : Number(values.residualRate),
            method: Number(values.method ?? 1),
            usedQty: Number(values.usedQty ?? 0),
            totalQty: values.totalQty == null ? null : Number(values.totalQty),
            // 存在分摊行时主借方置空，由分摊行决定费用归属。
            debitAccountId: nextAllocations.length > 0 ? null : values.debitAccountId || null,
            allocations: nextAllocations,
        });
    }

    const title = readOnly ? "查看期初卡片" : isNew ? "录入期初卡片" : "编辑期初卡片";

    return (
        <Drawer
            title={title}
            open
            size="min(920px, 100vw)"
            onClose={onClose}
            footer={
                <div className="flex justify-end gap-2">
                    {readOnly ? (
                        <Button onClick={onClose}>关闭</Button>
                    ) : (
                        <>
                            <Button onClick={onClose}>取消</Button>
                            <Button type="primary" onClick={() => form.submit()}>确定</Button>
                        </>
                    )}
                </div>
            }
        >
            <Form
                form={form}
                layout="vertical"
                disabled={readOnly}
                initialValues={toFormValues(card)}
                onFinish={submit}
                className="[&_.ant-form-item]:mb-4"
                scrollToFirstError={{ focus: true }}
                autoComplete="off"
            >
                <section aria-labelledby="opening-card-basic">
                    <h3 id="opening-card-basic" className={heading}>基本信息</h3>
                    <div className={fieldGrid}>
                        <Form.Item name="code" label="资产编号"><Input maxLength={50} placeholder="如 A-001" /></Form.Item>
                        <Form.Item name="name" label="资产名称"><Input maxLength={100} placeholder="如 办公电脑" /></Form.Item>
                        <Form.Item name="categoryId" label="资产类别">
                            <Select showSearch={{ optionFilterProp: "label" }} placeholder="选择资产类别" options={categoryOptions} />
                        </Form.Item>
                        <Form.Item name="startDate" label="开始使用日期" tooltip="须早于资产启用月；启用月起开始使用的资产走日常新增">
                            <DatePicker
                                className="w-full"
                                format="YYYY-MM-DD"
                                placeholder="选择日期"
                                disabledDate={(current) => Boolean(startDateMax && current && current.format("YYYY-MM-DD") > startDateMax)}
                            />
                        </Form.Item>
                        <Form.Item name="model" label="规格型号"><Input maxLength={100} placeholder="如 型号 / 规格" /></Form.Item>
                        <Form.Item name="deptId" label="使用部门">
                            <Select allowClear showSearch={{ optionFilterProp: "label" }} placeholder="选择部门" options={deptOptions} />
                        </Form.Item>
                        <Form.Item name="projectId" label="项目">
                            <Select allowClear showSearch={{ optionFilterProp: "label" }} placeholder="选择项目" options={projectOptions} />
                        </Form.Item>
                        <Form.Item name="acquisitionMethod" label="增加方式">
                            <Select allowClear placeholder="请选择" options={OPENING_ACQUISITION_METHODS} />
                        </Form.Item>
                        <Form.Item name="vendorAssistItemId" label="供应商">
                            <Select allowClear showSearch={{ optionFilterProp: "label" }} placeholder="选择供应商（可选）" options={vendorOptions} />
                        </Form.Item>
                        <Form.Item name="location" label="存放地点"><Input maxLength={100} /></Form.Item>
                        <Form.Item name="manager" label="管理员"><Input maxLength={100} /></Form.Item>
                        <Form.Item name="occupant" label="使用人"><Input maxLength={100} /></Form.Item>
                        <Form.Item name="remark" label="备注"><Input maxLength={500} placeholder="补充说明，最多 500 字" /></Form.Item>
                    </div>
                </section>

                <section aria-labelledby="opening-card-amount" className={sectionClass}>
                    <h3 id="opening-card-amount" className={heading}>期初金额</h3>
                    <div className={fieldGrid4}>
                        <Form.Item name="originValue" label="资产原值" rules={[{ type: "number", min: 0, message: "资产原值不能为负数" }]}>
                            <InputNumber style={fillWidth} min={0} precision={2} suffix="元" />
                        </Form.Item>
                        <Form.Item name="accumulated" label="期初累计折旧/摊销" rules={[{ type: "number", min: 0, message: "期初累计不能为负数" }]}>
                            <InputNumber style={fillWidth} min={0} precision={2} suffix="元" />
                        </Form.Item>
                        <Form.Item name="impairment" label="减值准备" rules={[{ type: "number", min: 0, message: "减值准备不能为负数" }]}>
                            <InputNumber style={fillWidth} min={0} precision={2} suffix="元" />
                        </Form.Item>
                        <Form.Item name="ytdCharge" label="当年已提" tooltip="留空表示待补；确实没有计提请填 0"
                            rules={[{ type: "number", min: 0, message: "当年已提不能为负数" }]}>
                            <InputNumber style={fillWidth} min={0} precision={2} suffix="元" placeholder="留空待补" />
                        </Form.Item>
                    </div>
                    <p className="-mt-1 text-xs leading-5 text-(--muted-foreground)">{ytdHint}</p>
                </section>

                <section aria-labelledby="opening-card-policy" className={sectionClass}>
                    <h3 id="opening-card-policy" className={heading}>折旧政策</h3>
                    <div className={fieldGrid4}>
                        <Form.Item name="method" label="折旧方法">
                            <Select options={OPENING_METHODS} />
                        </Form.Item>
                        <Form.Item name="totalMonths" label="预计总月数" tooltip="留空沿用资产类别预计使用期间数"
                            rules={[{ type: "number", min: 1, message: "预计总月数须大于 0" }]}>
                            <InputNumber style={fillWidth} min={1} precision={0} suffix="月"
                                placeholder={category?.months ? `沿用类别 ${category.months}` : "沿用类别"} />
                        </Form.Item>
                        <Form.Item name="residualRate" label="净残值率" tooltip="留空按 0 参与试算"
                            rules={[{ type: "number", min: 0, max: 100, message: "净残值率须在 0 至 100 之间" }]}>
                            <InputNumber style={fillWidth} min={0} max={100} precision={2} suffix="%"
                                placeholder={category?.residualRate != null ? `沿用类别 ${category.residualRate}` : "留空按 0"} />
                        </Form.Item>
                        <Form.Item name="usedMonths" label="已提月数" tooltip="按核实后的有效已提进度填写"
                            rules={[{ type: "number", min: 0, message: "已提月数不能为负数" }]}>
                            <InputNumber style={fillWidth} min={0} precision={0} suffix="月" />
                        </Form.Item>
                        {currentMethod === WORKLOAD_METHOD && (
                            <>
                                <Form.Item name="totalQty" label="预计总工作量" rules={[{ type: "number", min: 0, message: "预计总工作量不能为负数" }]}>
                                    <InputNumber style={fillWidth} min={0} precision={4} />
                                </Form.Item>
                                <Form.Item name="usedQty" label="已用量" rules={[{ type: "number", min: 0, message: "已用量不能为负数" }]}>
                                    <InputNumber style={fillWidth} min={0} precision={4} />
                                </Form.Item>
                            </>
                        )}
                    </div>
                </section>

                <section aria-labelledby="opening-card-owner" className={sectionClass}>
                    <h3 id="opening-card-owner" className={heading}>费用归属</h3>
                    <div className={fieldGrid}>
                        <Form.Item
                            name="debitAccountId"
                            label="折旧对应科目"
                            tooltip="今后计提折旧或摊销的借方成本、费用科目"
                            extra={hasAlloc ? "已配置费用分摊，由分摊行决定" : undefined}
                        >
                            <Select
                                allowClear
                                showSearch={{ optionFilterProp: "label" }}
                                placeholder="选择科目"
                                options={debitOptions}
                                disabled={hasAlloc}
                            />
                        </Form.Item>
                    </div>
                    <Form.List name="allocations">
                        {(fields, { add, remove }) => (
                            <div>
                                <div className="mb-2 flex items-center justify-between">
                                    <span className="text-[13px] text-(--foreground)">费用分摊</span>
                                    {fields.length > 0 && (
                                        <span className={allocBalanced ? "text-xs text-(--success)" : "text-xs font-medium text-(--danger)"}>
                                            合计 {allocSum}%{allocBalanced ? "" : "（须为 100）"}
                                        </span>
                                    )}
                                </div>
                                {fields.length === 0 && (
                                    <p className="mb-2 text-xs text-(--muted-foreground)">单科目直接选上面的折旧对应科目；多科目按比例分摊时在这里配置。</p>
                                )}
                                {fields.length > 0 && (
                                    <div className="mb-1 grid grid-cols-[minmax(0,2.2fr)_104px_minmax(0,1fr)_minmax(0,1fr)_32px] gap-2 text-xs text-(--muted-foreground)">
                                        <span>借方科目</span><span>比例</span><span>部门</span><span>项目</span><span />
                                    </div>
                                )}
                                <div className="space-y-2">
                                    {fields.map((field, index) => (
                                        <div key={field.key}
                                            className="grid grid-cols-[minmax(0,2.2fr)_104px_minmax(0,1fr)_minmax(0,1fr)_32px] items-center gap-2">
                                            <Form.Item name={[field.name, "debitAccountId"]} noStyle>
                                                <Select
                                                    showSearch={{ optionFilterProp: "label" }}
                                                    placeholder="选择借方科目"
                                                    options={withPending(accountOptions, allocRows[index]?.debitAccountId)}
                                                />
                                            </Form.Item>
                                            <Form.Item name={[field.name, "percent"]} noStyle>
                                                <InputNumber style={fillWidth} min={0} max={100} precision={2} suffix="%" />
                                            </Form.Item>
                                            <Form.Item name={[field.name, "deptId"]} noStyle>
                                                <Select allowClear placeholder="部门" options={withPending(
                                                    assistItems.filter((a) => a.type === 4 && a.id).map((a) => ({ value: a.id!, label: optionLabel(a) })),
                                                    allocRows[index]?.deptId)} />
                                            </Form.Item>
                                            <Form.Item name={[field.name, "projectId"]} noStyle>
                                                <Select allowClear placeholder="项目" options={withPending(
                                                    assistItems.filter((a) => a.type === 5 && a.id).map((a) => ({ value: a.id!, label: optionLabel(a) })),
                                                    allocRows[index]?.projectId)} />
                                            </Form.Item>
                                            <Button type="text" danger disabled={readOnly} onClick={() => remove(field.name)}>删</Button>
                                        </div>
                                    ))}
                                </div>
                                {!readOnly && (
                                    <Button
                                        type="dashed"
                                        block
                                        className="mt-2"
                                        onClick={() => add({ debitAccountId: "", percent: 0, deptId: null, projectId: null })}
                                    >
                                        添加分摊行
                                    </Button>
                                )}
                            </div>
                        )}
                    </Form.List>
                </section>

                <section aria-labelledby="opening-card-preview" className={sectionClass}>
                    <h3 id="opening-card-preview" className={heading}>试算（只读）</h3>
                    <dl className="grid grid-cols-2 gap-3 rounded-lg border border-(--border) bg-(--background) px-4 py-3 sm:grid-cols-4">
                        {[
                            { label: "残值", value: fmtMoney(calc.residual) },
                            { label: "剩余可提额", value: fmtMoney(calc.remainingBase) },
                            { label: "剩余月数", value: `${calc.remainingMonths} 月` },
                            { label: "首月试算", value: fmtMoney(calc.firstMonth) },
                        ].map((item) => (
                            <div key={item.label}>
                                <dt className="text-xs text-(--muted-foreground)">{item.label}</dt>
                                <dd className="mt-1 font-semibold tabular-nums">{item.value}</dd>
                            </div>
                        ))}
                    </dl>
                    <p className="mt-2 text-xs text-(--muted-foreground)">试算仅供核对，不落正式折旧；启用后首月按核对结果计提。</p>
                </section>
            </Form>
        </Drawer>
    );
}
