import {
    AddCircleIcon,
    AdjustmentIcon,
    BillIcon,
    BookOpenIcon,
    BrowseIcon,
    Building1Icon,
    Building2Icon,
    Calculator1Icon,
    CalendarIcon,
    ChartBarIcon,
    ChartLineIcon,
    ChartPieIcon,
    CloudDownloadIcon,
    ComponentGridIcon,
    CreditcardIcon,
    CurrencyExchangeIcon,
    DownloadIcon,
    ErrorTriangleIcon,
    FileCopyIcon,
    FileIcon,
    FileSearchIcon,
    FlagIcon,
    FolderIcon,
    FolderOpenIcon,
    HardDiskStorageIcon,
    InfoCircleIcon,
    KeyIcon,
    LayersIcon,
    LinkIcon,
    MoneyIcon,
    QueueIcon,
    RefreshIcon,
    SecuredIcon,
    SettingIcon,
    SwapIcon,
    TableIcon,
    TagIcon,
    TaskCheckedIcon,
    TicketIcon,
    TimeIcon,
    UploadIcon,
    UserIcon,
    UsergroupIcon,
    ViewColumnIcon,
    ViewListIcon,
    ViewModuleIcon,
    WalletIcon,
} from "tdesign-icons-react";

/* ------------------------------------------------------------------ */
/*  菜单模型：to 为账套下的相对子路径（每项都有真实链接）。                */
/*  带 children 的是折叠分组；无 children 的是直达项（如期末结转）。        */
/*  wip 项 J6 的原位置归入各分组，仅标记「需第三方渠道、尚未接入」   */
/*  （见 docs/J6功能差距清单.md 第四节）。                            */
/* ------------------------------------------------------------------ */

const leafIcon = "size-[16px]";

export type MenuLeaf = { label: string; wip?: boolean; to: string; icon: React.ReactNode };
export type MenuGroup = { label: string; icon: React.ReactNode; to?: string; wip?: boolean; children?: MenuLeaf[] };
/**
 * 一级分类。to 为点击分类后进入的账套相对子路径（空串 = 首页）；
 * 两个分类共用同一套外壳，切换分类只换侧栏菜单与顶栏右侧的期间控件。
 * home 表示该分类是否有首页可回：记账有，报税没有（侧栏与页签条都不出现「首页」）。
 */
export type MenuCategory = {
    label: string;
    to: string;
    groups: MenuGroup[];
    home?: boolean;
    icon: React.ReactNode;
};

/** 记账分类的分组层级：与 J6 一致（凭证/资金/发票/工资/资产/期末结转/账簿/报表/设置）。 */
const accountingGroups: MenuGroup[] = [
    {
        label: "凭证",
        icon: <FileIcon className="size-[17px]" />,
        children: [
            { label: "新增凭证", to: "vouchers/new", icon: <AddCircleIcon className={leafIcon} /> },
            { label: "查看凭证", to: "vouchers/manage", icon: <FileSearchIcon className={leafIcon} /> },
            { label: "会计电子档案", to: "vouchers/erecord", icon: <FolderOpenIcon className={leafIcon} /> },
            { label: "收票宝", to: "vouchers/spb", wip: true, icon: <BillIcon className={leafIcon} /> },
        ],
    },
    {
        label: "资金",
        icon: <WalletIcon className="size-[17px]" />,
        children: [
            { label: "现金日记账", to: "funds/cash-journal", icon: <MoneyIcon className={leafIcon} /> },
            { label: "银行日记账", to: "funds/deposit-journal", icon: <Building1Icon className={leafIcon} /> },
            { label: "内部转账", to: "funds/transfer", icon: <SwapIcon className={leafIcon} /> },
            { label: "票据管理", to: "funds/draft", icon: <TicketIcon className={leafIcon} /> },
            { label: "资金报表", to: "funds/report", icon: <ChartBarIcon className={leafIcon} /> },
            { label: "核对总账", to: "funds/reconciliation", icon: <TaskCheckedIcon className={leafIcon} /> },
            { label: "收支类别", to: "funds/entry-categories", icon: <TagIcon className={leafIcon} /> },
            { label: "银企互联", to: "funds/bank-link", wip: true, icon: <LinkIcon className={leafIcon} /> },
            { label: "账户设置", to: "funds/account", icon: <CreditcardIcon className={leafIcon} /> },
        ],
    },
    {
        label: "发票",
        icon: <BillIcon className="size-[17px]" />,
        children: [
            { label: "一键取票", to: "invoices/fetch", icon: <CloudDownloadIcon className={leafIcon} /> },
            { label: "销项发票", to: "invoices/sales", icon: <UploadIcon className={leafIcon} /> },
            { label: "进项发票", to: "invoices/purchase", icon: <DownloadIcon className={leafIcon} /> },
            { label: "费用单据", to: "invoices/expense", icon: <FileIcon className={leafIcon} /> },
            { label: "增值税测算", to: "invoices/vat-calc", icon: <Calculator1Icon className={leafIcon} /> },
            { label: "无票业务入账", to: "uninvoiced/booking", icon: <FileSearchIcon className={leafIcon} /> },
            { label: "凭证模板", to: "invoices/voucher-template", icon: <ViewListIcon className={leafIcon} /> },
            { label: "发票资金一览表", to: "invoices/summary", icon: <TableIcon className={leafIcon} /> },
            { label: "发票风险分析", to: "invoices/risk", wip: true, icon: <ErrorTriangleIcon className={leafIcon} /> },
        ],
    },
    {
        label: "工资",
        icon: <UsergroupIcon className="size-[17px]" />,
        children: [
            { label: "工资管理", to: "salary/manage", icon: <MoneyIcon className={leafIcon} /> },
            { label: "员工信息", to: "salary/employee", icon: <UserIcon className={leafIcon} /> },
            { label: "工资统计表", to: "salary/summary", icon: <ChartPieIcon className={leafIcon} /> },
            { label: "五险一金设置", to: "salary/insurance", icon: <SecuredIcon className={leafIcon} /> },
        ],
    },
    {
        label: "资产",
        icon: <Building2Icon className="size-[17px]" />,
        children: [
            { label: "资产管理", to: "assets/manage", icon: <ComponentGridIcon className={leafIcon} /> },
            { label: "折旧摊销明细表", to: "assets/depreciation", icon: <ChartBarIcon className={leafIcon} /> },
            { label: "资产汇总表", to: "assets/summary", icon: <TableIcon className={leafIcon} /> },
            { label: "资产类别设置", to: "assets/category", icon: <TagIcon className={leafIcon} /> },
            { label: "资产核对总账", to: "assets/check", icon: <TaskCheckedIcon className={leafIcon} /> },
        ],
    },
    { label: "期末结转", icon: <CalendarIcon className="size-[17px]" />, to: "closing" },
    { label: "预提摊销", icon: <Calculator1Icon className="size-[17px]" />, to: "closing/amortization" },
    {
        label: "账簿",
        icon: <BookOpenIcon className="size-[17px]" />,
        children: [
            { label: "明细账", to: "ledger/subsidiary", icon: <ViewListIcon className={leafIcon} /> },
            { label: "总账", to: "ledger/general", icon: <BookOpenIcon className={leafIcon} /> },
            { label: "科目余额表", to: "ledger/trial-balance", icon: <TableIcon className={leafIcon} /> },
            { label: "凭证汇总表", to: "ledger/voucher-summary", icon: <ViewModuleIcon className={leafIcon} /> },
            { label: "序时账", to: "ledger/journal", icon: <QueueIcon className={leafIcon} /> },
            { label: "核算项目明细账", to: "ledger/assist-subsidiary", icon: <ViewListIcon className={leafIcon} /> },
            { label: "核算项目余额表", to: "ledger/assist-balance", icon: <TableIcon className={leafIcon} /> },
            { label: "核算项目组合表", to: "ledger/assist-combine", icon: <ViewModuleIcon className={leafIcon} /> },
            { label: "多栏账", to: "ledger/multi-column", icon: <ViewColumnIcon className={leafIcon} /> },
            { label: "账龄分析表", to: "ledger/ageing", icon: <TimeIcon className={leafIcon} /> },
            { label: "往来核销", to: "ledger/settlement", icon: <LinkIcon className={leafIcon} /> },
        ],
    },
    {
        label: "报表",
        icon: <ChartBarIcon className="size-[17px]" />,
        children: [
            { label: "预算管理", to: "budget/manage", icon: <ChartBarIcon className={leafIcon} /> },
            { label: "资产负债表", to: "reports/balance-sheet", icon: <TableIcon className={leafIcon} /> },
            { label: "利润表", to: "reports/income-statement", icon: <ChartLineIcon className={leafIcon} /> },
            { label: "利润表季报", to: "reports/income-quarter", icon: <ChartLineIcon className={leafIcon} /> },
            { label: "现金流量表", to: "reports/cash-flow", icon: <MoneyIcon className={leafIcon} /> },
            { label: "现金流量表季报", to: "reports/cash-flow-quarter", icon: <MoneyIcon className={leafIcon} /> },
            { label: "标准现金流量表", to: "reports/standard-cash-flow", icon: <MoneyIcon className={leafIcon} /> },
            { label: "部门利润表", to: "reports/department-income", icon: <Building2Icon className={leafIcon} /> },
            { label: "项目利润表", to: "reports/project-income", icon: <FolderIcon className={leafIcon} /> },
            { label: "数据透视表", to: "reports/pivot", icon: <TableIcon className={leafIcon} /> },
            { label: "费用明细表", to: "reports/expense", icon: <BillIcon className={leafIcon} /> },
            { label: "所有者权益变动表", to: "reports/equity-change", icon: <SwapIcon className={leafIcon} /> },
            { label: "纳税统计表", to: "reports/tax", icon: <BillIcon className={leafIcon} /> },
            { label: "财务概要信息", to: "reports/financial-summary", icon: <InfoCircleIcon className={leafIcon} /> },
        ],
    },
    {
        label: "设置",
        icon: <SettingIcon className="size-[17px]" />,
        children: [
            { label: "账套", to: "settings/account-sets", icon: <Building2Icon className={leafIcon} /> },
            { label: "科目", to: "settings/accounts", icon: <LayersIcon className={leafIcon} /> },
            { label: "期初", to: "settings/opening-balances", icon: <FlagIcon className={leafIcon} /> },
            { label: "币别", to: "settings/currency", icon: <CurrencyExchangeIcon className={leafIcon} /> },
            { label: "凭证字", to: "settings/voucher-word", icon: <TagIcon className={leafIcon} /> },
            { label: "辅助核算", to: "settings/assist-items", icon: <AdjustmentIcon className={leafIcon} /> },
            { label: "凭证模板", to: "settings/voucher-template", icon: <FileCopyIcon className={leafIcon} /> },
            { label: "权限设置", to: "settings/permission", icon: <SecuredIcon className={leafIcon} /> },
            { label: "老板看账", to: "settings/boss", icon: <BrowseIcon className={leafIcon} /> },
            { label: "备份恢复", to: "settings/backup", icon: <HardDiskStorageIcon className={leafIcon} /> },
            { label: "旧账导入", to: "settings/import-old", icon: <UploadIcon className={leafIcon} /> },
            { label: "操作日志", to: "settings/log", icon: <TimeIcon className={leafIcon} /> },
            { label: "关联云发票", to: "settings/eis-relation", wip: true, icon: <LinkIcon className={leafIcon} /> },
            { label: "重新初始化", to: "settings/reinit", icon: <RefreshIcon className={leafIcon} /> },
        ],
    },
];

/** 报税分类的菜单：与原智能报税工作台的左侧导航一一对应，每项都是账套下的独立页面。 */
const taxGroups: MenuGroup[] = [
    { label: "发票获取", icon: <CloudDownloadIcon className="size-[17px]" />, to: "tax/fetch" },
    { label: "税种申报", icon: <TaskCheckedIcon className="size-[17px]" />, to: "tax/declare" },
    { label: "作废与更正", icon: <RefreshIcon className="size-[17px]" />, to: "tax/correction" },
    {
        label: "税费缴纳",
        icon: <MoneyIcon className="size-[17px]" />,
        children: [
            { label: "缴税", to: "tax/pay", icon: <WalletIcon className={leafIcon} /> },
            { label: "缴款信息查询", to: "tax/payment-query", icon: <FileSearchIcon className={leafIcon} /> },
            { label: "开具完税证明", to: "tax/certificate", icon: <BillIcon className={leafIcon} /> },
            { label: "下载完税证明", to: "tax/certificate-download", icon: <FolderOpenIcon className={leafIcon} /> },
        ],
    },
    { label: "报表查询", icon: <ChartBarIcon className="size-[17px]" />, to: "tax/reports" },
    {
        label: "个税申报",
        icon: <UsergroupIcon className="size-[17px]" />,
        children: [
            { label: "人员管理", to: "tax/iit/people", icon: <UserIcon className={leafIcon} /> },
            { label: "报表填写", to: "tax/iit/report", icon: <FileIcon className={leafIcon} /> },
            { label: "申报缴款", to: "tax/iit/pay", icon: <MoneyIcon className={leafIcon} /> },
            { label: "查询统计", to: "tax/iit/stats", icon: <ChartPieIcon className={leafIcon} /> },
        ],
    },
    { label: "税费种管理", icon: <AdjustmentIcon className="size-[17px]" />, to: "tax/kinds" },
    { label: "报税设置", icon: <SettingIcon className="size-[17px]" />, to: "tax/settings" },
    { label: "任务中心", icon: <QueueIcon className="size-[17px]" />, to: "tax/tasks" },
    { label: "电子税务局", icon: <KeyIcon className="size-[17px]" />, to: "tax/login" },
];

export const menuCategories: MenuCategory[] = [
    {
        label: "记账",
        to: "",
        groups: accountingGroups,
        home: true,
        icon: <BookOpenIcon className="size-[16px]" />,
    },
    {
        label: "报税",
        to: "tax/fetch",
        groups: taxGroups,
        home: false,
        icon: <BillIcon className="size-[16px]" />,
    },
];

const allGroups: MenuGroup[] = menuCategories.flatMap((category) => category.groups);

/** 相对路径 → 菜单标题（首页单独处理，不在分组里）。顶部页签靠它取名。 */
export const ROUTE_TITLES: Record<string, string> = (() => {
    // profile / tickets 不在侧栏菜单里（分别走头像菜单、顶栏反馈菜单进入），单独登记标题供壳层页头取用。
    const map: Record<string, string> = { profile: "个人中心", "settings/tickets": "工单中心" };
    for (const group of allGroups) {
        if (group.to) map[group.to] = group.label;
        for (const child of group.children ?? []) map[child.to] = child.label;
    }
    return map;
})();

/** 当前相对路径所属的一级分类；首页与未收录路径归入记账。 */
export function findCategoryOf(tabKey: string): MenuCategory {
    return (
        menuCategories.find((category) =>
            category.groups.some((group) => group.to === tabKey || group.children?.some((leaf) => leaf.to === tabKey)),
        ) ?? menuCategories[0]
    );
}

/** 带路径参数的详情页：精确匹配不到时，按前缀兜底标题。 */
const ROUTE_TITLE_PREFIXES: readonly [string, string][] = [["settings/tickets/", "工单详情"]];

/**
 * 壳层页头 / 页签带显示的标题：精确命中 → 参数路由前缀 → 所属分类兜底。
 * 未收录在菜单里的独立页（如工单）若直接落到分类，会被错标成「记账」，故先查标题表。
 */
export function resolveRouteTitle(tabKey: string): string {
    if (ROUTE_TITLES[tabKey]) return ROUTE_TITLES[tabKey];
    const hit = ROUTE_TITLE_PREFIXES.find(([prefix]) => tabKey.startsWith(prefix));
    return hit ? hit[1] : findCategoryOf(tabKey).label;
}

/* ------------------------------------------------------------------ */
/*  菜单可见性：路径 → 权限键，与后端 AccountSetAccessFilter 的模块映射一致。 */
/* ------------------------------------------------------------------ */

/** 精确覆盖项优先于按一级目录的兜底映射。 */
const ROUTE_PERMISSION_OVERRIDES: Record<string, string> = {
    "settings/accounts": "accounts.view",
    "settings/opening-balances": "accounts.view",
    "settings/assist-items": "assist.view",
    "settings/import-old": "accounts.import",
    "settings/permission": "settings.edit",
    "settings/log": "operationlog.view",
    "settings/backup": "backup.view",
    "settings/reinit": "reinit.execute",
    "settings/boss": "reports.view",
    "vouchers/erecord": "archives.view",
};

/** 一级目录 → 查看权限键。 */
const MODULE_VIEW_PERMISSIONS: Record<string, string> = {
    vouchers: "vouchers.view",
    funds: "funds.view",
    invoices: "invoices.view",
    uninvoiced: "uninvoiced.view",
    salary: "salary.view",
    assets: "assets.view",
    closing: "closing.view",
    ledger: "ledgers.view",
    reports: "reports.view",
    settings: "settings.view",
    tax: "tax.view",
    budget: "budget.view",
};

/** 菜单路径需要的权限键；首页返回 null 表示所有成员可见。 */
export function permissionOfRoute(to?: string): string | null {
    if (!to) return null;
    if (ROUTE_PERMISSION_OVERRIDES[to]) return ROUTE_PERMISSION_OVERRIDES[to];
    const segment = to.split("/")[0];
    return MODULE_VIEW_PERMISSIONS[segment] ?? null;
}

/** 按权限过滤分组：子项全被隐藏的分组整组隐藏。 */
export function filterGroupsByPermission(
    groups: MenuGroup[],
    has: (key: string) => boolean,
): MenuGroup[] {
    const allowed = (to?: string) => {
        const key = permissionOfRoute(to);
        return key === null || has(key);
    };

    return groups
        .map((group) => {
            if (!group.children) return allowed(group.to) ? group : null;
            const children = group.children.filter((leaf) => allowed(leaf.to));
            return children.length > 0 ? { ...group, children } : null;
        })
        .filter((group): group is MenuGroup => group !== null);
}
