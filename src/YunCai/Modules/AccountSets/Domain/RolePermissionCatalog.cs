namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>角色权限目录里的一个操作（模块内可勾选的最小权限单元）。Sensitive 为真表示敏感操作，前端单独成区且不参与普通全选。</summary>
    public sealed record RolePermissionAction(string Key, string Name, bool Sensitive = false);

    /// <summary>角色权限目录里的一个功能模块。Group 为设计上的业务分组，前端按组折叠展示。</summary>
    public sealed record RolePermissionModule(string Key, string Name, string Group, IReadOnlyList<RolePermissionAction> Actions);

    /// <summary>预置角色定义：名称、是否账套管理员（不可编辑）、初始权限键。</summary>
    public sealed record RolePreset(string Name, bool IsAdmin, IReadOnlyList<string> Keys);

    /// <summary>
    /// 角色权限目录：功能模块 × 操作。权限键格式为「模块.操作」（如 vouchers.view）。
    /// P2 起支持：业务分组（Group）、敏感操作标记（Sensitive）、权限蕴含依赖（Implications）。
    /// 蕴含既表达「编辑隐含查看」的依赖，也表达「拆分出的敏感键默认继承原有编辑权限」的存量兼容，
    /// 因此已有账套的既有角色不会因拆分而突然失去结账、反过账等能力；新授权则可细粒度控制。
    /// </summary>
    public static class RolePermissionCatalog
    {
        private static RolePermissionAction Act(string key, string name) => new(key, name);
        private static RolePermissionAction Sens(string key, string name) => new(key, name, Sensitive: true);

        private static RolePermissionModule Mod(string key, string name, string group, params RolePermissionAction[] actions)
            => new(key, name, group, actions);

        /// <summary>业务分组标识（前端分组标题）。</summary>
        public const string GroupVoucher = "凭证管理";
        public const string GroupFund = "资金管理";
        public const string GroupBusiness = "业务管理";
        public const string GroupLedgerReport = "账簿与报表";
        public const string GroupTax = "税务管理";
        public const string GroupClosing = "期末处理";
        public const string GroupBase = "基础资料";
        public const string GroupArchiveLog = "档案与日志";
        public const string GroupAccountSet = "账套管理";

        /// <summary>全部模块与操作，顺序即权限矩阵的展示顺序。</summary>
        public static readonly IReadOnlyList<RolePermissionModule> Modules =
        [
            Mod("vouchers", "凭证", GroupVoucher,
                Act("view", "查看"), Act("edit", "编辑"), Act("import", "导入"),
                Act("export", "导出"), Act("print", "打印"),
                Sens("delete", "删除"), Sens("unpost", "反过账")),
            Mod("funds", "资金", GroupFund,
                Act("view", "查看"), Act("edit", "编辑"), Act("import", "导入"),
                Act("export", "导出"), Act("print", "打印")),
            Mod("invoices", "发票", GroupBusiness,
                Act("view", "查看"), Act("edit", "编辑"), Act("import", "导入"), Act("export", "导出")),
            Mod("salary", "工资", GroupBusiness,
                Act("view", "查看"), Act("edit", "编辑"),
                Sens("view_detail", "查看工资明细"), Sens("export", "导出工资")),
            Mod("assets", "资产", GroupBusiness,
                Act("view", "查看"), Act("edit", "编辑"), Act("configure", "配置与期初"),
                Act("count", "盘点录入"), Act("review", "盘点复核"), Act("adjust", "价值调整"),
                Act("calculate", "计提试算"), Act("post", "生成凭证"),
                Act("import", "导入"), Act("export", "导出"), Act("print", "打印"),
                Act("seal", "期间封存"),
                Sens("reverse", "撤销"), Sens("unseal", "解封"), Sens("delete", "删除")),
            Mod("budget", "预算", GroupBusiness,
                Act("view", "查看"), Act("edit", "编辑")),
            Mod("tax", "税务", GroupTax,
                Act("view", "查看"), Act("edit", "编辑"),
                Sens("login", "税局登录"), Sens("declare", "纳税申报"), Sens("pay", "缴款")),
            Mod("closing", "期末结转", GroupClosing,
                Act("view", "查看"), Act("edit", "结转损益"),
                Sens("unreverse", "撤销结转"), Sens("close", "结账"), Sens("reopen", "反结账")),
            Mod("ledgers", "账簿", GroupLedgerReport,
                Act("view", "查看"), Act("export", "导出"), Act("print", "打印")),
            Mod("reports", "报表", GroupLedgerReport,
                Act("view", "查看"), Act("edit", "编辑"), Act("export", "导出"), Act("print", "打印")),
            Mod("accounts", "科目与期初", GroupBase,
                Act("view", "查看"), Act("edit", "编辑"), Act("import", "导入"), Act("export", "导出")),
            Mod("assist", "辅助核算", GroupBase,
                Act("view", "查看"), Act("edit", "编辑")),
            Mod("archives", "电子档案", GroupArchiveLog,
                Act("view", "查看"), Act("edit", "编辑")),
            Mod("operationlog", "操作日志", GroupArchiveLog, Act("view", "查看")),
            Mod("settings", "账套设置", GroupAccountSet,
                Act("view", "查看"), Act("edit", "编辑")),
            Mod("backup", "备份恢复", GroupAccountSet,
                Act("view", "查看"), Act("edit", "备份"),
                Sens("restore", "数据恢复")),
            Mod("accountset-add", "新增账套", GroupAccountSet, Act("execute", "操作")),
            Mod("reinit", "重新初始化账套", GroupAccountSet, Sens("execute", "操作")),
            Mod("accountset-delete", "删除账套", GroupAccountSet, Sens("execute", "操作")),
            Mod("link-inventory", "关联进销存", GroupAccountSet, Act("execute", "操作")),
            Mod("link-invoice", "关联云发票", GroupAccountSet, Act("execute", "操作")),
            // 说明：成员管理与角色授权仍固定为「仅账套管理员」（控制器类级 RequireAccountSetAdmin），
            // 不在矩阵里作为可下放权限，避免越权与「可勾选但无效」的误导；下放需另行评估。
        ];

        /// <summary>全部权限键。</summary>
        public static readonly IReadOnlyList<string> AllKeys =
            Modules.SelectMany(m => m.Actions.Select(a => $"{m.Key}.{a.Key}")).ToList();

        /// <summary>
        /// 权限蕴含：授予左侧键即隐含授予右侧键。
        /// 通用规则「编辑⇒查看」由各模块 edit 存在 view 时自动派生（见 ExpandDependencies）；
        /// 这里额外声明「拆分出的敏感键默认继承原编辑权限」，保证存量角色不因拆分而失去原有能力。
        /// </summary>
        private static readonly Dictionary<string, string[]> ExtraImplies = new(StringComparer.Ordinal)
        {
            ["vouchers.edit"] = ["vouchers.delete", "vouchers.unpost"],
            ["salary.edit"] = ["salary.view_detail", "salary.export"],
            ["tax.edit"] = ["tax.login", "tax.declare", "tax.pay"],
            ["closing.edit"] = ["closing.unreverse", "closing.close", "closing.reopen"],
            ["backup.edit"] = ["backup.restore"],
            ["settings.edit"] = ["members.execute", "roles.execute"],
        };

        /// <summary>账套首次读取角色时播种的预置角色。</summary>
        public static readonly IReadOnlyList<RolePreset> Presets = BuildPresets();

        /// <summary>过滤掉未知权限键并去重，保证入库内容始终来自目录。</summary>
        public static IReadOnlyList<string> Normalize(IEnumerable<string>? keys)
        {
            if (keys is null)
            {
                return [];
            }

            var known = AllKeys.ToHashSet(StringComparer.Ordinal);
            return keys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Where(known.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// 在已过滤的权限键集合上补全蕴含依赖（编辑⇒查看、编辑⇒其拆分出的敏感键），
        /// 得到「有效权限闭包」。校验与展示都以闭包为准，但存储仍按用户实际勾选保存。
        /// </summary>
        public static IReadOnlyList<string> ExpandDependencies(IEnumerable<string>? keys)
        {
            var granted = Normalize(keys).ToHashSet(StringComparer.Ordinal);
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var key in granted.ToList())
                {
                    foreach (var implied in ImpliedBy(key))
                    {
                        if (granted.Add(implied))
                        {
                            changed = true;
                        }
                    }
                }
            }

            return AllKeys.Where(granted.Contains).ToList();
        }

        /// <summary>直接由某个键蕴含出的键（不含传递）。</summary>
        private static IEnumerable<string> ImpliedBy(string key)
        {
            // 编辑 / 删除 / 反过账 等写操作隐含查看。
            var dot = key.IndexOf('.');
            if (dot > 0)
            {
                var module = key[..dot];
                var action = key[(dot + 1)..];
                if (action is "edit" or "delete" or "unpost" or "import" or "export" or "print"
                    or "close" or "reopen" or "unreverse" or "declare" or "pay" or "login" or "restore"
                    or "configure" or "count" or "review" or "adjust" or "calculate" or "post" or "seal" or "unseal")
                {
                    var viewKey = $"{module}.view";
                    if (AllKeys.Contains(viewKey))
                    {
                        yield return viewKey;
                    }
                }
            }

            if (ExtraImplies.TryGetValue(key, out var extra))
            {
                foreach (var e in extra)
                {
                    yield return e;
                }
            }
        }

        /// <summary>判断有效权限集合是否覆盖所需键（任一满足即可，AccessFilter 用）。</summary>
        public static bool Covers(IReadOnlyList<string> storedKeys, IReadOnlyList<string> requiredKeys)
        {
            var effective = ExpandDependencies(storedKeys).ToHashSet(StringComparer.Ordinal);
            return requiredKeys.Any(effective.Contains);
        }

        /// <summary>把权限键集合汇总成权限说明（如「查看资金、账簿和报表 | 新增账套」）。</summary>
        public static string BuildSummary(IEnumerable<string>? keys)
        {
            var granted = ExpandDependencies(keys).ToHashSet(StringComparer.Ordinal);
            if (granted.Count == 0)
            {
                return "无权限";
            }

            // 与展示口径一致：先核心业务模块（只勾「查看」的模块合并成一段），
            // 再是「查看…」合并段，最后是新增账套 / 删除账套 / 备份恢复等设置类动作。
            var coreParts = new List<string>();
            var viewOnly = new List<string>();
            foreach (var module in Modules.Where(m => IsCoreModule(m.Key)))
            {
                var grantedActions = module.Actions
                    .Where(a => granted.Contains($"{module.Key}.{a.Key}"))
                    .Select(a => a.Key)
                    .ToList();
                if (grantedActions.Count == 0)
                {
                    continue;
                }

                if (module.Actions.Count > 1 && grantedActions.Count == 1 && grantedActions[0] == "view")
                {
                    viewOnly.Add(module.Name);
                }
                else
                {
                    coreParts.Add(module.Name);
                }
            }

            if (viewOnly.Count > 0)
            {
                coreParts.Add(viewOnly.Count == 1
                    ? $"查看{viewOnly[0]}"
                    : $"查看{string.Join("、", viewOnly.Take(viewOnly.Count - 1))}和{viewOnly[^1]}");
            }

            foreach (var module in Modules.Where(m => !IsCoreModule(m.Key)))
            {
                if (module.Actions.Any(a => granted.Contains($"{module.Key}.{a.Key}")))
                {
                    coreParts.Add(module.Name);
                }
            }

            return string.Join(" | ", coreParts);
        }

        private static bool IsCoreModule(string key)
            => key is "vouchers" or "funds" or "invoices" or "salary" or "assets"
                or "tax" or "closing" or "ledgers" or "reports";

        private static IReadOnlyList<RolePreset> BuildPresets()
        {
            static string[] AllOf(RolePermissionModule m) => m.Actions.Select(a => a.Key).ToArray();

            static string[] ViewOf(RolePermissionModule m) => ["view"];

            static IReadOnlyList<string> Keys(Func<RolePermissionModule, string[]?> selector)
            {
                var keys = new List<string>();
                foreach (var module in Modules)
                {
                    var actions = selector(module);
                    if (actions is null)
                    {
                        continue;
                    }

                    keys.AddRange(actions.Select(a => $"{module.Key}.{a}"));
                }

                return keys;
            }

            return
            [
                new RolePreset("账套管理员", true, AllKeys),
                // 主管：核心业务全部 + 基础资料 + 日志 + 新增账套（沿用原口径，保证存量账套行为不变）。
                new RolePreset("主管", false, Keys(m => m.Key is "vouchers" or "funds" or "invoices" or "salary"
                    or "assets" or "tax" or "closing" or "ledgers" or "reports"
                    or "accounts" or "assist" or "archives" or "settings" or "budget"
                    ? AllOf(m)
                    : m.Key is "operationlog" or "accountset-add" ? AllOf(m) : null)),
                // 制单人（收窄）：仅录入 / 修改凭证与发票、查看资金账簿报表；不再默认拥有工资、税务、期末结转编辑。
                new RolePreset("制单人", false, Keys(m => m.Key is "vouchers" or "invoices"
                    ? ["view", "edit", "import"]
                    : m.Key is "funds" or "ledgers" or "reports" or "accounts" or "assist" or "settings" or "operationlog"
                        ? ViewOf(m)
                        : null)),
                // 出纳：资金全部，凭证与账簿报表查看。
                new RolePreset("出纳", false, Keys(m => m.Key == "funds"
                    ? AllOf(m)
                    : m.Key is "vouchers" or "assets" or "ledgers" or "reports"
                        or "accounts" or "assist" or "archives" or "settings" or "operationlog" or "budget"
                        ? ViewOf(m)
                        : null)),
                // 查看（只读）：核心与基础资料全部只读。
                new RolePreset("查看", false, Keys(m => m.Key is "vouchers" or "funds" or "assets" or "ledgers" or "reports"
                    or "accounts" or "assist" or "archives" or "settings" or "operationlog" or "budget"
                    ? ViewOf(m)
                    : null)),
                // 会计：凭证编辑，资金 / 账簿报表查看导出，基础资料编辑，不含期末与敏感操作（按需再授）。
                new RolePreset("会计", false, Keys(m => m.Key == "vouchers" ? ["view", "edit", "import", "export", "print"]
                    : m.Key is "invoices" ? ["view", "edit"]
                    : m.Key is "funds" or "ledgers" or "reports" ? ["view", "export"]
                    : m.Key is "accounts" or "assist" ? ["view", "edit"]
                    : m.Key == "assets" ? ["view", "edit", "configure", "count", "review", "adjust",
                        "calculate", "post", "import", "export", "print"]
                    : m.Key is "archives" or "operationlog" ? ViewOf(m)
                    : null)),
                // 工资专员：工资模块全部（含明细与导出敏感项），其余无。
                new RolePreset("工资专员", false, Keys(m => m.Key == "salary"
                    ? AllOf(m)
                    : null)),
                // 老板看账：账簿报表与资金只读查看。
                new RolePreset("老板看账", false, Keys(m => m.Key is "ledgers" or "reports" or "funds"
                    ? ViewOf(m)
                    : null)),
            ];
        }
    }
}
