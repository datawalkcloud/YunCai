namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>发票凭证模板适用的发票方向：不限 / 仅销项 / 仅进项。</summary>
    public enum TemplateDirection
    {
        /// <summary>不限方向，销项与进项发票都可命中。</summary>
        Any = 0,

        /// <summary>仅销项发票。</summary>
        Sales = 1,

        /// <summary>仅进项发票。</summary>
        Purchase = 2,
    }

    /// <summary>
    /// 发票凭证模板：把「发票内容 → 生成凭证时三档科目（对方 / 收入或商品 / 税额）」做成可复用的关键字规则。
    /// 由发票生成凭证时，命中模板则用模板科目覆盖系统默认编码；未命中或该档留空则回落到默认，行为与旧版一致。
    /// 匹配维度来自发票真实字段：商品名称（明细行 GoodsName）、客户 / 供应商（PartnerName）、发票种类与业务类型（InvoiceType / BizType）。
    /// 归属于某一账套，账套内模板名唯一。
    /// </summary>
    public class InvoiceVoucherTemplate
    {
        /// <summary>模板名最大长度。</summary>
        public const int MaxNameLength = 50;

        /// <summary>单组关键字最大长度。</summary>
        public const int MaxKeywordsLength = 200;

        // EF Core 物化实体所需的无参构造函数。
        private InvoiceVoucherTemplate()
        {
        }

        private InvoiceVoucherTemplate(Guid id, Guid accountSetId, string name, TemplateDirection direction, int priority)
        {
            Id = id;
            AccountSetId = accountSetId;
            Name = name;
            Direction = direction;
            Priority = priority;
            IsEnabled = true;
        }

        /// <summary>模板标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。模板不能脱离账套独立存在。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>模板名，同一账套内唯一。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>适用方向（不限 / 销项 / 进项）。</summary>
        public TemplateDirection Direction { get; private set; }

        /// <summary>商品名称关键字（命中发票明细行 GoodsName），逗号 / 顿号 / 空格分隔。</summary>
        public string? GoodsKeywords { get; private set; }

        /// <summary>客户 / 供应商关键字（命中 PartnerName）。</summary>
        public string? PartnerKeywords { get; private set; }

        /// <summary>发票种类 / 业务类型关键字（命中 InvoiceType 或 BizType）。</summary>
        public string? TypeKeywords { get; private set; }

        /// <summary>对方科目（销项记应收、进项记应付）；为空则该档回落系统默认编码。</summary>
        public Guid? CounterAccountId { get; private set; }

        /// <summary>收入（销项）/ 商品或费用（进项）科目；为空则该档回落系统默认编码。</summary>
        public Guid? SubjectAccountId { get; private set; }

        /// <summary>税额科目（销项税额 / 进项税额）；为空则该档回落系统默认编码。</summary>
        public Guid? TaxAccountId { get; private set; }

        /// <summary>冲突排序：多张模板同时命中时数值小者优先，默认 100。</summary>
        public int Priority { get; private set; }

        /// <summary>是否启用。停用后不参与匹配，但保留历史配置。</summary>
        public bool IsEnabled { get; private set; }

        /// <summary>新建凭证模板，须归属于某一账套。</summary>
        public static InvoiceVoucherTemplate Create(
            Guid accountSetId,
            string name,
            TemplateDirection direction = TemplateDirection.Any,
            int priority = 100)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            GuardName(name);
            return new InvoiceVoucherTemplate(Guid.NewGuid(), accountSetId, name.Trim(), direction, priority);
        }

        /// <summary>重命名模板。</summary>
        public void Rename(string name)
        {
            GuardName(name);
            Name = name.Trim();
        }

        /// <summary>调整适用方向。</summary>
        public void SetDirection(TemplateDirection direction) => Direction = direction;

        /// <summary>调整冲突排序（负数也允许，便于把某条置顶）。</summary>
        public void SetPriority(int priority) => Priority = priority;

        /// <summary>设置商品名称关键字；传入空白则清除。</summary>
        public void SetGoodsKeywords(string? keywords) => GoodsKeywords = NormalizeKeywords(keywords, "商品名称关键字");

        /// <summary>设置客户 / 供应商关键字；传入空白则清除。</summary>
        public void SetPartnerKeywords(string? keywords) => PartnerKeywords = NormalizeKeywords(keywords, "客户/供应商关键字");

        /// <summary>设置发票种类 / 业务类型关键字；传入空白则清除。</summary>
        public void SetTypeKeywords(string? keywords) => TypeKeywords = NormalizeKeywords(keywords, "发票种类/业务类型关键字");

        /// <summary>设置对方科目；传入 null 或空标识表示清除（该档回落默认）。</summary>
        public void SetCounterAccount(Guid? accountId) => CounterAccountId = accountId is null || accountId == Guid.Empty ? null : accountId;

        /// <summary>设置收入 / 商品科目；传入 null 或空标识表示清除。</summary>
        public void SetSubjectAccount(Guid? accountId) => SubjectAccountId = accountId is null || accountId == Guid.Empty ? null : accountId;

        /// <summary>设置税额科目；传入 null 或空标识表示清除。</summary>
        public void SetTaxAccount(Guid? accountId) => TaxAccountId = accountId is null || accountId == Guid.Empty ? null : accountId;

        /// <summary>启用模板。</summary>
        public void Enable() => IsEnabled = true;

        /// <summary>停用模板（不参与匹配，保留配置）。</summary>
        public void Disable() => IsEnabled = false;

        /// <summary>商品名称关键字集合（拆分、去空、去重）。</summary>
        public IReadOnlyList<string> GoodsKeywordList() => ParseKeywords(GoodsKeywords);

        /// <summary>客户 / 供应商关键字集合。</summary>
        public IReadOnlyList<string> PartnerKeywordList() => ParseKeywords(PartnerKeywords);

        /// <summary>发票种类 / 业务类型关键字集合。</summary>
        public IReadOnlyList<string> TypeKeywordList() => ParseKeywords(TypeKeywords);

        /// <summary>
        /// 计算本模板对一张发票的命中得分：三组关键字各自取「命中关键字的最大长度」，同组取最长，三组相加。
        /// 得分 0 表示未命中（三组都没有任何关键字命中）。口径与资金模块「摘要包含关键字、最长优先」一致。
        /// </summary>
        /// <param name="goodsText">发票明细行商品名称拼接串。</param>
        /// <param name="partnerText">客户 / 供应商名称。</param>
        /// <param name="typeText">发票种类与业务类型拼接串。</param>
        public int MatchScore(string goodsText, string partnerText, string typeText)
        {
            return LongestHit(GoodsKeywordList(), goodsText)
                   + LongestHit(PartnerKeywordList(), partnerText)
                   + LongestHit(TypeKeywordList(), typeText);
        }

        /// <summary>方向是否适用于给定发票方向（不限恒为真）。</summary>
        public bool DirectionMatches(InvoiceDirection direction) => Direction switch
        {
            TemplateDirection.Any => true,
            TemplateDirection.Sales => direction == InvoiceDirection.Sales,
            TemplateDirection.Purchase => direction == InvoiceDirection.Purchase,
            _ => false,
        };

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
}
