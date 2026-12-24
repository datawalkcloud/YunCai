namespace YunCai.Modules.Accounting.Domain
{
    /// <summary>
    /// 辅助核算科目期初明细行（科目聚合内的实体）：一条记录表示某末级科目、在某个辅助档案组合
    /// （<see cref="ComboKey"/>）、某个币别（<see cref="CurrencyId"/>，本币为
    /// <see cref="OpeningAssistCombo.LocalCurrencyId"/>）下录入的期初数据。
    ///
    /// 与「科目单值期初」并存：科目本身仍持有汇总期初余额（供总账/科目余额表），这些明细行只是
    /// 辅助账口径的分解。唯一键（账套、科目、组合、币别）由聚合根 <see cref="Account"/> 与仓储维护。
    /// 见《设计-辅助核算期初》第 1、4 节。
    /// </summary>
    public class AccountOpeningAssistLine
    {
        // EF Core 物化实体所需的无参构造函数。
        private AccountOpeningAssistLine()
        {
        }

        private AccountOpeningAssistLine(Guid id, Guid accountSetId, Guid accountId, Guid currencyId, string comboKey)
        {
            Id = id;
            AccountSetId = accountSetId;
            AccountId = accountId;
            CurrencyId = currencyId;
            ComboKey = comboKey;
        }

        /// <summary>明细行标识（代理主键）。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套。冗余科目上的账套，便于跨科目查询与账套复制重映射。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>所属末级科目。</summary>
        public Guid AccountId { get; private set; }

        /// <summary>币别；本币行为 <see cref="OpeningAssistCombo.LocalCurrencyId"/>（空 Guid）。</summary>
        public Guid CurrencyId { get; private set; }

        /// <summary>归一后的辅助档案组合键；空串表示「未录入辅助核算」空组合行。</summary>
        public string ComboKey { get; private set; } = string.Empty;

        /// <summary>期初余额（本币、按科目余额方向为正，反向填负）。外币行为该行折本后的本币金额。</summary>
        public decimal OpeningBalance { get; private set; }

        /// <summary>期初数量（数量核算科目专用，按科目方向为正；非数量科目为 0）。</summary>
        public decimal OpeningQuantity { get; private set; }

        /// <summary>年初至启用月前的借方累计发生额；null 表示未填写（按 0 参与年初反算），显式 0 表示确认无发生。</summary>
        public decimal? DebitAccum { get; private set; }

        /// <summary>年初至启用月前的贷方累计发生额；null 表示未知，显式 0 表示确认无发生。</summary>
        public decimal? CreditAccum { get; private set; }

        /// <summary>外币原币金额（本币行为 0）。</summary>
        public decimal ForeignAmount { get; private set; }

        /// <summary>外币汇率（本币行为 0）。</summary>
        public decimal ExchangeRate { get; private set; }

        /// <summary>折算方式（1=外币×汇率=本币，2=本币×汇率=外币 等，沿用 <c>AccountCurrency</c> 口径；本币行为 0）。</summary>
        public int ConvertType { get; private set; }

        /// <summary>乐观并发版本号；每次保存自增，拒绝并发覆盖。</summary>
        public int Version { get; private set; }

        /// <summary>创建一条期初明细行。组合键须经 <see cref="OpeningAssistCombo.Normalize"/> 归一。</summary>
        internal static AccountOpeningAssistLine Create(Guid accountSetId, Guid accountId, Guid currencyId, string comboKey)
            => new(Guid.NewGuid(), accountSetId, accountId, currencyId, comboKey ?? string.Empty);

        /// <summary>设置期初金额与数量（按科目方向为正）。仅改值，不改组合/币别身份。</summary>
        public void SetAmounts(decimal openingBalance, decimal openingQuantity)
        {
            OpeningBalance = openingBalance;
            OpeningQuantity = openingQuantity;
        }

        /// <summary>设置借/贷累计发生额。传 null 表示未填写（按 0 参与年初反算），传具体值（含 0）表示确认。</summary>
        public void SetAccumulations(decimal? debitAccum, decimal? creditAccum)
        {
            DebitAccum = debitAccum;
            CreditAccum = creditAccum;
        }

        /// <summary>设置外币明细（原币、汇率、折算方式）。本币行不应调用。</summary>
        public void SetForeign(decimal foreignAmount, decimal exchangeRate, int convertType)
        {
            ForeignAmount = foreignAmount;
            ExchangeRate = exchangeRate;
            ConvertType = convertType;
        }

        /// <summary>外币明细清零（改为纯本币录入或取消外币时使用）。</summary>
        public void ClearForeign()
        {
            ForeignAmount = 0m;
            ExchangeRate = 0m;
            ConvertType = 0;
        }

        /// <summary>该行是否含非零数据（金额、数量、累计、外币）；累计显式 0 或未知不算有数据，可清理删除。</summary>
        public bool HasData =>
            OpeningBalance != 0m || OpeningQuantity != 0m
            || (DebitAccum ?? 0m) != 0m || (CreditAccum ?? 0m) != 0m
            || ForeignAmount != 0m;

        /// <summary>校验通过后递增版本号，用于下次提交的并发比对。</summary>
        internal void BumpVersion() => Version++;
    }
}
