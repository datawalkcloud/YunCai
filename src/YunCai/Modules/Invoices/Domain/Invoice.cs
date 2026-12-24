namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>发票方向。</summary>
    public enum InvoiceDirection
    {
        /// <summary>销项发票。</summary>
        Sales = 1,

        /// <summary>进项发票。</summary>
        Purchase = 2,
    }

    /// <summary>发票入账状态。</summary>
    public enum InvoiceStatus
    {
        /// <summary>未入账。</summary>
        Pending = 1,

        /// <summary>已入账。</summary>
        Posted = 2,

        /// <summary>暂不入账。</summary>
        Suspended = 3,

        /// <summary>已补票：未开具发票（未开票收入）被后续真实发票冲销，不再单独生成凭证。</summary>
        Offset = 4,
    }

    /// <summary>
    /// 发票聚合根：进销项发票池。一张发票包含若干商品明细行，
    /// 金额 / 税额 / 价税合计由行汇总；进项发票可认证（认证日期）并入账，
    /// 销项发票用于与资金收款核对（发票资金一览表）。
    /// </summary>
    public class Invoice
    {
        /// <summary>发票号最大长度。</summary>
        public const int MaxInvoiceNoLength = 50;

        /// <summary>购 / 销方名称最大长度。</summary>
        public const int MaxPartnerLength = 200;

        /// <summary>统一社会信用代码最大长度。</summary>
        public const int MaxPartnerTaxNoLength = 50;

        /// <summary>
        /// 销项「未开具发票」种类：电商顾客不要票、跨境不对个人开票的未开票收入，
        /// 直接在销项发票池按所属期确认销售额，无需真实发票号码（号码由系统生成占位号）。
        /// </summary>
        public const string UninvoicedType = "未开具发票";

        /// <summary>
        /// 进项「未取得发票」种类：无法取得进项发票的费用（无票费用），
        /// 同样免真实发票号码；因无扣税凭证不得抵扣进项，税率按 0 全额计入成本。
        /// </summary>
        public const string UninvoicedTypePurchase = "未取得发票";

        /// <summary>占位发票号前缀，形如 <c>WK202608-1</c>（WK + 开票年月 + 当月序号）。</summary>
        public const string UninvoicedNoPrefix = "WK";

        /// <summary>是否为无票种类（销项「未开具发票」/ 进项「未取得发票」，均免真实发票号码）。</summary>
        public static bool IsUninvoiced(string? invoiceType)
        {
            var type = invoiceType?.Trim();
            return type == UninvoicedType || type == UninvoicedTypePurchase;
        }

        /// <summary>
        /// 明细行录入草稿：核心四字段 + 规格/单位/数量 + 税务归类字段（征税项目 / 计税方法 / 印花税税目 / 子目，均可空）。
        /// 税务字段仅存储与展示，不改变既有税额 / 印花税口径。
        /// </summary>
        public readonly record struct LineDraft(
            string GoodsName,
            decimal Amount,
            decimal TaxRate,
            decimal TaxAmount,
            string? TaxItem = null,
            int? TaxMethod = null,
            string? StampTaxItem = null,
            string? StampTaxSubitem = null,
            string? Spec = null,
            string? Unit = null,
            decimal? Quantity = null);

        private readonly List<InvoiceLine> _lines = new();

        private Invoice()
        {
        }

        private Invoice(
            Guid id,
            Guid accountSetId,
            InvoiceDirection direction,
            string invoiceType,
            DateOnly inputDate,
            DateOnly issueDate,
            string invoiceNo,
            string partnerName,
            string? bizType,
            string? source,
            string? remark)
        {
            Id = id;
            AccountSetId = accountSetId;
            Direction = direction;
            InvoiceType = invoiceType;
            InputDate = inputDate;
            IssueDate = issueDate;
            InvoiceNo = invoiceNo;
            PartnerName = partnerName;
            BizType = bizType;
            Source = source;
            Remark = remark;
            Status = InvoiceStatus.Pending;
        }

        /// <summary>发票标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>发票方向（销项 / 进项）。</summary>
        public InvoiceDirection Direction { get; private set; }

        /// <summary>发票种类（增值税专用发票 / 增值税普通发票 / 数电专票…）。</summary>
        public string InvoiceType { get; private set; } = null!;

        /// <summary>录入日期。</summary>
        public DateOnly InputDate { get; private set; }

        /// <summary>开票日期。</summary>
        public DateOnly IssueDate { get; private set; }

        /// <summary>发票代码（旧式发票 10-12 位代码），可为空。</summary>
        public string? InvoiceCode { get; private set; }

        /// <summary>发票号码，同一账套同一方向内唯一。</summary>
        public string InvoiceNo { get; private set; } = null!;

        /// <summary>客户名称（销项）/ 供应商名称（进项）。</summary>
        public string PartnerName { get; private set; } = null!;

        /// <summary>客户 / 供应商统一社会信用代码，可为空。</summary>
        public string? PartnerTaxNo { get; private set; }

        /// <summary>表头辅助核算：项目（指向 assist_items），可为空。</summary>
        public Guid? ProjectId { get; private set; }

        /// <summary>表头辅助核算：部门，可为空。</summary>
        public Guid? DepartmentId { get; private set; }

        /// <summary>表头辅助核算：职员，可为空。</summary>
        public Guid? EmployeeId { get; private set; }

        /// <summary>选用的发票凭证模板（为空则生成凭证时按编码取默认科目），可为空。</summary>
        public Guid? VoucherTemplateId { get; private set; }

        /// <summary>业务类型，可为空。</summary>
        public string? BizType { get; private set; }

        /// <summary>发票来源（手工新增 / 一键取票…），可为空。</summary>
        public string? Source { get; private set; }

        /// <summary>备注。</summary>
        public string? Remark { get; private set; }

        /// <summary>入账状态。</summary>
        public InvoiceStatus Status { get; private set; }

        /// <summary>认证日期（仅进项发票），可为空。</summary>
        public DateOnly? AuthDate { get; private set; }

        /// <summary>税款所属期（仅进项发票，yyyyMM），可为空。</summary>
        public int? TaxPeriod { get; private set; }

        /// <summary>生成凭证标识（入账生成凭证后回填）。</summary>
        public Guid? VoucherId { get; private set; }

        /// <summary>
        /// 入账乐观并发版本：每次「关联凭证 / 改变入账状态」自增，作为数据库并发令牌。
        /// 并发请求同时读到「未入账」并各自生成凭证时，先到者提交后本值变化，
        /// 后到者按原值 UPDATE 影响 0 行 → EF 抛并发异常，其凭证随 SaveChanges 一并回滚，杜绝重复入账。
        /// </summary>
        public int BookingVersion { get; private set; }

        /// <summary>
        /// 冲销本条「未开具发票」的真实发票标识（仅未开票收入被补票时有值）。
        /// 有值即表示该未开票收入已由这张真票承接，不再单独确认销售额。
        /// </summary>
        public Guid? OffsetByInvoiceId { get; private set; }

        /// <summary>是否为「未开具发票」记录（未开票收入）。</summary>
        public bool IsUninvoicedRecord => IsUninvoiced(InvoiceType);

        /// <summary>商品明细行集合。</summary>
        public IReadOnlyList<InvoiceLine> Lines => _lines;

        /// <summary>合计金额（不含税）。</summary>
        public decimal TotalAmount => _lines.Sum(l => l.Amount);

        /// <summary>合计税额。</summary>
        public decimal TotalTax => _lines.Sum(l => l.TaxAmount);

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax => TotalAmount + TotalTax;

        /// <summary>新建发票，须归属于某一账套；至少一行商品明细。</summary>
        public static Invoice Create(
            Guid accountSetId,
            InvoiceDirection direction,
            string invoiceType,
            DateOnly inputDate,
            DateOnly issueDate,
            string invoiceNo,
            string partnerName,
            string? bizType,
            string? source,
            string? remark)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            GuardText(invoiceType, "发票种类", 50);
            GuardText(invoiceNo, "发票号码", MaxInvoiceNoLength);
            GuardText(partnerName, "购 / 销方名称", MaxPartnerLength);
            return new Invoice(
                Guid.NewGuid(),
                accountSetId,
                direction,
                invoiceType.Trim(),
                inputDate,
                issueDate,
                invoiceNo.Trim(),
                partnerName.Trim(),
                Normalize(bizType),
                Normalize(source),
                Normalize(remark));
        }

        /// <summary>修改发票头信息（不含状态）。</summary>
        public void Update(
            string invoiceType,
            DateOnly inputDate,
            DateOnly issueDate,
            string invoiceNo,
            string partnerName,
            string? bizType,
            string? remark)
        {
            GuardText(invoiceType, "发票种类", 50);
            GuardText(invoiceNo, "发票号码", MaxInvoiceNoLength);
            GuardText(partnerName, "购 / 销方名称", MaxPartnerLength);
            InvoiceType = invoiceType.Trim();
            InputDate = inputDate;
            IssueDate = issueDate;
            InvoiceNo = invoiceNo.Trim();
            PartnerName = partnerName.Trim();
            BizType = Normalize(bizType);
            Remark = Normalize(remark);
        }

        /// <summary>设置发票代码（税局导出导入用），可为空。</summary>
        public void SetInvoiceCode(string? invoiceCode)
            => InvoiceCode = Normalize(invoiceCode);

        /// <summary>
        /// 设置录入增强字段：统一社会信用代码 + 表头辅助核算（项目 / 部门 / 职员）+ 凭证模板。
        /// 与 Create / Update 分开，避免主构造参数膨胀；空值归一为 null。
        /// </summary>
        public void SetBookingContext(
            string? partnerTaxNo,
            Guid? projectId,
            Guid? departmentId,
            Guid? employeeId,
            Guid? voucherTemplateId)
        {
            var tax = Normalize(partnerTaxNo);
            if (tax is not null && tax.Length > MaxPartnerTaxNoLength)
            {
                throw new ArgumentException($"统一社会信用代码不能超过 {MaxPartnerTaxNoLength} 个字符。");
            }

            PartnerTaxNo = tax;
            ProjectId = projectId;
            DepartmentId = departmentId;
            EmployeeId = employeeId;
            VoucherTemplateId = voucherTemplateId;
        }

        /// <summary>
        /// 整体替换商品明细行（核心四字段版，兼容导入 / 旧调用）。行金额必须非零（红冲发票由税局取票导入，允许负数），税率 0-100。
        /// </summary>
        public void ReplaceLines(
            IReadOnlyList<(string goodsName, decimal amount, decimal taxRate, decimal taxAmount)> lines,
            bool allowNegative = false)
            => ReplaceLines(
                lines.Select(l => new LineDraft(l.goodsName, l.amount, l.taxRate, l.taxAmount)).ToList(),
                allowNegative);

        /// <summary>整体替换商品明细行（含税务归类字段）。校验口径与四字段版一致。</summary>
        public void ReplaceLines(
            IReadOnlyList<LineDraft> lines,
            bool allowNegative = false)
        {
            if (lines.Count == 0)
            {
                throw new ArgumentException("发票至少要有一行商品明细。");
            }

            var result = new List<InvoiceLine>();
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var (goodsName, amount, taxRate, taxAmount) = (line.GoodsName, line.Amount, line.TaxRate, line.TaxAmount);
                if (string.IsNullOrWhiteSpace(goodsName))
                {
                    throw new ArgumentException($"第 {i + 1} 行商品名称不能为空。");
                }

                if (amount == 0m || (!allowNegative && amount < 0m))
                {
                    throw new ArgumentException($"第 {i + 1} 行金额必须大于零。");
                }

                if (taxRate < 0m || taxRate > 100m)
                {
                    throw new ArgumentException($"第 {i + 1} 行税率必须在 0-100 之间。");
                }

                if (taxAmount < 0m && !allowNegative)
                {
                    throw new ArgumentException($"第 {i + 1} 行税额不能为负数。");
                }

                if (line.TaxMethod is { } method && method is not (0 or 1))
                {
                    throw new ArgumentException($"第 {i + 1} 行计税方法无效（0 一般 / 1 简易）。");
                }

                result.Add(new InvoiceLine(
                    Guid.NewGuid(), Id, i + 1, goodsName.Trim(), amount, taxRate, taxAmount,
                    Normalize(line.TaxItem), line.TaxMethod, Normalize(line.StampTaxItem), Normalize(line.StampTaxSubitem),
                    Normalize(line.Spec), Normalize(line.Unit), line.Quantity));
            }

            _lines.Clear();
            _lines.AddRange(result);
        }

        /// <summary>进项发票认证（登记认证日期与税款所属期）。销项发票不可认证。</summary>
        public void Authenticate(DateOnly authDate, int? taxPeriod)
        {
            if (Direction != InvoiceDirection.Purchase)
            {
                throw new InvalidOperationException("仅进项发票可以认证。");
            }

            AuthDate = authDate;
            TaxPeriod = taxPeriod;
        }

        /// <summary>变更入账状态。</summary>
        public void ChangeStatus(InvoiceStatus status)
        {
            if (!Enum.IsDefined(status))
            {
                throw new ArgumentException("发票状态无效。");
            }

            Status = status;
            BookingVersion++;
        }

        /// <summary>
        /// 是否允许在「正常入账 ↔ 暂不入账」之间切换：仅进项、且未生成凭证
        /// （未入账或已暂缓）。已入账 / 已挂凭证 / 已补票一律不允许，避免破坏已制证数据。
        /// </summary>
        public bool CanToggleSuspend()
            => Direction == InvoiceDirection.Purchase
               && VoucherId is null
               && Status is InvoiceStatus.Pending or InvoiceStatus.Suspended;

        /// <summary>
        /// 进项发票「正常入账 ↔ 暂不入账」切换守卫。非法目标状态、销项方向、
        /// 已生成凭证分别抛原因；正常路径仅切换状态并递增入账版本。
        /// </summary>
        public void ToggleSuspend(InvoiceStatus target)
        {
            if (target != InvoiceStatus.Pending && target != InvoiceStatus.Suspended)
            {
                throw new ArgumentException("入账状态只能在「正常入账」与「暂不入账」之间切换。");
            }

            if (Direction != InvoiceDirection.Purchase)
            {
                throw new InvalidOperationException("仅进项发票支持暂不入账。");
            }

            if (VoucherId is not null || Status == InvoiceStatus.Posted || Status == InvoiceStatus.Offset)
            {
                throw new InvalidOperationException("已生成凭证的发票不能切换入账状态。");
            }

            Status = target;
            BookingVersion++;
        }

        /// <summary>回填生成凭证标识。</summary>
        public void AttachVoucher(Guid voucherId)
        {
            VoucherId = voucherId == Guid.Empty ? null : voucherId;
            BookingVersion++;
        }

        /// <summary>
        /// 标记本条「未开具发票」已被某张真实发票补票冲销：置为已补票、记录来源发票，
        /// 从此不参与生成凭证（收入改由该真实发票确认）。仅未开票收入可被冲销。
        /// </summary>
        public void MarkOffset(Guid byInvoiceId)
        {
            if (!IsUninvoicedRecord)
            {
                throw new InvalidOperationException("仅「未开具发票」记录可被补票冲销。");
            }

            if (byInvoiceId == Guid.Empty)
            {
                throw new ArgumentException("必须指定冲销来源发票。");
            }

            OffsetByInvoiceId = byInvoiceId;
            Status = InvoiceStatus.Offset;
        }

        /// <summary>撤销补票冲销：恢复为未入账，重新回到入账流程（清来源发票引用）。</summary>
        public void ClearOffset()
        {
            OffsetByInvoiceId = null;
            if (Status == InvoiceStatus.Offset)
            {
                Status = InvoiceStatus.Pending;
            }
        }

        /// <summary>
        /// 自愈：清除指向已删除凭证的残留引用。
        /// 凭证被删除（进回收站或彻底删除）后，发票仍保留 VoucherId 会同时造成两个后果：
        /// 「关联凭证」列显示空白，且该发票因「已入账」被永久排除、无法再次生成凭证。
        /// 清引用时一并回退为未入账，使其重新回到入账流程。返回是否发生了变更。
        /// </summary>
        public bool ClearStaleVoucher(IReadOnlySet<Guid> existingVoucherIds)
        {
            if (VoucherId is not { } id || existingVoucherIds.Contains(id))
            {
                return false;
            }

            VoucherId = null;
            if (Status == InvoiceStatus.Posted)
            {
                Status = InvoiceStatus.Pending;
            }

            return true;
        }

        private static void GuardText(string value, string field, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"{field}不能为空。");
            }

            if (value.Trim().Length > maxLength)
            {
                throw new ArgumentException($"{field}不能超过 {maxLength} 个字符。");
            }
        }

        private static string? Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>发票商品明细行。</summary>
    public class InvoiceLine
    {
        private InvoiceLine()
        {
        }

        internal InvoiceLine(
            Guid id,
            Guid invoiceId,
            int lineNumber,
            string goodsName,
            decimal amount,
            decimal taxRate,
            decimal taxAmount,
            string? taxItem = null,
            int? taxMethod = null,
            string? stampTaxItem = null,
            string? stampTaxSubitem = null,
            string? spec = null,
            string? unit = null,
            decimal? quantity = null)
        {
            Id = id;
            InvoiceId = invoiceId;
            LineNumber = lineNumber;
            GoodsName = goodsName;
            Amount = amount;
            TaxRate = taxRate;
            TaxAmount = taxAmount;
            TaxItem = taxItem;
            TaxMethod = taxMethod;
            StampTaxItem = stampTaxItem;
            StampTaxSubitem = stampTaxSubitem;
            Spec = spec;
            Unit = unit;
            Quantity = quantity;
        }

        /// <summary>明细行标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属发票标识。</summary>
        public Guid InvoiceId { get; private set; }

        /// <summary>行号（从 1 开始）。</summary>
        public int LineNumber { get; private set; }

        /// <summary>商品名称。</summary>
        public string GoodsName { get; private set; } = null!;

        /// <summary>金额（不含税）。</summary>
        public decimal Amount { get; private set; }

        /// <summary>税率（百分比）。</summary>
        public decimal TaxRate { get; private set; }

        /// <summary>税额。</summary>
        public decimal TaxAmount { get; private set; }

        /// <summary>征税项目（货物 / 劳务 / 服务…），仅记录与展示，可为空。</summary>
        public string? TaxItem { get; private set; }

        /// <summary>计税方法：0 一般计税 / 1 简易计税，可为空。</summary>
        public int? TaxMethod { get; private set; }

        /// <summary>印花税税目，仅记录与展示，可为空。</summary>
        public string? StampTaxItem { get; private set; }

        /// <summary>印花税子目，仅记录与展示，可为空。</summary>
        public string? StampTaxSubitem { get; private set; }

        /// <summary>规格型号，可为空。</summary>
        public string? Spec { get; private set; }

        /// <summary>单位，可为空。</summary>
        public string? Unit { get; private set; }

        /// <summary>数量，可为空。</summary>
        public decimal? Quantity { get; private set; }
    }
}
