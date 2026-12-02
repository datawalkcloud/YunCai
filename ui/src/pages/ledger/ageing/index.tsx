import { useEffect, useMemo, useRef, useState } from "react"
import { Alert, Button, Checkbox, InputNumber, Modal } from "antd"
import type { TableColumnsType } from "antd"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import { type AgeingBucketDto, LedgersApi } from "@/apis-gen"
import { apiConfig } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerPageShell } from "@/components/ledger/LedgerPageShell"
import { LedgerQueryPanel, type LedgerField } from "@/components/ledger/LedgerQueryPanel"
import { LedgerExportButton } from "@/components/ledger/LedgerExportButton"
import { LedgerSection, LedgerTable } from "@/components/ledger/LedgerTable"
import { asDate, assistTypeLabel, ASSIST_TYPES } from "@/components/ledger/types"
import { useAssistCategories, useAssistItems } from "@/components/ledger/useLedgerOptions"
import { useLedgerQuery } from "@/components/ledger/useLedgerQuery"

/** 账龄默认看客户（应收挂客户辅助核算），类别列表首项即「客户」。 */
const DEFAULT_ASSIST_TYPE = ASSIST_TYPES[0]?.value

/** 默认档位上限天数，与后端 AgeingAnalysisService 保持一致；「账龄设置」的「重置」回到这里。 */
const DEFAULT_AGEING_DAYS = [30, 60, 90, 180, 360, 1080]

/** 账龄一行对应一个档案，buckets 与表头 bucketLabels 按下标对齐。 */
type AgeingRow = {
    rowKey: string
    code: string
    name: string
    direction: string
    total?: number
    buckets: AgeingBucketDto[]
}

const FIELDS: readonly LedgerField[] = ["date", "accountRange", "assistType", "assistItem"]

/**
 * 由档位上限天数推导档位文案：首档「N天以内」、中间档「上界-本界天」、末档「N天以上」。
 * 后端未返回前（未选类别）也要出表头，故前端按同一规则自算一份。
 */
function bucketLabelsOf(days: number[]): string[] {
    const list = days.length > 0 ? days : DEFAULT_AGEING_DAYS
    return [
        `${list[0]}天以内`,
        ...list.slice(1).map((day, i) => `${list[i]}-${day}天`),
        `${list[list.length - 1]}天以上`,
    ]
}

/**
 * 表头：档案两列 + 方向 + 期末余额，再按档位出组。
 * 「显示比例」打开时，每档拆成「金额 / 比例」两个子列，与主流代账软件账龄分析表一致。
 */
function buildColumns(
    assistTypeText: string,
    bucketLabels: string[],
    showRatio: boolean,
): TableColumnsType<AgeingRow> {
    const amount = (_: unknown, row: AgeingRow, index: number) =>
        fmtAmount(row.buckets[index]?.amount)
    const ratio = (_: unknown, row: AgeingRow, index: number) => {
        const value = row.buckets[index]?.ratio
        return value == null || value === 0 ? "" : `${(value * 100).toFixed(2)}%`
    }

    return [
        { title: `${assistTypeText}编码`, dataIndex: "code" },
        { title: `${assistTypeText}名称`, dataIndex: "name" },
        { title: "方向", dataIndex: "direction" },
        { title: "期末余额", dataIndex: "total", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        ...bucketLabels.map((label, index) =>
            showRatio
                ? {
                      key: `bucket${index}`,
                      title: label,
                      children: [
                          { key: `a${index}`, title: "金额", render: amount, ...AMOUNT_COL },
                          { key: `r${index}`, title: "比例", render: ratio, ...AMOUNT_COL },
                      ],
                  }
                : { key: `bucket${index}`, title: label, render: amount, ...AMOUNT_COL },
        ),
    ]
}

/** 「账龄设置」弹窗：档位上限天数可增删，标题按同一条规则实时推导；确定才回写查询条件。 */
function AgeingSettingModal({
    open,
    days,
    onOk,
    onCancel,
}: {
    open: boolean
    days: number[]
    onOk: (days: number[]) => void
    onCancel: () => void
}) {
    const [draft, setDraft] = useState<number[]>(days)
    const [picked, setPicked] = useState<number | null>(null)

    // 每次打开都从当前生效的档位重新起草，避免上次未确定的编辑残留
    useEffect(() => {
        if (open) {
            setDraft(days)
            setPicked(null)
        }
    }, [open, days])

    const labels = bucketLabelsOf(draft)
    const setDay = (index: number, value: number | null) =>
        setDraft((prev) => prev.map((day, i) => (i === index ? (value ?? 0) : day)))

    return (
        <Modal open={open} title="账龄设置" onCancel={onCancel} width={560}
            footer={[
                <Button key="reset" onClick={() => setDraft(DEFAULT_AGEING_DAYS)}>重置</Button>,
                <Button key="cancel" onClick={onCancel}>取消</Button>,
                <Button key="ok" type="primary" onClick={() => onOk(draft)}>确定</Button>,
            ]}
        >
            <div className="flex gap-4">
                <table className="flex-1 border-collapse text-sm">
                    <thead>
                        <tr className="bg-muted">
                            <th className="border px-3 py-1 text-left">标题</th>
                            <th className="border px-3 py-1 text-left">天数</th>
                        </tr>
                    </thead>
                    <tbody>
                        {draft.map((day, index) => (
                            <tr key={index} onClick={() => setPicked(index)}
                                className={picked === index ? "bg-muted cursor-pointer" : "cursor-pointer"}
                            >
                                <td className="border px-3 py-1">{labels[index]}</td>
                                <td className="border px-3 py-1">
                                    <InputNumber size="small" min={1} max={3650} value={day}
                                        onChange={(v) => setDay(index, v)}
                                    />
                                </td>
                            </tr>
                        ))}
                        <tr className="text-muted-foreground">
                            <td className="border px-3 py-1">{labels[labels.length - 1]}</td>
                            <td className="border px-3 py-1">…</td>
                        </tr>
                    </tbody>
                </table>
                <div className="flex flex-col gap-2">
                    <Button
                        onClick={() =>
                            setDraft((prev) => [...prev, (prev[prev.length - 1] ?? 0) + 30].sort((a, b) => a - b))
                        }
                    >
                        增加行
                    </Button>
                    <Button
                        disabled={picked == null || draft.length <= 1}
                        onClick={() => {
                            setDraft((prev) => prev.filter((_, i) => i !== picked))
                            setPicked(null)
                        }}
                    >
                        删除行
                    </Button>
                </div>
            </div>
        </Modal>
    )
}

export default function AgeingAnalysisPage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const query = useLedgerQuery({
        accountSetId,
        token,
        canQuery: (conditions) => Boolean(conditions.assistType),
        fallbackError: "加载账龄分析失败，请重试。",
        fetch: ({ accountSetId: id, conditions }) =>
            new LedgersApi(apiConfig(token)).accountsetsAccountSetIdLedgersAgeingGet({
                accountSetId: id,
                assistType: conditions.assistType,
                startDate: asDate(conditions.startDate),
                endDate: asDate(conditions.endDate),
                accountFrom: conditions.accountFrom,
                accountTo: conditions.accountTo,
                assistItemId: conditions.assistItemId,
                ageingDays: conditions.ageingDays?.length ? conditions.ageingDays.join(",") : undefined,
            }),
    })

    const categories = useAssistCategories(accountSetId, token)
    const assistType = query.conditions.assistType
    const patch = query.patch

    // 未选类别时默认落在第一个已启用的类别上，避免进页面就报错；只补一次，免得用户清空后被回填。
    // 一个类别都没启用（如从别处导入的账套）时退回「客户」，让表头与档位照常渲染。
    const seeded = useRef(false)
    useEffect(() => {
        if (!accountSetId) {
            seeded.current = false
            return
        }
        if (seeded.current || assistType != null) return
        const first = categories.find((c) => c.isEnabled)?.type ?? (categories.length > 0 ? DEFAULT_ASSIST_TYPE : undefined)
        if (first == null) return
        seeded.current = true
        patch({ assistType: first }, true)
    }, [accountSetId, categories, assistType, patch])

    const assistItems = useAssistItems(accountSetId, token, assistType)
    const enabledAssistTypes = useMemo(
        () =>
            categories
                .filter((c) => c.isEnabled)
                .map((c) => c.type)
                .filter((t): t is number => t != null),
        [categories],
    )
    // 账套里没有任何已启用类别 ⇒ 空表是「没挂辅助核算」而非「没到期未收」，文案要点名原因
    const noAssistEnabled = categories.length > 0 && enabledAssistTypes.length === 0

    const [showRatio, setShowRatio] = useState(true)
    const [settingOpen, setSettingOpen] = useState(false)

    const dto = query.data
    const accounts = dto?.accounts ?? []
    // 后端没回档位（未选类别、尚未取数）时，按本地档位条件自算一份，保证表头始终完整
    const labels = dto?.bucketLabels?.length ? dto.bucketLabels : bucketLabelsOf(query.conditions.ageingDays ?? [])
    const assistTypeText = dto?.assistTypeText ?? (assistType ? assistTypeLabel(assistType) : "客户")
    const columns = useMemo(
        () => buildColumns(assistTypeText, labels, showRatio),
        [assistTypeText, labels, showRatio],
    )
    const emptyText = noAssistEnabled
        ? "本账套未启用辅助核算：账龄要先在应收账款、应付账款等科目上挂客户／供应商档案。"
        : assistType == null
            ? "请先选择辅助核算类别。"
            : "该区间暂无未核销余额。"

    return (
        <LedgerPageShell
            panel={
                <LedgerQueryPanel
                    value={query.conditions}
                    onChange={query.patch}
                    onQuery={query.query}
                    onCancel={query.cancel}
                    onReset={query.reset}
                    fields={FIELDS}
                    caption={`类别：${assistType ? (dto?.assistTypeText ?? assistTypeLabel(assistType)) : "未选择"}`}
                    enabledAssistTypes={enabledAssistTypes}
                    assistItems={assistItems}
                    loading={query.loading}
                    extra={
                        <>
                            <Button onClick={() => setSettingOpen(true)}>账龄设置</Button>
                            <Checkbox checked={showRatio} onChange={(e) => setShowRatio(e.target.checked)}>
                                显示比例
                            </Checkbox>
                            <LedgerExportButton
                                kind="ageing"
                                accountSetId={accountSetId}
                                token={token}
                                conditions={query.committed}
                            />
                        </>
                    }
                    disabled={!accountSetId}
                />
            }
            meta={query.meta}
            error={query.error}
        >
            {!accountSetId ? (
                <span className="py-4 text-muted-foreground">请先选择账套。</span>
            ) : (
                <>
                    {dto?.note && <Alert type="info" showIcon title={dto.note} />}

                    {accounts.length === 0 ? (
                        // 无数据也出表头与档位，与原厂一致；空表文案点名原因，别让用户猜
                        <LedgerTable columns={columns} data={[]} loading={query.loading} emptyText={emptyText} rowKey={(row: AgeingRow) => row.rowKey} />
                    ) : (
                        accounts.map((account) => {
                            const rows: AgeingRow[] = (account.items ?? []).map((item, index) => ({
                                rowKey: `${account.code}-${item.code}-${index}`,
                                code: item.code,
                                name: item.name,
                                direction: item.direction,
                                total: item.total,
                                buckets: item.buckets ?? [],
                            }))
                            const total = rows.reduce((sum, row) => sum + (row.total ?? 0), 0)
                            return (
                                <LedgerSection
                                    key={account.code}
                                    heading={`${account.code} ${account.name}`}
                                    extra={<span>合计 {fmtAmount(total, true)}</span>}
                                >
                                    <LedgerTable
                                        columns={columns}
                                        data={rows}
                                        loading={query.loading}
                                        emptyText="本科目该区间无未核销余额。"
                                        rowKey={(row) => row.rowKey}
                                    />
                                </LedgerSection>
                            )
                        })
                    )}

                    {accounts.length > 0 && (
                        <div className="flex items-baseline justify-end gap-3 text-sm font-medium">
                            <span>合计</span>
                            <span className="tabular-nums">
                                {fmtAmount(dto?.total, true)}
                            </span>
                        </div>
                    )}
                </>
            )}

            <AgeingSettingModal
                open={settingOpen}
                days={query.conditions.ageingDays ?? DEFAULT_AGEING_DAYS}
                onCancel={() => setSettingOpen(false)}
                onOk={(days) => {
                    setSettingOpen(false)
                    patch({ ageingDays: days }, true)
                }}
            />
        </LedgerPageShell>
    )
}
