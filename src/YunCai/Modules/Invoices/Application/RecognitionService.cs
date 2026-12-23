using System.Globalization;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Invoices.Domain;
using Microsoft.Extensions.Logging;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>
    /// 发票文件识别导入应用服务：票号查重与结构化确认。
    /// 首版不创建识别任务、不持久化原始文本、不触发认证 / 抵扣 / 生成凭证。
    /// </summary>
    public sealed class RecognitionService
    {
        private const string SourceLabel = "文件识别";

        private static readonly string[] AllowedConfirmations = ["missingTaxNo", "taxRounding"];

        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IInvoiceRepository _invoiceRepository;
        private readonly ILogger<RecognitionService> _logger;

        public RecognitionService(
            IAccountSetRepository accountSetRepository,
            IInvoiceRepository invoiceRepository,
            ILogger<RecognitionService> logger)
        {
            _accountSetRepository = accountSetRepository;
            _invoiceRepository = invoiceRepository;
            _logger = logger;
        }

        // ─── check ─────────────────────────────────────────────────────────

        public async Task<RecognitionCheckResponse> CheckAsync(
            Guid accountSetId,
            RecognitionCheckRequest request,
            CancellationToken ct = default)
        {
            var (direction, _) = await ValidateShellAsync(accountSetId, request.Direction, ct);

            var normalized = new List<string>(request.InvoiceNos.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in request.InvoiceNos)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var no = NormalizeInvoiceNo(raw);
                if (no.Length > Invoice.MaxInvoiceNoLength)
                {
                    continue;
                }

                if (seen.Add(no))
                {
                    normalized.Add(no);
                }
            }

            if (normalized.Count == 0)
            {
                return new RecognitionCheckResponse();
            }

            var existing = await _invoiceRepository.FindExistingInvoiceNosAsync(
                accountSetId, direction, normalized, ct);

            return new RecognitionCheckResponse { ExistingInvoiceNos = existing };
        }

        // ─── confirm ───────────────────────────────────────────────────────

        public async Task<RecognitionConfirmResponse> ConfirmAsync(
            Guid accountSetId,
            RecognitionConfirmRequest request,
            CancellationToken ct = default)
        {
            var (direction, accountSet) = await ValidateShellAsync(accountSetId, request.Direction, ct);

            var clientIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in request.Items)
            {
                if (!clientIds.Add(item.ClientId))
                {
                    throw new InvoiceException($"clientId「{item.ClientId}」重复。");
                }
            }

            var taxpayerNumber = accountSet.TaxpayerNumber?.Trim();
            var results = new List<RecognitionResult>(request.Items.Count);

            foreach (var item in request.Items)
            {
                ct.ThrowIfCancellationRequested();

                var issues = new List<RecognitionIssue>();

                // 1. 解析金额（十进制字符串 → decimal）
                var parsed = TryParseAmounts(item, issues);

                // 2. 票种校验
                ValidateInvoiceType(item.InvoiceType, issues);

                // 3. 方向 & 主体校验
                ValidatePartyMatch(item, direction, taxpayerNumber, issues);

                // 4. 行校验 + 合计校验（票面金额解析失败时内部仍收集行级问题，仅跳过合计对碰）
                var drafts = ValidateLines(item, parsed, issues);

                if (issues.Count > 0)
                {
                    results.Add(new RecognitionResult
                    {
                        ClientId = item.ClientId,
                        Status = "rejected",
                        Issues = issues,
                    });
                    continue;
                }

                // 5. 查重
                var normalizedNo = NormalizeInvoiceNo(item.InvoiceNo);
                if (await _invoiceRepository.ExistsByInvoiceNoAsync(
                        accountSetId, direction, normalizedNo, cancellationToken: ct))
                {
                    results.Add(new RecognitionResult
                    {
                        ClientId = item.ClientId,
                        Status = "duplicate",
                        Issues = [Issue("DUPLICATE", $"发票号码「{normalizedNo}」已存在。")],
                    });
                    continue;
                }

                // 6. 创建聚合
                Invoice invoice;
                try
                {
                    var partnerName = direction == InvoiceDirection.Purchase
                        ? item.Seller.Name
                        : item.Buyer.Name;
                    var partnerTaxNo = direction == InvoiceDirection.Purchase
                        ? item.Seller.TaxNo
                        : item.Buyer.TaxNo;

                    invoice = Invoice.Create(
                        accountSetId,
                        direction,
                        item.InvoiceType,
                        item.InputDate,
                        item.IssueDate,
                        normalizedNo,
                        partnerName,
                        item.BizType,
                        SourceLabel,
                        item.Remark);

                    invoice.ReplaceLines(drafts!);
                    invoice.SetBookingContext(partnerTaxNo, null, null, null, null);
                    invoice.SetInvoiceCode(item.InvoiceCode);
                }
                catch (ArgumentException ex)
                {
                    results.Add(new RecognitionResult
                    {
                        ClientId = item.ClientId,
                        Status = "rejected",
                        Issues = [Issue("INVALID_LINE", ex.Message)],
                    });
                    continue;
                }

                // 7. 保存（逐票独立提交；票号唯一索引冲突映射为 duplicate，其余数据库异常由仓储上抛）
                if (!await _invoiceRepository.TryAddAndSaveAsync(invoice, ct))
                {
                    results.Add(new RecognitionResult
                    {
                        ClientId = item.ClientId,
                        Status = "duplicate",
                        Issues = [Issue("DUPLICATE", $"发票号码「{normalizedNo}」与已有记录冲突。")],
                    });
                    continue;
                }

                results.Add(new RecognitionResult
                {
                    ClientId = item.ClientId,
                    Status = "created",
                    InvoiceId = invoice.Id,
                });
            }

            return new RecognitionConfirmResponse { Results = results };
        }

        // ─── 内部校验 ──────────────────────────────────────────────────────

        private async Task<(InvoiceDirection Direction, AccountSet AccountSet)> ValidateShellAsync(
            Guid accountSetId, int rawDirection, CancellationToken ct)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new InvoiceException("必须指定所属账套。");
            }

            var direction = rawDirection switch
            {
                1 => InvoiceDirection.Sales,
                2 => InvoiceDirection.Purchase,
                _ => throw new InvoiceException("发票方向无效。"),
            };

            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, ct)
                ?? throw new InvoiceException("账套不存在。");

            return (direction, accountSet);
        }

        private static void ValidateInvoiceType(string invoiceType, List<RecognitionIssue> issues)
        {
            if (Invoice.IsUninvoiced(invoiceType))
            {
                issues.Add(Issue("UNSUPPORTED_TYPE",
                    field: "invoiceType",
                    message: "识别导入不支持「未开具 / 未取得」占位发票。"));
            }
        }

        private static void ValidatePartyMatch(
            RecognitionInvoiceItem item,
            InvoiceDirection direction,
            string? taxpayerNumber,
            List<RecognitionIssue> issues)
        {
            var ownTaxNo = taxpayerNumber?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(ownTaxNo))
            {
                if (!item.Confirmations.Contains("missingTaxNo"))
                {
                    issues.Add(Issue("CONFIRMATION_REQUIRED",
                        field: null,
                        message: "账套未设置纳税人识别号，请逐票确认。"));
                }

                return;
            }

            var buyerNo = item.Buyer.TaxNo?.Trim().ToUpperInvariant();
            var sellerNo = item.Seller.TaxNo?.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(buyerNo) && string.IsNullOrEmpty(sellerNo))
            {
                if (!item.Confirmations.Contains("missingTaxNo"))
                {
                    issues.Add(Issue("CONFIRMATION_REQUIRED",
                        field: null,
                        message: "买卖双方均无纳税人识别号，请确认。"));
                }

                return;
            }

            var matchBuyer = !string.IsNullOrEmpty(buyerNo) && buyerNo == ownTaxNo;
            var matchSeller = !string.IsNullOrEmpty(sellerNo) && sellerNo == ownTaxNo;

            // 购销双方税号同时命中账套税号：无法判定主体归属，一律拒绝转人工（设计文档 §2 主体判断）。
            if (matchBuyer && matchSeller)
            {
                issues.Add(Issue("TAXPAYER_MISMATCH",
                    field: null,
                    "购销双方税号均匹配账套纳税人识别号，无法判定开票主体，请人工核对发票与账套。"));
                return;
            }

            if (direction == InvoiceDirection.Purchase)
            {
                if (!matchBuyer && !matchSeller)
                {
                    issues.Add(Issue("TAXPAYER_MISMATCH",
                        field: "buyer.taxNo",
                        message: "购买方税号与账套纳税人识别号不匹配，请确认方向或账套。"));
                }
                else if (!matchBuyer && matchSeller)
                {
                    issues.Add(Issue("DIRECTION_MISMATCH",
                        field: null,
                        message: "销售方匹配账套税号，可能为销项发票而非进项。"));
                }
            }
            else
            {
                if (!matchSeller && !matchBuyer)
                {
                    issues.Add(Issue("TAXPAYER_MISMATCH",
                        field: "seller.taxNo",
                        message: "销售方税号与账套纳税人识别号不匹配，请确认方向或账套。"));
                }
                else if (!matchSeller && matchBuyer)
                {
                    issues.Add(Issue("DIRECTION_MISMATCH",
                        field: null,
                        message: "购买方匹配账套税号，可能为进项发票而非销项。"));
                }
            }
        }

        private static List<Invoice.LineDraft>? ValidateLines(
            RecognitionInvoiceItem item,
            ParsedAmounts parsed,
            List<RecognitionIssue> issues)
        {
            var drafts = new List<Invoice.LineDraft>(item.Lines.Count);

            for (var i = 0; i < item.Lines.Count; i++)
            {
                var line = item.Lines[i];

                if (!TryParseDecimal(line.Amount, out var amount) || amount <= 0)
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].amount", "行金额必须为正数。"));
                    continue;
                }

                if (!TryParseDecimal(line.TaxRate, out var taxRate) || taxRate < 0 || taxRate > 100)
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].taxRate", "行税率须在 0–100 之间。"));
                    continue;
                }

                if (!TryParseDecimal(line.TaxAmount, out var taxAmount))
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].taxAmount", "行税额格式无效。"));
                    continue;
                }

                if (taxAmount < 0)
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].taxAmount", "行税额不得为负。"));
                    continue;
                }

                // 逐行口径校验（设计文档 §5）：参考税额 = round(行金额 × 税率 ÷ 100, 2)。
                // 税率 0 且税额非零按识别错误拒绝；差 1 分须 taxRounding 确认保留票面原值；差 >1 分拒绝。
                if (taxRate == 0m && taxAmount != 0m)
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].taxAmount", "行税率为 0 但税额非零，请核对票面后人工录入。"));
                    continue;
                }

                var referenceTax = Math.Round(amount * taxRate / 100m, 2, MidpointRounding.AwayFromZero);
                var lineDiff = Math.Abs(taxAmount - referenceTax);
                if (lineDiff > 0.01m)
                {
                    issues.Add(Issue("INVALID_LINE", $"lines[{i}].taxAmount",
                        $"行税额 {taxAmount} 与金额×税率应得 {referenceTax} 相差 {lineDiff:F2}，超出 1 分容差。"));
                    continue;
                }

                if (lineDiff > 0m && !item.Confirmations.Contains("taxRounding"))
                {
                    issues.Add(Issue("CONFIRMATION_REQUIRED", $"lines[{i}].taxAmount",
                        $"行 {i + 1} 税额与金额×税率差 1 分，请确认保留票面原值。"));
                }

                decimal? quantity = null;
                if (!string.IsNullOrWhiteSpace(line.Quantity))
                {
                    if (!TryParseDecimal(line.Quantity, out var qty))
                    {
                        issues.Add(Issue("INVALID_LINE", $"lines[{i}].quantity", "数量格式无效。"));
                        continue;
                    }

                    quantity = qty;
                }

                drafts.Add(new Invoice.LineDraft(
                    line.GoodsName, amount, taxRate, taxAmount,
                    Spec: line.Spec, Unit: line.Unit, Quantity: quantity));
            }

            if (drafts.Count == 0)
            {
                return null;
            }

            if (drafts.Count != item.Lines.Count)
            {
                return null;
            }

            if (!parsed.Success || issues.Any(x => x.Code == "INVALID_LINE"))
            {
                return drafts.Count > 0 ? drafts : null;
            }

            var sumAmount = drafts.Sum(d => d.Amount);
            var sumTax = drafts.Sum(d => d.TaxAmount);
            var lineCount = drafts.Count;

            // 不含税金额合计校验（精确，无容差）
            if (Math.Abs(sumAmount - parsed.TotalAmount) > 0.01m)
            {
                issues.Add(Issue("TOTAL_MISMATCH", "totals.amount",
                    $"Σ行金额 {sumAmount} ≠ 票面不含税额 {parsed.TotalAmount}，差 {sumAmount - parsed.TotalAmount}。"));
            }

            // 税额合计校验（允许逐行四舍五入累积尾差）
            var taxTolerance = Math.Max(lineCount, 1) * 0.01m;
            if (Math.Abs(sumTax - parsed.TotalTax) > taxTolerance)
            {
                issues.Add(Issue("TOTAL_MISMATCH", "totals.taxAmount",
                    $"Σ行税额 {sumTax} 与票面税额 {parsed.TotalTax} 差 {Math.Abs(sumTax - parsed.TotalTax):F2}，超出容差 {taxTolerance:F2}。"));
            }
            else if (sumTax != parsed.TotalTax)
            {
                if (!item.Confirmations.Contains("taxRounding"))
                {
                    issues.Add(Issue("CONFIRMATION_REQUIRED", "totals.taxAmount",
                        $"Σ行税额 {sumTax} 与票面税额 {parsed.TotalTax} 差 {Math.Abs(sumTax - parsed.TotalTax):F2}，请确认保留票面原值。"));
                }
            }

            // 价税合计校验
            if (Math.Abs(sumAmount + parsed.TotalTax - parsed.TotalWithTax) > 0.01m)
            {
                issues.Add(Issue("TOTAL_MISMATCH", "totals.withTax",
                    $"不含税额 + 票面税额 ≠ 价税合计。"));
            }

            return issues.Any(x => x.Code is "TOTAL_MISMATCH" or "CONFIRMATION_REQUIRED") ? null : drafts;
        }

        // ─── 金额解析 ──────────────────────────────────────────────────────

        private readonly record struct ParsedAmounts(
            bool Success,
            decimal TotalAmount,
            decimal TotalTax,
            decimal TotalWithTax);

        private static ParsedAmounts TryParseAmounts(
            RecognitionInvoiceItem item,
            List<RecognitionIssue> issues)
        {
            var ok = true;

            if (!TryParseDecimal(item.Totals.Amount, out var amount))
            {
                issues.Add(Issue("INVALID_LINE", "totals.amount", "票面不含税金额格式无效。"));
                ok = false;
            }

            if (!TryParseDecimal(item.Totals.TaxAmount, out var tax))
            {
                issues.Add(Issue("INVALID_LINE", "totals.taxAmount", "票面税额格式无效。"));
                ok = false;
            }

            if (!TryParseDecimal(item.Totals.WithTax, out var withTax))
            {
                issues.Add(Issue("INVALID_LINE", "totals.withTax", "票面价税合计格式无效。"));
                ok = false;
            }

            return ok
                ? new ParsedAmounts(true, amount, tax, withTax)
                : new ParsedAmounts(false, 0m, 0m, 0m);
        }

        /// <summary>
        /// 将十进制字符串安全转为 decimal：拒绝指数、千分位、空白和超精度。
        /// </summary>
        private static bool TryParseDecimal(string? s, out decimal result)
        {
            result = 0m;
            if (string.IsNullOrWhiteSpace(s))
            {
                return false;
            }

            return decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out result);
        }

        // ─── 工具 ──────────────────────────────────────────────────────────

        /// <summary>
        /// 票号归一：trim → 全角转半角 → 去非字母数字 → 大写。
        /// </summary>
        public static string NormalizeInvoiceNo(string raw)
        {
            var trimmed = raw.Trim();
            var sb = new System.Text.StringBuilder(trimmed.Length);
            foreach (var ch in trimmed)
            {
                var c = ch switch
                {
                    >= '０' and <= '９' => (char)('0' + (ch - '０')),
                    >= 'Ａ' and <= 'Ｚ' => (char)('A' + (ch - 'Ａ')),
                    >= 'ａ' and <= 'ｚ' => (char)('A' + (ch - 'ａ')),
                    >= '\u0020' and <= '\u007E' when char.IsLetterOrDigit(ch) => char.ToUpperInvariant(ch),
                    _ => '\0',
                };

                if (c != '\0')
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private static RecognitionIssue Issue(string code, string? field, string message) => new()
        {
            Code = code,
            Field = field,
            Message = message,
        };

        private static RecognitionIssue Issue(string code, string message) => Issue(code, null, message);
    }
}
