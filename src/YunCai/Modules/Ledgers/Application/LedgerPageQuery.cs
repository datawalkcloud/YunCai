using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 账页导出/打印的查询条件（从 query string 绑定）。参数名与九张账页的 GET 接口一致，
    /// 前端 <c>LedgerExportButton</c> 的拼串与后端一处对齐；<see cref="ToOptions"/> 负责补默认值。
    /// </summary>
    public sealed class LedgerPageQuery
    {
        public DateOnly? StartDate { get; set; }
        public DateOnly? EndDate { get; set; }
        public string? AccountFrom { get; set; }
        public string? AccountTo { get; set; }
        public int? MaxLevel { get; set; }
        public int? MinLevel { get; set; }
        public string? SummaryKeyword { get; set; }
        public LedgerSortBy? SortBy { get; set; }
        public bool? ShowAssist { get; set; }
        public bool? ShowCounterAccount { get; set; }
        public bool? ShowOnlyLeaf { get; set; }
        public bool? HideZeroBalance { get; set; }
        public bool? HideNoActivity { get; set; }
        public bool? HideTotalsNoActivity { get; set; }
        public bool? IncludeIdleAccounts { get; set; }
        public bool? ShowQtyAmount { get; set; }
        public bool? ShowAccount { get; set; }
        public bool? ShowAccountHorizontal { get; set; }
        public bool? ShowYearToDate { get; set; }
        public bool? ShowPrimaryTotal { get; set; }
        public string? AssistType { get; set; }
        // 与 AssistType 同口径：字符串接收，兼容自定义类别编号（8+），避免枚举模型校验直接拦成 400。
        public string? SecondaryAssistType { get; set; }
        public Guid? AssistItemId { get; set; }
        public Guid? AccountId { get; set; }

        /// <summary>查看币种（明细账「按币种查看」）；为空表示综合本位币。</summary>
        public Guid? CurrencyId { get; set; }

        /// <summary>账龄档位上限天数，逗号分隔（如 <c>30,60,90</c>）；省略取默认档位。</summary>
        public string? AgeingDays { get; set; }

        /// <summary>
        /// 解析逗号分隔的账龄天数。空串按「未设置」处理；出现非数字则点名报错，
        /// 静默丢掉一档会让用户以为档位生效了，实际却按默认档出表。
        /// </summary>
        public static IReadOnlyList<int>? ParseAgeingDays(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var days = new List<int>();
            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(part, out var day))
                {
                    throw new LedgerException($"账龄档位「{part}」不是整数天数。");
                }

                days.Add(day);
            }

            return days.Count > 0 ? days : null;
        }

        /// <summary>接受账套自定义类别编号，并兼容已有内置枚举名称。</summary>
        public static AssistType? ParseAssistType(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            if (!raw.Contains(',') && Enum.TryParse<AssistType>(raw, ignoreCase: true, out var type) && (int)type > 0)
            {
                return type;
            }

            throw new LedgerException("辅助核算类别无效。");
        }

        /// <summary>转成账簿查询条件；省略项取页面默认口径（显示对方科目、只列明细科目）。</summary>
        public LedgerQueryOptions ToOptions() => new()
        {
            StartDate = StartDate,
            EndDate = EndDate,
            AccountFrom = AccountFrom,
            AccountTo = AccountTo,
            MaxLevel = MaxLevel,
            MinLevel = MinLevel,
            SummaryKeyword = SummaryKeyword,
            SortBy = SortBy ?? LedgerSortBy.VoucherNumber,
            ShowAssist = ShowAssist ?? false,
            ShowCounterAccount = ShowCounterAccount ?? true,
            ShowOnlyLeaf = ShowOnlyLeaf ?? true,
            HideZeroBalance = HideZeroBalance ?? false,
            HideNoActivity = HideNoActivity ?? false,
            HideTotalsNoActivity = HideTotalsNoActivity ?? false,
            IncludeIdleAccounts = IncludeIdleAccounts ?? false,
            ShowQtyAmount = ShowQtyAmount ?? false,
            ShowAccount = ShowAccount ?? false,
            ShowAccountHorizontal = ShowAccountHorizontal ?? false,
            ShowYearToDate = ShowYearToDate ?? false,
            ShowPrimaryTotal = ShowPrimaryTotal ?? false,
            AssistType = ParseAssistType(AssistType),
            SecondaryAssistType = ParseAssistType(SecondaryAssistType),
            AssistItemId = AssistItemId,
            SingleAccountId = AccountId,
            CurrencyId = CurrencyId,
            AgeingDays = ParseAgeingDays(AgeingDays),
        };
    }
}
