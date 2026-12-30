import { Form, Select } from "antd"
import { useEffect, useState } from "react"
import { useAuth } from "@/auth/AuthContext"
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { JournalsApi, type BankOption } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"

export const HANGZHOU_BANK_CODE = "B0151H233010001"
export const BANK_SUPPORT_HINT = "目前银企互联仅支持杭州银行，其他银行可正常手工登记及导入。"

/** 资金账户两个录入入口共用同一个银行目录。 */
export function BankSelectField() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const form = Form.useFormInstance()
    const code = Form.useWatch("bankCode", form)
    const [banks, setBanks] = useState<BankOption[]>([])
    const [error, setError] = useState("")
    const [loading, setLoading] = useState(true)
    useEffect(() => {
        if (!token || !accountSetId) return
        let cancelled = false
        void new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsBanksGet({ accountSetId }).then(list => {
            if (!cancelled) { setBanks(list); setLoading(false); setError("") }
        }).catch(async err => {
            const text = await apiErrorMessage(err, "加载银行目录失败，请重新打开表单。")
            if (!cancelled) { setError(text); setLoading(false) }
        })
        return () => { cancelled = true }
    }, [accountSetId, token])
    const options = banks.map(b => ({ value: b.code, label: b.name }))
    if (!banks.length) options.push({ value: HANGZHOU_BANK_CODE, label: "杭州银行" })
    options.sort((a, b) => Number(b.value === HANGZHOU_BANK_CODE) - Number(a.value === HANGZHOU_BANK_CODE))
    return <Form.Item label="银行" name="bankCode" rules={[{ required: true, message: "请选择银行" }]}
        extra={error || (code && code !== HANGZHOU_BANK_CODE ? BANK_SUPPORT_HINT : undefined)}>
        <Select showSearch={{ optionFilterProp: "label" }} loading={loading} placeholder="请选择银行" options={options} />
    </Form.Item>
}
