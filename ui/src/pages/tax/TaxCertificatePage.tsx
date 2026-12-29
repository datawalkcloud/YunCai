import { TaxDocumentCheck } from "./TaxDocumentCheck";
import { Alert, Tabs } from "antd";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { TaxCertificateIssue } from "./TaxCertificateIssue";

export function TaxCertificatePage() {
    const account = useCurrentAccountSet();
    const accountSetId = useCurrentAccountSetId() ?? "";
    if (!account) return <Alert type="info" title="正在确认当前账套的报税资料。" />;
    const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
    return <Tabs key={`${accountSetId}:${taxpayerNumber}`} items={[
        { key: "table", label: "表格式", children: <TaxCertificateIssue accountSetId={accountSetId} taxpayerNumber={taxpayerNumber} account={account} /> },
        { key: "document", label: "文书式核对", children: <TaxDocumentCheck accountSetId={accountSetId} account={account} /> },
    ]} />;
}
