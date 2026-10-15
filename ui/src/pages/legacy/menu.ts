/**
 * 主流代账软件 J6 侧栏菜单树（与在线系统菜单结构 1:1）。
 * 路由均为 /legacy 下的相对路径。
 */
import type { ComponentType } from "react";
import {
    BankOutlined,
    BookOutlined,
    CalendarOutlined,
    CrownOutlined,
    FileDoneOutlined,
    FileTextOutlined,
    FundOutlined,
    HomeOutlined,
    ProfileOutlined,
    SettingOutlined,
    TeamOutlined,
    WalletOutlined,
} from "@ant-design/icons";

export interface LegacySoftwareMenuChild {
    label: string;
    path: string;
}

export interface LegacySoftwareMenuItem {
    label: string;
    icon: ComponentType<{ className?: string }>;
    path?: string;
    children?: LegacySoftwareMenuChild[];
}

export const LEGACY_MENU: LegacySoftwareMenuItem[] = [
    { label: "首页", icon: HomeOutlined, path: "/legacy/home" },
    {
        label: "凭证",
        icon: BookOutlined,
        children: [
            { label: "新增凭证", path: "/legacy/voucher/new" },
            { label: "查看凭证", path: "/legacy/voucher/list" },
            { label: "会计电子档案", path: "/legacy/erecord" },
            { label: "收票宝", path: "/legacy/spb" },
        ],
    },
    {
        label: "资金",
        icon: WalletOutlined,
        children: [
            { label: "现金日记账", path: "/legacy/funds/cash-journal" },
            { label: "银行日记账", path: "/legacy/funds/deposit-journal" },
            { label: "内部转账", path: "/legacy/funds/transfer" },
            { label: "票据管理", path: "/legacy/funds/draft" },
            { label: "资金报表", path: "/legacy/funds/report" },
            { label: "核对总账", path: "/legacy/funds/check" },
            { label: "收支类别", path: "/legacy/funds/ie-type" },
            { label: "银企互联", path: "/legacy/funds/bank-link" },
            { label: "账户设置", path: "/legacy/funds/account" },
        ],
    },
    {
        label: "发票",
        icon: ProfileOutlined,
        children: [
            { label: "一键取票", path: "/legacy/invoice/fetch" },
            { label: "销项发票", path: "/legacy/invoice/sales" },
            { label: "进项发票", path: "/legacy/invoice/purchase" },
            { label: "费用单据", path: "/legacy/invoice/expense" },
            { label: "发票资金一览表", path: "/legacy/invoice/summary" },
            { label: "发票风险分析", path: "/legacy/invoice/risk" },
        ],
    },
    {
        label: "工资",
        icon: TeamOutlined,
        children: [
            { label: "工资管理", path: "/legacy/salary/manage" },
            { label: "员工信息", path: "/legacy/salary/employee" },
            { label: "工资统计表", path: "/legacy/salary/summary" },
            { label: "五险一金设置", path: "/legacy/salary/insurance" },
        ],
    },
    {
        label: "资产",
        icon: BankOutlined,
        children: [
            { label: "资产管理", path: "/legacy/asset/manage" },
            { label: "折旧摊销明细表", path: "/legacy/asset/depreciation" },
            { label: "资产汇总表", path: "/legacy/asset/summary" },
            { label: "资产类别设置", path: "/legacy/asset/category" },
            { label: "资产核对总账", path: "/legacy/asset/check" },
        ],
    },
    { label: "期末结转", icon: CalendarOutlined, path: "/legacy/closing" },
    {
        label: "账簿",
        icon: FileTextOutlined,
        children: [
            { label: "明细账", path: "/legacy/ledger/subsidiary" },
            { label: "总账", path: "/legacy/ledger/general" },
            { label: "科目余额表", path: "/legacy/ledger/trial-balance" },
            { label: "凭证汇总表", path: "/legacy/ledger/voucher-summary" },
            { label: "序时账", path: "/legacy/ledger/journal" },
            { label: "核算项目明细账", path: "/legacy/ledger/assist-subsidiary" },
            { label: "核算项目余额表", path: "/legacy/ledger/assist-balance" },
            { label: "核算项目组合表", path: "/legacy/ledger/assist-combine" },
            { label: "多栏账", path: "/legacy/ledger/multi-column" },
            { label: "账龄分析表", path: "/legacy/ledger/ageing" },
        ],
    },
    {
        label: "报表",
        icon: FundOutlined,
        children: [
            { label: "资产负债表", path: "/legacy/report/balance-sheet" },
            { label: "利润表", path: "/legacy/report/income" },
            { label: "利润表季报", path: "/legacy/report/income-quarter" },
            { label: "现金流量表", path: "/legacy/report/cash-flow" },
            { label: "现金流量表季报", path: "/legacy/report/cash-flow-quarter" },
            { label: "标准现金流量表", path: "/legacy/report/standard-cash-flow" },
            { label: "部门利润表", path: "/legacy/report/department-income" },
            { label: "项目利润表", path: "/legacy/report/project-income" },
            { label: "数据透视表", path: "/legacy/report/pivot" },
            { label: "费用明细表", path: "/legacy/report/expense" },
            { label: "所有者权益变动表", path: "/legacy/report/equity-change" },
            { label: "纳税统计表", path: "/legacy/report/tax" },
            { label: "财务概要信息", path: "/legacy/report/financial-summary" },
        ],
    },
    {
        label: "一键报税",
        icon: FileDoneOutlined,
        children: [{ label: "一键登录税局", path: "/legacy/tax/login" }],
    },
    {
        label: "设置",
        icon: SettingOutlined,
        children: [
            { label: "账套", path: "/legacy/settings/account-sets" },
            { label: "科目", path: "/legacy/settings/accounts" },
            { label: "期初", path: "/legacy/settings/opening" },
            { label: "币别", path: "/legacy/settings/currency" },
            { label: "凭证字", path: "/legacy/settings/voucher-word" },
            { label: "辅助核算", path: "/legacy/settings/assist" },
            { label: "凭证模板", path: "/legacy/settings/voucher-template" },
            { label: "权限设置", path: "/legacy/settings/permission" },
            { label: "老板看账", path: "/legacy/settings/boss" },
            { label: "备份恢复", path: "/legacy/settings/backup" },
            { label: "操作日志", path: "/legacy/settings/log" },
            { label: "关联云发票", path: "/legacy/settings/eis-relation" },
            { label: "关联进销存", path: "/legacy/settings/scm-relation" },
            { label: "旧账导入", path: "/legacy/settings/import-old" },
            { label: "重新初始化", path: "/legacy/settings/reinit" },
        ],
    },
];

/** 底部固定项（原版点击打开付费对比页）。 */
export const LEGACY_EXTRA = { label: "升级专业版", icon: CrownOutlined, path: "/legacy/pro" };

/** 依据路径找到页名（页签条用）。 */
export function menuTitleOf(pathname: string): string | undefined {
    if (pathname === LEGACY_EXTRA.path) return LEGACY_EXTRA.label;
    for (const m of LEGACY_MENU) {
        if (m.path === pathname) return m.label;
        for (const c of m.children ?? []) if (c.path === pathname) return c.label;
    }
    return undefined;
}

/** 依据路径找到所属模块（侧栏展开态用）。 */
export function moduleOf(pathname: string): LegacySoftwareMenuItem | undefined {
    return LEGACY_MENU.find(
        (m) => m.path === pathname || (m.children ?? []).some((c) => c.path === pathname),
    );
}
