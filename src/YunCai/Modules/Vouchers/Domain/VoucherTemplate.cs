namespace YunCai.Modules.Vouchers.Domain
{
    /// <summary>
    /// 凭证模板：预先定义好的分录骨架（科目 + 借贷方向 + 取值来源 / 比例），
    /// 既可手工套用制单，也可被日记账、发票按关键字命中后自动生成凭证。
    /// 统一后不再有「发票凭证模板」这一独立体系：
    /// 日记账靠「摘要 + 备注」命中 <see cref="SummaryKeywords"/>，发票靠「商品名称 / 客户 / 种类」命中对应关键字组。
    /// </summary>
    public class VoucherTemplate
    {
        /// <summary>模板名称最大长度。</summary>
        public const int MaxNameLength = 100;

        /// <summary>模板行摘要最大长度。</summary>
        public const int MaxSummaryLength = 200;

        /// <summary>单组匹配关键字最大长度。</summary>
        public const int MaxKeywordsLength = 200;

        /// <summary>模板级摘要最大长度。</summary>
        public const int MaxTemplateSummaryLength = 200;

        private readonly List<VoucherTemplateLine> _lines = new();

        private VoucherTemplate()
        {
        }

        private VoucherTemplate(Guid id, Guid accountSetId, string name, VoucherTemplateType type)
        {
            Id = id;
            AccountSetId = accountSetId;
            Name = name;
            Type = type;
            Direction = TemplateDirection.Any;
            Priority = 100;
            IsEnabled = true;
        }

        /// <summary>模板标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>模板名称，同一账套内唯一。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>模板类型（日常支出 / 采购 / 销售 / 其他）。</summary>
        public VoucherTemplateType Type { get; private set; }

        /// <summary>模板级摘要：命中自动出票时作为凭证摘要；手工套用时作为默认摘要。</summary>
        public string? Summary { get; private set; }

        /// <summary>适用发票方向（不限 / 仅销项 / 仅进项）。日记账匹配不校验此项。</summary>
        public TemplateDirection Direction { get; private set; }

        /// <summary>摘要匹配关键字（命中日记账流水的摘要 + 备注），逗号 / 顿号 / 空格分隔。</summary>
        public string? SummaryKeywords { get; private set; }

        /// <summary>商品名称关键字（命中发票明细行 GoodsName）。</summary>
        public string? GoodsKeywords { get; private set; }

        /// <summary>客户 / 供应商关键字（命中发票 PartnerName）。</summary>
        public string? PartnerKeywords { get; private set; }

        /// <summary>发票种类 / 业务类型关键字（命中 InvoiceType 或 BizType）。</summary>
        public string? TypeKeywords { get; private set; }

        /// <summary>冲突排序：多张模板同时命中时数值小者优先，默认 100。</summary>
        public int Priority { get; private set; }

        /// <summary>是否启用。停用后不参与智能匹配，但保留配置。</summary>
        public bool IsEnabled { get; private set; }

        /// <summary>模板行集合（按行号顺序）。</summary>
        public IReadOnlyList<VoucherTemplateLine> Lines => _lines;

        /// <summary>新建凭证模板，须归属于某一账套。</summary>
        public static VoucherTemplate Create(Guid accountSetId, string name, VoucherTemplateType type)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            GuardName(name);
            if (!Enum.IsDefined(type))
            {
                throw new ArgumentException("模板类型无效。");
            }

            return new VoucherTemplate(Guid.NewGuid(), accountSetId, name.Trim(), type);
        }

        /// <summary>重命名并调整模板类型。</summary>
        public void Update(string name, VoucherTemplateType type)
        {
            GuardName(name);
            if (!Enum.IsDefined(type))
            {
                throw new ArgumentException("模板类型无效。");
            }

            Name = name.Trim();
            Type = type;
        }

        /// <summary>设置模板级摘要；传入空白则清除。</summary>
        public void SetSummary(string? summary)
        {
            var value = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
            if (value is { Length: > MaxTemplateSummaryLength })
            {
                throw new ArgumentException($"模板摘要不能超过 {MaxTemplateSummaryLength} 个字符。");
            }

            Summary = value;
        }

        /// <summary>调整适用发票方向。</summary>
        public void SetDirection(TemplateDirection direction)
        {
            if (!Enum.IsDefined(direction))
            {
                throw new ArgumentException("适用方向无效。");
            }

            Direction = direction;
        }

        /// <summary>调整冲突排序（负数也允许，便于把某条置顶）。</summary>
        public void SetPriority(int priority) => Priority = priority;

        /// <summary>启用模板。</summary>
        public void Enable() => IsEnabled = true;

        /// <summary>停用模板（不参与智能匹配，保留配置）。</summary>
        public void Disable() => IsEnabled = false;

        /// <summary>设置摘要匹配关键字；传入空白则清除。</summary>
        public void SetSummaryKeywords(string? keywords) => SummaryKeywords = NormalizeKeywords(keywords, "摘要匹配关键字");

        /// <summary>设置商品名称关键字；传入空白则清除。</summary>
        public void SetGoodsKeywords(string? keywords) => GoodsKeywords = NormalizeKeywords(keywords, "商品名称关键字");

        /// <summary>设置客户 / 供应商关键字；传入空白则清除。</summary>
        public void SetPartnerKeywords(string? keywords) => PartnerKeywords = NormalizeKeywords(keywords, "客户/供应商关键字");

        /// <summary>设置发票种类 / 业务类型关键字；传入空白则清除。</summary>
        public void SetTypeKeywords(string? keywords) => TypeKeywords = NormalizeKeywords(keywords, "发票种类/业务类型关键字");

        /// <summary>整体替换模板行（行号按顺序重排）。行摘要必填、科目必选、借贷方向二选一。</summary>
        public void ReplaceLines(IReadOnlyList<(string summary, Guid accountId, bool isDebit, TemplateValueSource valueSource, decimal ratio)> lines)
        {
            var result = new List<VoucherTemplateLine>();
            for (var i = 0; i < lines.Count; i++)
            {
                var (summary, accountId, isDebit, valueSource, ratio) = lines[i];
                if (string.IsNullOrWhiteSpace(summary))
                {
                    throw new ArgumentException($"第 {i + 1} 行模板摘要不能为空。");
                }

                if (accountId == Guid.Empty)
                {
                    throw new ArgumentException($"第 {i + 1} 行模板必须选择会计科目。");
                }

                if (!Enum.IsDefined(valueSource))
                {
                    throw new ArgumentException($"第 {i + 1} 行取值来源无效。");
                }

                if (ratio < 0m || ratio > 100m)
                {
                    throw new ArgumentException($"第 {i + 1} 行取值比例须在 0 到 100 之间。");
                }

                result.Add(new VoucherTemplateLine(
                    Guid.NewGuid(),
                    Id,
                    i + 1,
                    summary.Trim(),
                    accountId,
                    isDebit,
                    valueSource,
                    ratio));
            }

            if (result.Count == 0)
            {
                throw new ArgumentException("模板至少要有一行分录。");
            }

            _lines.Clear();
            _lines.AddRange(result);
        }

        /// <summary>整体替换模板行（默认取值来源＝流水金额、比例＝100%，供手工模板与旧数据使用）。</summary>
        public void ReplaceLines(IReadOnlyList<(string summary, Guid accountId, bool isDebit)> lines)
            => ReplaceLines(lines.Select(l => (l.summary, l.accountId, l.isDebit, TemplateValueSource.EntryAmount, 100m)).ToList());

        /// <summary>摘要匹配关键字集合（拆分、去空、去重）。</summary>
        public IReadOnlyList<string> SummaryKeywordList() => ParseKeywords(SummaryKeywords);

        /// <summary>商品名称关键字集合。</summary>
        public IReadOnlyList<string> GoodsKeywordList() => ParseKeywords(GoodsKeywords);

        /// <summary>客户 / 供应商关键字集合。</summary>
        public IReadOnlyList<string> PartnerKeywordList() => ParseKeywords(PartnerKeywords);

        /// <summary>发票种类 / 业务类型关键字集合。</summary>
        public IReadOnlyList<string> TypeKeywordList() => ParseKeywords(TypeKeywords);

        /// <summary>
        /// 日记账命中得分：摘要匹配关键字命中「摘要 + 备注」文本，取最长命中关键字长度；未命中返回 0。
        /// 口径与资金模块「摘要包含关键字、最长优先」一致。
        /// </summary>
        public int JournalMatchScore(string matchText) => LongestHit(SummaryKeywordList(), matchText);

        /// <summary>发票适用方向是否匹配（不限恒为真）。发票方向数值：1 销项 / 2 进项，与 <c>InvoiceDirection</c> 对齐。</summary>
        public bool InvoiceDirectionMatches(int invoiceDirection) => Direction switch
        {
            TemplateDirection.Any => true,
            TemplateDirection.Sales => invoiceDirection == 1,
            TemplateDirection.Purchase => invoiceDirection == 2,
            _ => false,
        };

        /// <summary>
        /// 发票命中得分：商品 / 客户 / 种类三组各取「最长命中关键字长度」相加；得分 0 表示未命中。
        /// </summary>
        public int InvoiceMatchScore(string goodsText, string partnerText, string typeText)
            => LongestHit(GoodsKeywordList(), goodsText)
               + LongestHit(PartnerKeywordList(), partnerText)
               + LongestHit(TypeKeywordList(), typeText);

        /// <summary>
        /// 发票三档科目（对方 / 收入或商品 / 税额）按取值来源从模板行解析：
        /// 价税合计→对方、金额→收入或商品、税额→税额。取首个命中行；缺档为 null（由生成凭证时回落默认）。
        /// </summary>
        public Guid? CounterAccountId => LineAccount(TemplateValueSource.InvoiceTotal);

        /// <summary>收入（销项）/ 商品或费用（进项）科目（取值来源＝发票金额）。</summary>
        public Guid? SubjectAccountId => LineAccount(TemplateValueSource.InvoiceAmount);

        /// <summary>税额科目（取值来源＝税额）。</summary>
        public Guid? TaxAccountId => LineAccount(TemplateValueSource.InvoiceTax);

        /// <summary>
        /// 日记账出票的「对方科目」：模板行中第一个不等于货币资金科目（日记账自身科目）的行；
        /// 找不到（全部行都是货币资金科目或无行）返回 null。
        /// </summary>
        public Guid? JournalCounterAccountId(Guid moneyAccountId)
        {
            foreach (var line in _lines)
            {
                if (line.AccountId != moneyAccountId)
                {
                    return line.AccountId;
                }
            }

            return null;
        }

        /// <summary>
        /// 日记账多行拆分：模板里所有不等于货币资金科目（日记账自身科目）的行，按行号顺序返回
        /// （科目 / 方向 / 取值比例% / 行摘要）。货币资金那一侧由日记账流水金额全额承接，不在此列。
        /// </summary>
        public IReadOnlyList<(Guid AccountId, bool IsDebit, decimal Ratio, string Summary)> JournalSplitLines(Guid moneyAccountId)
        {
            var result = new List<(Guid, bool, decimal, string)>();
            foreach (var line in _lines)
            {
                if (line.AccountId != moneyAccountId)
                {
                    result.Add((line.AccountId, line.IsDebit, line.Ratio, line.Summary));
                }
            }

            return result;
        }

        /// <summary>
        /// 日记账拆分比例校验：货币资金一侧由流水金额全额承接，其余各行（≥2）的取值比例须合计恰为 100%——
        /// 与发票分摊 <see cref="TryComposeInvoiceEntries" /> 同一口径。少于两行（无需拆分）返回 null；
        /// 合计不等于 100% 视为模板配置错误，返回明确提示供预览与出票共同拒绝，绝不把百分比当相对权重静默归一（如 60%+60% 被摊成 50/50）。
        /// </summary>
        public string? ValidateJournalSplit(Guid moneyAccountId)
        {
            var lines = JournalSplitLines(moneyAccountId);
            if (lines.Count < 2)
            {
                return null;
            }

            var ratioSum = lines.Sum(l => l.Ratio);
            if (ratioSum != 100m)
            {
                return $"模板「{Name}」的日记账拆分比例合计为 {ratioSum:0.##}%，不等于 100%，无法据此分摊，请修正模板比例。";
            }

            return null;
        }

        private Guid? LineAccount(TemplateValueSource source)
        {
            foreach (var line in _lines)
            {
                if (line.ValueSource == source)
                {
                    return line.AccountId;
                }
            }

            return null;
        }

        /// <summary>某取值来源在本单据上对应的基准金额（发票口径：金额 / 税额 / 价税合计；流水金额按发票金额近似）。</summary>
        public static decimal InvoiceBaseAmount(TemplateValueSource source, decimal amount, decimal tax) => source switch
        {
            TemplateValueSource.InvoiceAmount => amount,
            TemplateValueSource.InvoiceTax => tax,
            TemplateValueSource.InvoiceTotal => amount + tax,
            _ => amount,
        };

        /// <summary>
        /// 按模板行的「取值来源 + 比例」把一张发票的金额分摊成借贷两侧的分录行，供发票预览与正式生成共用，确保所见即所记。
        /// 分摊走 <see cref="VoucherAllocator" />：每个来源按其各行比例、以分为单位最大余数法拆到基准额，
        /// 既不会产生负数分录，也保证该来源各行合计恰等于基准额。返回三态：<see cref="TemplateApplyResult" />。
        /// <item><description><see cref="TemplateApplyResult.NotApplicable" />：模板未构成本单据的完整分摊（如无行、来源在本单据上无金额、
        /// 或借贷未两侧齐备——例如模板只指定了收入行、其余档走默认）。这是合法的「部分覆盖」，调用方回落既有三档全额逻辑。</description></item>
        /// <item><description><see cref="TemplateApplyResult.Invalid" />：某个实际用到（基准额非零）的取值来源，其各行比例合计不等于 100%——
        /// 属于模板配置错误，若继续出票会静默错摊，调用方应阻止生成并提示 <paramref name="invalidReason" />。</description></item>
        /// <item><description><see cref="TemplateApplyResult.Applied" />：分摊成立，<paramref name="entries" /> 即最终分录行。</description></item>
        /// 税额为 0 时跳过税额来源行，避免零额分录触发单边校验失败。
        /// </summary>
        public TemplateApplyResult TryComposeInvoiceEntries(
            decimal amount,
            decimal tax,
            string fallbackSummary,
            out List<VoucherTemplateAllocationLine> entries,
            out string? invalidReason)
        {
            entries = [];
            invalidReason = null;
            if (_lines.Count == 0)
            {
                return TemplateApplyResult.NotApplicable;
            }

            var groups = _lines
                .GroupBy(l => l.ValueSource)
                .ToDictionary(g => g.Key, g => g.OrderBy(l => l.LineNumber).ToList());

            // 每个实际用到（基准额非零）的来源，比例合计须恰为 100%；否则视为配置错误，明确报错而非静默回落。
            foreach (var (source, lines) in groups)
            {
                var baseAmount = InvoiceBaseAmount(source, amount, tax);
                if (baseAmount == 0m)
                {
                    continue; // 该来源在本单据上无金额（如免税），跳过校验
                }

                var ratioSum = lines.Sum(l => l.Ratio);
                if (ratioSum != 100m)
                {
                    invalidReason = $"模板「{Name}」中「{SourceLabel(source)}」的分录比例合计为 {ratioSum:0.##}%，不等于 100%，无法据此分摊，请修正模板比例。";
                    return TemplateApplyResult.Invalid;
                }
            }

            var composed = new List<VoucherTemplateAllocationLine>();
            foreach (var (source, lines) in groups)
            {
                var baseAmount = InvoiceBaseAmount(source, amount, tax);
                if (baseAmount == 0m)
                {
                    continue; // 税额为 0 等情形不产生该行
                }

                var isDebit = lines[0].IsDebit;
                var values = VoucherAllocator.Allocate(baseAmount, lines.Select(l => l.Ratio).ToList());
                for (var i = 0; i < lines.Count; i++)
                {
                    var value = values[i];
                    if (value == 0m)
                    {
                        continue; // 比例 0 或未分摊到金额，不产生零额分录
                    }

                    var line = lines[i];
                    var summary = string.IsNullOrWhiteSpace(line.Summary) ? fallbackSummary : line.Summary;
                    composed.Add(new VoucherTemplateAllocationLine(summary, line.AccountId, isDebit, value, source));
                }
            }

            if (composed.Count == 0)
            {
                return TemplateApplyResult.NotApplicable;
            }

            var totalDebit = composed.Where(e => e.IsDebit).Sum(e => e.Amount);
            var totalCredit = composed.Where(e => !e.IsDebit).Sum(e => e.Amount);
            if (totalDebit == 0m || totalCredit == 0m || totalDebit != totalCredit)
            {
                // 未构成借贷两侧齐备的完整分摊（如模板只覆盖一侧科目）：合法的「部分覆盖」，交回调用方按角色回落。
                return TemplateApplyResult.NotApplicable;
            }

            entries = composed;
            return TemplateApplyResult.Applied;
        }

        /// <summary>取值来源的中文标签（用于报错文案）。</summary>
        private static string SourceLabel(TemplateValueSource source) => source switch
        {
            TemplateValueSource.InvoiceAmount => "发票金额（不含税）",
            TemplateValueSource.InvoiceTax => "税额",
            TemplateValueSource.InvoiceTotal => "价税合计",
            _ => "流水金额",
        };

        /// <summary>模板分摊产出的单条分录（科目 + 借贷方向 + 已按取值来源与比例算好的金额 + 来源，来源＝发票金额者为主体行，承载辅助核算）。</summary>
        public readonly record struct VoucherTemplateAllocationLine(
            string Summary, Guid AccountId, bool IsDebit, decimal Amount, TemplateValueSource Source);

        /// <summary><see cref="VoucherTemplate" /> 分摊结果的三态，供调用方区分「回落默认 / 报错阻止 / 采用分摊」。</summary>
        public enum TemplateApplyResult
        {
            /// <summary>模板未构成本单据的完整分摊：合法的部分覆盖，调用方回落既有三档全额逻辑。</summary>
            NotApplicable,

            /// <summary>模板存在配置错误（比例合计不为 100% 等）：调用方应阻止生成并提示原因。</summary>
            Invalid,

            /// <summary>分摊成立：调用方直接采用产出的分录行。</summary>
            Applied,
        }

        private static int LongestHit(IReadOnlyList<string> keywords, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            var longest = 0;
            foreach (var keyword in keywords)
            {
                if (keyword.Length > longest && text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    longest = keyword.Length;
                }
            }

            return longest;
        }

        private static string? NormalizeKeywords(string? keywords, string field)
        {
            if (string.IsNullOrWhiteSpace(keywords))
            {
                return null;
            }

            var value = keywords.Trim();
            if (value.Length > MaxKeywordsLength)
            {
                throw new ArgumentException($"{field}不能超过 {MaxKeywordsLength} 个字符。");
            }

            return value;
        }

        /// <summary>解析关键字串（按逗号 / 顿号 / 空格拆分，去空去重）。</summary>
        private static IReadOnlyList<string> ParseKeywords(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return [];
            }

            return raw
                .Split([',', '，', '、', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct()
                .ToList();
        }

        private static void GuardName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("模板名称不能为空。");
            }

            if (name.Trim().Length > MaxNameLength)
            {
                throw new ArgumentException($"模板名称不能超过 {MaxNameLength} 个字符。", nameof(name));
            }
        }
    }

    /// <summary>凭证模板类型。</summary>
    public enum VoucherTemplateType
    {
        /// <summary>日常支出。</summary>
        DailyExpense = 1,

        /// <summary>采购。</summary>
        Purchase = 2,

        /// <summary>销售。</summary>
        Sales = 3,

        /// <summary>其他。</summary>
        Other = 4,
    }

    /// <summary>凭证模板适用的发票方向：不限 / 仅销项 / 仅进项。日记账匹配不校验此项。</summary>
    public enum TemplateDirection
    {
        /// <summary>不限方向。</summary>
        Any = 0,

        /// <summary>仅销项发票。</summary>
        Sales = 1,

        /// <summary>仅进项发票。</summary>
        Purchase = 2,
    }

    /// <summary>模板行取值来源：决定该行金额从单据的哪个口径取数。</summary>
    public enum TemplateValueSource
    {
        /// <summary>流水金额（日记账：收入或支出金额）。</summary>
        EntryAmount = 1,

        /// <summary>发票金额（不含税）。</summary>
        InvoiceAmount = 2,

        /// <summary>税额。</summary>
        InvoiceTax = 3,

        /// <summary>价税合计。</summary>
        InvoiceTotal = 4,
    }

    /// <summary>凭证模板行。</summary>
    public class VoucherTemplateLine
    {
        private VoucherTemplateLine()
        {
        }

        internal VoucherTemplateLine(
            Guid id, Guid templateId, int lineNumber, string summary, Guid accountId, bool isDebit,
            TemplateValueSource valueSource, decimal ratio)
        {
            Id = id;
            TemplateId = templateId;
            LineNumber = lineNumber;
            Summary = summary;
            AccountId = accountId;
            IsDebit = isDebit;
            ValueSource = valueSource;
            Ratio = ratio;
        }

        /// <summary>模板行标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属模板标识。</summary>
        public Guid TemplateId { get; private set; }

        /// <summary>行号（从 1 开始）。</summary>
        public int LineNumber { get; private set; }

        /// <summary>摘要。</summary>
        public string Summary { get; private set; } = null!;

        /// <summary>会计科目标识。</summary>
        public Guid AccountId { get; private set; }

        /// <summary>是否借方（否则贷方）。</summary>
        public bool IsDebit { get; private set; }

        /// <summary>取值来源。</summary>
        public TemplateValueSource ValueSource { get; private set; }

        /// <summary>取值比例（百分比，0–100）。默认 100 表示全额。</summary>
        public decimal Ratio { get; private set; } = 100m;
    }
}
