/** 现金流水（出纳台账，流水 → 生成凭证）：账页实现见 @/pages/funds/journal-ledger（与银行流水共用）。 */
import { JournalLedgerPage } from "@/pages/funds/journal-ledger"

export default function CashJournalPage() {
    return <JournalLedgerPage journalType={1} seqPrefix="1-001" />
}
