import { Alert } from "antd";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet";
import { TaxCertificateIssue } from "./TaxCertificateIssue";

export function TaxCertificatePage() {
    const account = useCurrentAccountSet();
    const accountSetId = useCurrentAccountSetId() ?? "";
    if (!account) return <Alert type="info" title="正在确认当前账套的报税资料。" />;
    const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
    return <TaxCertificateIssue key={`${accountSetId}:${taxpayerNumber}`} accountSetId={accountSetId} taxpayerNumber={taxpayerNumber} account={account} />;
}
