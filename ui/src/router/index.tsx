import { createBrowserRouter, Navigate, Outlet, useLocation } from "react-router";
import type { ReactNode } from "react";

import Login from "@/pages/login/Login";
import Landing from "@/pages/landing";
import DashboardHome from "@/pages/dashboard";
import CashJournal from "@/pages/funds/cash-journal";
import EntryCategories from "@/pages/funds/entry-categories";
import Transfer from "@/pages/funds/transfer";
import FundReport from "@/pages/funds/report";
import FundReconciliation from "@/pages/funds/reconciliation";
import TrialBalance from "@/pages/ledger/trial-balance";
import SubsidiaryLedger from "@/pages/ledger/subsidiary";
import GeneralLedger from "@/pages/ledger/general";
import VoucherJournal from "@/pages/ledger/journal";
import VoucherSummary from "@/pages/ledger/voucher-summary";
import MultiColumnLedger from "@/pages/ledger/multi-column";
import AssistBalance from "@/pages/ledger/assist-balance";
import AssistSubsidiary from "@/pages/ledger/assist-subsidiary";
import AssistCombine from "@/pages/ledger/assist-combine";
import AgeingAnalysis from "@/pages/ledger/ageing";
import VoucherManage from "@/pages/vouchers/manage";
import BalanceSheet from "@/pages/reports/balance-sheet";
import IncomeStatement from "@/pages/reports/income-statement";
import Accounts from "@/pages/settings/accounts";
import AccountSets from "@/pages/settings/account-sets";
import OpeningBalances from "@/pages/settings/opening-balances";
import AssistItems from "@/pages/settings/assist-items";
import Closing from "@/pages/closing";
import ComingSoon from "@/pages/dev/ComingSoon";
import DashboardLayout from "@/components/layout/dashboard/DashboardLayout";
import { useAuth } from "@/auth/AuthContext";
import { AccountSetsProvider, useAccountSets } from "@/accountSets/AccountSetsContext";

// 主流代账软件风格页面：已接入真实后端，挂载在账套路由下（与既有实页互补）。
import LegacySoftwareERecord from "@/pages/legacy/legacy-erecord";
import { VoucherNew } from "@/pages/legacy/legacy-vouchers";
import { LegacySoftwareDepositJournal, LegacySoftwareDraft, LegacySoftwareAccountSettings } from "@/pages/legacy/legacy-funds";
import {
    LegacySoftwareInvoiceFetch,
    LegacySoftwareSalesInvoice,
    LegacySoftwarePurchaseInvoice,
    LegacySoftwareExpenseBill,
    LegacySoftwareInvoiceSummary,
    LegacySoftwareInvoiceRisk,
    LegacySoftwareSpb,
    LegacySoftwareTaxLogin,
    LegacySoftwareBankLink,
} from "@/pages/legacy/legacy-invoice";
import LegacySoftwarePro from "@/pages/legacy/legacy-pro";
import {
    LegacySoftwareSalaryEmployee,
    LegacySoftwareSalaryInsurance,
    LegacySoftwareSalaryManage,
    LegacySoftwareSalarySummary,
} from "@/pages/legacy/legacy-salary";
import {
    LegacySoftwareAssetCategory,
    LegacySoftwareAssetCheck,
    LegacySoftwareAssetDepreciation,
    LegacySoftwareAssetManage,
    LegacySoftwareAssetSummary,
} from "@/pages/legacy/legacy-assets";
import {
    LegacySoftwareIncomeQuarter,
    LegacySoftwareCashFlow,
    LegacySoftwareCashFlowQuarter,
    LegacySoftwareStandardCashFlow,
    LegacySoftwareDepartmentIncome,
    LegacySoftwareProjectIncome,
    LegacySoftwarePivot,
    LegacySoftwareExpenseDetail,
    LegacySoftwareEquityChange,
    LegacySoftwareTaxReport,
    LegacySoftwareFinancialSummary,
} from "@/pages/legacy/legacy-reports";
import {
    LegacySoftwareCurrency,
    LegacySoftwareVoucherWord,
    LegacySoftwareVoucherTemplate,
    LegacySoftwarePermission,
    LegacySoftwareBoss,
    LegacySoftwareBackup,
    LegacySoftwareLog,
    LegacySoftwareEisRelation,
    LegacySoftwareScmRelation,
    LegacySoftwareImportOld,
    LegacySoftwareReinit,
} from "@/pages/legacy/legacy-settings";

/** 校验令牌期间的占位界面，避免闪烁跳转。 */
function AuthLoading() {
    return (
        <div className="flex min-h-svh items-center justify-center text-muted-foreground">
            正在加载…
        </div>
    );
}

/** 需要登录才能访问；未登录时跳转到登录页并记录来源。 */
function RequireAuth({ children }: { children: ReactNode }) {
    const { status } = useAuth();
    const location = useLocation();

    if (status === "loading") return <AuthLoading />;
    if (status !== "authenticated") {
        return <Navigate to="/login" replace state={{ from: location.pathname }} />;
    }
    return <>{children}</>;
}

/** 已登录用户访问登录页时直接回到首页。 */
function RedirectIfAuthed({ children }: { children: ReactNode }) {
    const { status } = useAuth();

    if (status === "loading") return <AuthLoading />;
    if (status === "authenticated") return <Navigate to="/app" replace />;
    return <>{children}</>;
}

/**
 * 根路径落地：解析默认账套后跳转到「/{accountSetId}」。
 * 无任何账套时提示先创建账套。
 */
function DefaultAccountSetRedirect() {
    const { loading, defaultId, error } = useAccountSets();

    if (loading) return <AuthLoading />;
    if (error) {
        return (
            <div className="flex min-h-svh items-center justify-center text-destructive">
                {error}
            </div>
        );
    }
    if (!defaultId) {
        return (
            <div className="flex min-h-svh flex-col items-center justify-center gap-2 text-muted-foreground">
                <span>尚未创建任何账套。</span>
                <span className="text-sm">请联系管理员在后台创建账套后再使用。</span>
            </div>
        );
    }
    return <Navigate to={`/${defaultId}`} replace />;
}

const router = createBrowserRouter([
    // 公开官网首页，右上角提供登录入口，无需登录即可访问。
    {
        path: "/",
        element: <Landing />,
    },
    // 受保护的应用区：登录后可访问，统一挂载账套上下文。
    {
        element: (
            <RequireAuth>
                <AccountSetsProvider>
                    <Outlet />
                </AccountSetsProvider>
            </RequireAuth>
        ),
        children: [
            // 登录后的默认落地：解析默认账套并跳转到 /{accountSetId}。
            { path: "app", element: <DefaultAccountSetRedirect /> },
            {
                // 账套 id 作为路由第一段，其下所有页面均归属该账套。
                path: ":accountSetId",
                element: <DashboardLayout />,
                children: [
                    { index: true, element: <DashboardHome /> },
                    { path: "dev", element: <ComingSoon /> },
                    { path: "funds/cash-journal", element: <CashJournal /> },
                    { path: "funds/entry-categories", element: <EntryCategories /> },
                    { path: "funds/transfer", element: <Transfer /> },
                    { path: "funds/report", element: <FundReport /> },
                    { path: "funds/reconciliation", element: <FundReconciliation /> },
                    { path: "ledger/trial-balance", element: <TrialBalance /> },
                    { path: "ledger/subsidiary", element: <SubsidiaryLedger /> },
                    { path: "ledger/general", element: <GeneralLedger /> },
                    { path: "ledger/journal", element: <VoucherJournal /> },
                    { path: "ledger/voucher-summary", element: <VoucherSummary /> },
                    { path: "ledger/multi-column", element: <MultiColumnLedger /> },
                    { path: "ledger/assist-balance", element: <AssistBalance /> },
                    { path: "ledger/assist-subsidiary", element: <AssistSubsidiary /> },
                    { path: "ledger/assist-combine", element: <AssistCombine /> },
                    { path: "ledger/ageing", element: <AgeingAnalysis /> },
                    { path: "vouchers/manage", element: <VoucherManage /> },
                    { path: "reports/balance-sheet", element: <BalanceSheet /> },
                    { path: "reports/income-statement", element: <IncomeStatement /> },
                    { path: "settings/accounts", element: <Accounts /> },
                    { path: "settings/account-sets", element: <AccountSets /> },
                    { path: "settings/opening-balances", element: <OpeningBalances /> },
                    { path: "settings/assist-items", element: <AssistItems /> },
                    { path: "closing", element: <Closing /> },
                    // —— 按主流代账软件菜单层级补齐的页面（复刻实现，mock 数据） ——
                    { path: "vouchers/new", element: <VoucherNew /> },
                    { path: "vouchers/erecord", element: <LegacySoftwareERecord /> },
                    { path: "vouchers/spb", element: <LegacySoftwareSpb /> },
                    { path: "funds/deposit-journal", element: <LegacySoftwareDepositJournal /> },
                    { path: "funds/draft", element: <LegacySoftwareDraft /> },
                    { path: "funds/bank-link", element: <LegacySoftwareBankLink /> },
                    { path: "funds/account", element: <LegacySoftwareAccountSettings /> },
                    { path: "invoices/fetch", element: <LegacySoftwareInvoiceFetch /> },
                    { path: "invoices/sales", element: <LegacySoftwareSalesInvoice /> },
                    { path: "invoices/purchase", element: <LegacySoftwarePurchaseInvoice /> },
                    { path: "invoices/expense", element: <LegacySoftwareExpenseBill /> },
                    { path: "invoices/summary", element: <LegacySoftwareInvoiceSummary /> },
                    { path: "invoices/risk", element: <LegacySoftwareInvoiceRisk /> },
                    { path: "salary/manage", element: <LegacySoftwareSalaryManage /> },
                    { path: "salary/employee", element: <LegacySoftwareSalaryEmployee /> },
                    { path: "salary/summary", element: <LegacySoftwareSalarySummary /> },
                    { path: "salary/insurance", element: <LegacySoftwareSalaryInsurance /> },
                    { path: "assets/manage", element: <LegacySoftwareAssetManage /> },
                    { path: "assets/depreciation", element: <LegacySoftwareAssetDepreciation /> },
                    { path: "assets/summary", element: <LegacySoftwareAssetSummary /> },
                    { path: "assets/category", element: <LegacySoftwareAssetCategory /> },
                    { path: "assets/check", element: <LegacySoftwareAssetCheck /> },
                    { path: "reports/income-quarter", element: <LegacySoftwareIncomeQuarter /> },
                    { path: "reports/cash-flow", element: <LegacySoftwareCashFlow /> },
                    { path: "reports/cash-flow-quarter", element: <LegacySoftwareCashFlowQuarter /> },
                    { path: "reports/standard-cash-flow", element: <LegacySoftwareStandardCashFlow /> },
                    { path: "reports/department-income", element: <LegacySoftwareDepartmentIncome /> },
                    { path: "reports/project-income", element: <LegacySoftwareProjectIncome /> },
                    { path: "reports/pivot", element: <LegacySoftwarePivot /> },
                    { path: "reports/expense", element: <LegacySoftwareExpenseDetail /> },
                    { path: "reports/equity-change", element: <LegacySoftwareEquityChange /> },
                    { path: "reports/tax", element: <LegacySoftwareTaxReport /> },
                    { path: "reports/financial-summary", element: <LegacySoftwareFinancialSummary /> },
                    { path: "tax/login", element: <LegacySoftwareTaxLogin /> },
                    { path: "settings/currency", element: <LegacySoftwareCurrency /> },
                    { path: "settings/voucher-word", element: <LegacySoftwareVoucherWord /> },
                    { path: "settings/voucher-template", element: <LegacySoftwareVoucherTemplate /> },
                    { path: "settings/permission", element: <LegacySoftwarePermission /> },
                    { path: "settings/boss", element: <LegacySoftwareBoss /> },
                    { path: "settings/backup", element: <LegacySoftwareBackup /> },
                    { path: "settings/log", element: <LegacySoftwareLog /> },
                    { path: "settings/eis-relation", element: <LegacySoftwareEisRelation /> },
                    { path: "settings/scm-relation", element: <LegacySoftwareScmRelation /> },
                    { path: "settings/import-old", element: <LegacySoftwareImportOld /> },
                    { path: "settings/reinit", element: <LegacySoftwareReinit /> },
                    { path: "pro", element: <LegacySoftwarePro /> },
                ],
            },
        ],
    },
    {
        path: "/login",
        element: (
            <RedirectIfAuthed>
                <Login />
            </RedirectIfAuthed>
        ),
    },
]);

export default router;
