namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 一张待导出的账页：页头信息 + 压平后的列名 + 表体行。
    /// 多级表头在此压平成「组名-子列名」，由基础设施层打印版式写成单张 .xlsx。
    /// </summary>
    public sealed class LedgerExportSheet
    {
        /// <summary>工作表名（账页中文名）。</summary>
        public required string Name { get; init; }

        /// <summary>导出标题，默认为工作表名；明细账单科目时为「库存现金 明细账」。</summary>
        public string? Title { get; init; }

        /// <summary>页头「科目」一项，如「1001 库存现金」「所有」；为空时不显示该项。</summary>
        public string? Subject { get; init; }

        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>压平后的列名，顺序与 <see cref="Rows"/> 每行的单元格一致。</summary>
        public required IReadOnlyList<string> Columns { get; init; }

        /// <summary>表体行，含各段合计行与最后的总计行。</summary>
        public required IReadOnlyList<IReadOnlyList<object?>> Rows { get; init; }

        /// <summary>账页特有信息（如多栏账的科目路径、账龄的口径说明），追加在页头下方。</summary>
        public IReadOnlyList<KeyValuePair<string, string>> ExtraInfo { get; init; } = [];
    }

    /// <summary>把各账页的查询结果投影成 <see cref="LedgerExportSheet"/>，列与页面表格一致。</summary>
    public static class LedgerExportProjector
    {
        /// <summary>按账页种类投影导出内容；<paramref name="page"/> 须是对应种类的 DTO。</summary>
        public static LedgerExportSheet Project(LedgerExportKind kind, object page, LedgerQueryOptions? options = null) => kind switch
        {
            LedgerExportKind.Subsidiary => Subsidiary((SubsidiaryLedgerDto)page, options),
            LedgerExportKind.General => General((GeneralLedgerDto)page, options),
            LedgerExportKind.Journal => Journal((VoucherJournalDto)page),
            LedgerExportKind.VoucherSummary => VoucherSummary((VoucherSummaryDto)page),
            LedgerExportKind.AssistBalance => AssistBalance((AssistBalanceDto)page, options),
            LedgerExportKind.AssistSubsidiary => AssistSubsidiary((AssistSubsidiaryDto)page, options),
            LedgerExportKind.AssistCombine => AssistCombine((AssistCombineDto)page, options),
            LedgerExportKind.MultiColumn => MultiColumn((MultiColumnDto)page),
            LedgerExportKind.Ageing => Ageing((AgeingAnalysisDto)page),
            _ => throw new LedgerException("不支持导出的账页类型。"),
        };

        private static LedgerExportSheet Subsidiary(SubsidiaryLedgerDto dto, LedgerQueryOptions? options)
        {
            // 页面上关掉「显示对方科目」时导出也不出这一列，。
            var showCounterAccount = options?.ShowCounterAccount ?? true;
            var showQty = options?.ShowQtyAmount ?? false;
            var isCurrency = dto.CurrencyId is not null;
            var columns = new List<string> { "日期", "凭证字号", "科目编码", "科目名称", "摘要" };
            if (showCounterAccount)
            {
                columns.Add("对方科目");
            }

            if (isCurrency)
            {
                columns.AddRange(new[] { "借方(原币)", "借方(本位币)", "贷方(原币)", "贷方(本位币)", "方向", "余额(原币)", "余额(本位币)" });
            }
            else if (showQty)
            {
                // 数量金额式：借/贷/余额各带 数量·单价·金额（列名含「借/贷/余额」以继承金额右对齐样式）。
                columns.AddRange(new[]
                {
                    "借方数量", "借方单价", "借方金额",
                    "贷方数量", "贷方单价", "贷方金额",
                    "方向",
                    "余额数量", "余额单价", "余额金额",
                });
            }
            else
            {
                columns.AddRange(new[] { "借方", "贷方", "方向", "余额" });
            }

            var rows = new List<IReadOnlyList<object?>>();
            foreach (var account in dto.Accounts)
            {
                foreach (var row in account.Rows)
                {
                    var cells = new List<object?> { row.Date, row.VoucherNo, account.Code, account.Name, row.Summary };
                    if (showCounterAccount)
                    {
                        cells.Add(row.CounterAccount);
                    }

                    if (isCurrency)
                    {
                        cells.AddRange(new object?[]
                        {
                            ZeroToNull(row.DebitForeign), row.Debit,
                            ZeroToNull(row.CreditForeign), row.Credit,
                            row.Direction,
                            ZeroToNull(row.BalanceForeign), row.Balance,
                        });
                    }
                    else if (showQty)
                    {
                        cells.AddRange(new object?[]
                        {
                            ZeroToNull(row.DebitQty), ZeroToNull(row.DebitPrice), row.Debit,
                            ZeroToNull(row.CreditQty), ZeroToNull(row.CreditPrice), row.Credit,
                            row.Direction,
                            ZeroToNull(row.BalanceQty), ZeroToNull(row.BalancePrice), row.Balance,
                        });
                    }
                    else
                    {
                        cells.AddRange(new object?[] { row.Debit, row.Credit, row.Direction, row.Balance });
                    }

                    rows.Add(cells);
                }
            }

            var single = dto.Accounts.Count == 1 ? dto.Accounts[0] : null;
            return Sheet(
                LedgerExportKind.Subsidiary,
                dto.Meta,
                columns,
                rows,
                title: single is null ? null : $"{single.Name} 明细账",
                subject: SubjectOf(options, dto.Accounts.Select(a => (a.Code, a.Name))));
        }

        /// <summary>数量/单价导出留白而非 0，避免满屏 0.00。</summary>
        private static decimal? ZeroToNull(decimal value) => value == 0m ? null : value;

        private static LedgerExportSheet General(GeneralLedgerDto dto, LedgerQueryOptions? options)
        {
            var columns = new[]
            {
                "科目编码", "科目名称", "期间",
                "期初余额-借方", "期初余额-贷方", "本期发生-借方", "本期发生-贷方", "期末余额-借方", "期末余额-贷方", "方向",
            };
            var rows = new List<IReadOnlyList<object?>>();

            foreach (var account in dto.Accounts)
            {
                foreach (var row in account.Rows)
                {
                    rows.Add(new object?[]
                    {
                        account.Code, account.Name, row.PeriodText,
                        row.OpeningDebit, row.OpeningCredit, row.Debit, row.Credit, row.EndingDebit, row.EndingCredit, row.Direction,
                    });
                }

                rows.Add(new object?[]
                {
                    account.Code, account.Name, "合计", null, null, account.TotalDebit, account.TotalCredit, null, null, null,
                });
            }

            return Sheet(LedgerExportKind.General, dto.Meta, columns, rows,
                subject: SubjectOf(options, dto.Accounts.Select(a => (a.Code, a.Name))));
        }

        private static LedgerExportSheet Journal(VoucherJournalDto dto)
        {
            var columns = new[] { "日期", "凭证号", "摘要", "科目编码", "科目名称", "借方", "贷方", "制单人", "审核人", "附件张数" };
            var rows = dto.Rows
                .Select(r => (IReadOnlyList<object?>)new object?[]
                {
                    r.Date, r.VoucherNo, r.Summary, r.AccountCode, r.AccountName, r.Debit, r.Credit, r.Preparer, r.Reviewer, r.AttachmentCount,
                })
                .ToList();

            rows.Add(new object?[]
            {
                null, null, $"合计（{dto.VoucherCount} 张）", null, null, dto.TotalDebit, dto.TotalCredit, null, null, dto.TotalAttachments,
            });

            return Sheet(LedgerExportKind.Journal, dto.Meta, columns, rows);
        }

        private static LedgerExportSheet VoucherSummary(VoucherSummaryDto dto)
        {
            var columns = new[] { "科目编码", "科目名称", "凭证张数", "借方", "贷方" };
            var rows = dto.Rows
                .Select(r => (IReadOnlyList<object?>)new object?[] { r.Code, r.Name, r.VoucherCount, r.Debit, r.Credit })
                .ToList();

            rows.Add(new object?[] { "合计", null, dto.VoucherCount, dto.TotalDebit, dto.TotalCredit });

            return Sheet(LedgerExportKind.VoucherSummary, dto.Meta, columns, rows,
                new KeyValuePair<string, string>[] { new("附件张数", dto.AttachmentCount.ToString()) });
        }

        private static LedgerExportSheet AssistBalance(AssistBalanceDto dto, LedgerQueryOptions? options)
        {
            var showQty = options?.ShowQtyAmount ?? false;
            var cols = new List<string>
            {
                "科目编码", "科目名称", $"{dto.AssistTypeText}编码", $"{dto.AssistTypeText}名称",
                "期初余额-借方", "期初余额-贷方", "本期发生-借方", "本期发生-贷方", "期末余额-借方", "期末余额-贷方", "方向",
            };
            if (showQty)
            {
                cols.AddRange(new[] { "期初数量", "收入数量", "发出数量", "结存数量" });
            }
            var columns = cols.ToArray();
            var rows = new List<IReadOnlyList<object?>>();

            foreach (var account in dto.Accounts)
            {
                foreach (var row in account.Rows)
                {
                    var cells = new List<object?>
                    {
                        account.Code, account.Name, row.Code, row.Name,
                        row.OpeningDebit, row.OpeningCredit, row.PeriodDebit, row.PeriodCredit, row.EndingDebit, row.EndingCredit, row.Direction,
                    };
                    if (showQty)
                    {
                        cells.AddRange(new object?[] { ZeroToNull(row.OpeningQty), ZeroToNull(row.PeriodInQty), ZeroToNull(row.PeriodOutQty), ZeroToNull(row.EndingQty) });
                    }

                    rows.Add(cells);
                }
            }

            return Sheet(LedgerExportKind.AssistBalance, dto.Meta, columns, rows);
        }

        private static LedgerExportSheet AssistSubsidiary(AssistSubsidiaryDto dto, LedgerQueryOptions? options)
        {
            var showQty = options?.ShowQtyAmount ?? false;
            var cols = new List<string>
            {
                "科目编码", "科目名称", $"{dto.AssistTypeText}编码", $"{dto.AssistTypeText}名称",
                "日期", "凭证号", "摘要", "对方科目", "借方", "贷方", "方向", "余额",
            };
            if (showQty)
            {
                cols.AddRange(new[] { "借方数量", "借方单价", "贷方数量", "贷方单价", "余额数量", "余额单价" });
            }
            var columns = cols.ToArray();
            var rows = new List<IReadOnlyList<object?>>();

            foreach (var account in dto.Accounts)
            {
                foreach (var item in account.Items)
                {
                    foreach (var row in item.Rows)
                    {
                        var cells = new List<object?>
                        {
                            account.Code, account.Name, item.Code, item.Name,
                            row.Date, row.VoucherNo, row.Summary, row.CounterAccount, row.Debit, row.Credit, row.Direction, row.Balance,
                        };
                        if (showQty)
                        {
                            cells.AddRange(new object?[]
                            {
                                ZeroToNull(row.DebitQty), ZeroToNull(row.DebitPrice),
                                ZeroToNull(row.CreditQty), ZeroToNull(row.CreditPrice),
                                ZeroToNull(row.BalanceQty), ZeroToNull(row.BalancePrice),
                            });
                        }

                        rows.Add(cells);
                    }

                    rows.Add(new object?[]
                    {
                        account.Code, account.Name, item.Code, item.Name, null, null, "合计", null, item.TotalDebit, item.TotalCredit, null, null,
                    });
                }
            }

            return Sheet(LedgerExportKind.AssistSubsidiary, dto.Meta, columns, rows);
        }
        private static LedgerExportSheet AssistCombine(AssistCombineDto dto, LedgerQueryOptions? options)
        {
            var showQty = dto.ShowQtyAmount || (options?.ShowQtyAmount ?? false);
            // 一行一个「主档案 × 次档案」组合，勾选显示科目时前面多出科目两列；列顺序与页面表格一致。
            var columns = new List<string>();
            if (dto.ShowAccount)
            {
                columns.AddRange(new[] { "科目编码", "科目名称" });
            }

            columns.AddRange(new[]
            {
                $"{dto.AssistTypeText}编码", $"{dto.AssistTypeText}名称",
                $"{dto.SecondaryAssistTypeText}编码", $"{dto.SecondaryAssistTypeText}名称",
                "期初余额-借方", "期初余额-贷方", "本期发生-借方", "本期发生-贷方", "期末余额-借方", "期末余额-贷方",
            });
            if (showQty)
            {
                columns.AddRange(new[] { "期初数量", "收入数量", "发出数量", "结存数量" });
            }

            var rows = dto.Rows
                .Select(row =>
                {
                    var cells = new List<object?>();
                    if (dto.ShowAccount)
                    {
                        cells.Add(row.AccountCode);
                        cells.Add(row.AccountName);
                    }

                    cells.AddRange(new object?[]
                    {
                        row.PrimaryCode, row.PrimaryName, row.SecondaryCode, row.SecondaryName,
                        row.OpeningDebit, row.OpeningCredit, row.PeriodDebit, row.PeriodCredit, row.EndingDebit, row.EndingCredit,
                    });
                    if (showQty)
                    {
                        cells.AddRange(new object?[]
                        {
                            ZeroToNull(row.OpeningQty), ZeroToNull(row.PeriodInQty), ZeroToNull(row.PeriodOutQty), ZeroToNull(row.EndingQty),
                        });
                    }

                    return (IReadOnlyList<object?>)cells;
                })
                .ToList();

            // 合计行：借贷/发生额各合计置于 6 个金额列，「合计」占首列、前面主/次档案列留空；数量跨单位不相加，数量列留白。
            var prefixCount = (dto.ShowAccount ? 2 : 0) + 4;
            var total = new List<object?> { "合计" };
            total.AddRange(Enumerable.Repeat<object?>(null, prefixCount - 1));
            total.AddRange(new object?[]
            {
                dto.TotalOpeningDebit, dto.TotalOpeningCredit, dto.TotalPeriodDebit, dto.TotalPeriodCredit, dto.TotalEndingDebit, dto.TotalEndingCredit,
            });
            if (showQty)
            {
                total.AddRange(Enumerable.Repeat<object?>(null, 4));
            }
            rows.Add(total);

            return Sheet(LedgerExportKind.AssistCombine, dto.Meta, columns, rows,
                new KeyValuePair<string, string>[]
                {
                    new("主维度", dto.AssistTypeText),
                    new("次维度", dto.SecondaryAssistTypeText),
                });
        }

        /// <summary>多栏账：日期/凭证号/摘要/借方/贷方/方向/余额，之后每个栏目一列（带符号，红字为负），列序与页面一致。</summary>
        private static LedgerExportSheet MultiColumn(MultiColumnDto dto)
        {
            var columns = new List<string> { "日期", "凭证号", "摘要", "借方", "贷方", "方向", "余额" };
            columns.AddRange(dto.Columns.Select(header => $"{header.Code} {header.Name}"));

            var rows = new List<IReadOnlyList<object?>>();
            foreach (var row in dto.Rows)
            {
                var cells = new List<object?> { row.Date, row.VoucherNo, row.Summary, row.Debit, row.Credit, row.Direction, row.Balance };
                for (var i = 0; i < dto.Columns.Count; i++)
                {
                    cells.Add(i < row.Amounts.Count ? row.Amounts[i] : 0m);
                }

                rows.Add(cells);
            }

            return Sheet(LedgerExportKind.MultiColumn, dto.Meta, columns, rows,
                new KeyValuePair<string, string>[] { new("栏目方向", dto.ColumnDirection) },
                title: $"{dto.Name} 多栏账",
                subject: $"{dto.Code} {dto.Name}");
        }

        private static LedgerExportSheet Ageing(AgeingAnalysisDto dto)
        {
            var columns = new List<string> { "科目编码", "科目名称", $"{dto.AssistTypeText}编码", $"{dto.AssistTypeText}名称", "方向", "期末余额" };
            columns.AddRange(dto.BucketLabels);

            var bucketTotals = new decimal[dto.BucketLabels.Count];
            var rows = new List<IReadOnlyList<object?>>();

            foreach (var account in dto.Accounts)
            {
                foreach (var item in account.Items)
                {
                    var cells = new List<object?> { account.Code, account.Name, item.Code, item.Name, item.Direction, item.Total };
                    for (var i = 0; i < dto.BucketLabels.Count; i++)
                    {
                        var amount = i < item.Buckets.Count ? item.Buckets[i].Amount : 0m;
                        bucketTotals[i] += amount;
                        cells.Add(amount);
                    }

                    rows.Add(cells);
                }
            }

            var total = new List<object?> { "合计", null, null, null, null, dto.Total };
            for (var i = 0; i < bucketTotals.Length; i++)
            {
                total.Add(bucketTotals[i]);
            }

            rows.Add(total);

            return Sheet(LedgerExportKind.Ageing, dto.Meta, columns, rows,
                new KeyValuePair<string, string>[]
                {
                    new("截止日期", dto.AsOfDate),
                    new("核算维度", dto.AssistTypeText),
                    new("口径说明", dto.Note),
                });
        }

        private static LedgerExportSheet Sheet(
            LedgerExportKind kind,
            LedgerMetaDto meta,
            IReadOnlyList<string> columns,
            IReadOnlyList<IReadOnlyList<object?>> rows,
            IReadOnlyList<KeyValuePair<string, string>>? extraInfo = null,
            string? title = null,
            string? subject = null)
        {
            return new LedgerExportSheet
            {
                Name = LedgerExportKindText.Of(kind),
                Title = title,
                Subject = subject,
                Meta = meta,
                Columns = columns,
                Rows = rows,
                ExtraInfo = extraInfo ?? [],
            };
        }

        /// <summary>页头「科目」：按查询条件显示单科目、编码区间或「所有」。</summary>
        private static string SubjectOf(LedgerQueryOptions? options, IEnumerable<(string Code, string Name)> accounts)
        {
            var from = options?.AccountFrom;
            var to = options?.AccountTo;
            if (string.IsNullOrEmpty(from) && string.IsNullOrEmpty(to))
            {
                return "所有";
            }

            if (!string.IsNullOrEmpty(from) && from == to)
            {
                var name = accounts.FirstOrDefault(a => a.Code == from).Name;
                return string.IsNullOrWhiteSpace(name) ? from : $"{from} {name}";
            }

            return $"{from} 至 {to}";
        }
    }
}
