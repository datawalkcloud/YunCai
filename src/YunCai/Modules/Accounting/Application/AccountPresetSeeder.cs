using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.Accounting.Application
{
    /// <summary>
    /// 建账预置：按账套所采用的会计准则，从 <c>preset_accounts</c> 表读取初始科目清单为新账套生成科目。
    /// 与新建账套的行为一致——建完即有整套科目，而不是空科目表。
    /// 清单本身是参考数据（企业会计准则 257 条、小企业会计准则 210 条），
    /// 由 <see cref="PresetChart"/> 经迁移写入，运行时不再回落到代码里的硬编码表。
    /// </summary>
    public static class AccountPresetSeeder
    {
        /// <summary>
        /// 为指定账套预置科目表；账套已有科目、或该准则没有预置清单时直接返回 0，不重复写入。
        /// 按编码长度排序写入，保证父级先建、子级后挂；上级一律取清单登记的父级编码。
        /// 清单编码按其登记位数保存，写入前先按账套的编码方案逐段对齐（如小企业清单 4-2-2 → 账套 4-3-2-2 时二级 110101 → 1101001），
        /// 避免账套元数据记一套方案、预置科目却是另一套位数。
        /// </summary>
        public static async Task<int> SeedAsync(
            Guid accountSetId,
            AccountingStandard standard,
            string codingScheme,
            IPresetAccountRepository presetRepository,
            IAccountRepository accountRepository,
            CancellationToken cancellationToken = default)
        {
            var existing = await accountRepository.GetAllAsync(accountSetId, cancellationToken);
            if (existing.Count > 0)
            {
                return 0;
            }

            var preset = await presetRepository.GetByStandardAsync(standard, cancellationToken);
            var scheme = AccountSet.ParseCodingScheme(codingScheme);

            // 两张映射都按清单的旧编码索引：找父级用旧编码，写入科目用转换后的新编码。
            var byOldCode = new Dictionary<string, Account>(StringComparer.Ordinal);
            var newCodeByOldCode = new Dictionary<string, string>(StringComparer.Ordinal);
            var usedCodes = new HashSet<string>(StringComparer.Ordinal);
            var created = 0;

            foreach (var row in preset.OrderBy(r => r.Code.Length).ThenBy(r => r.OrderNo))
            {
                string newCode;
                Account account;

                if (row.ParentCode is { Length: > 0 } parentCode
                    && byOldCode.TryGetValue(parentCode, out var parent)
                    && newCodeByOldCode.TryGetValue(parentCode, out var parentNewCode))
                {
                    // 去掉旧父级前缀得到本级片段，再按新方案该级位数对齐后接到新父级编码下。
                    var ownSegment = row.Code.StartsWith(parentCode, StringComparison.Ordinal)
                        ? row.Code[parentCode.Length..]
                        : row.Code;
                    newCode = EnsureUnique(parentNewCode + AlignSegment(ownSegment, parent.Level + 1, scheme), usedCodes);
                    account = parent.AddChild(newCode, row.Name, row.Direction, isPreset: true);
                }
                else
                {
                    // 清单登记为顶级，或上级缺失（数据被改动）时退化为顶级科目，避免整表中断。
                    newCode = EnsureUnique(AlignSegment(row.Code, 1, scheme), usedCodes);
                    account = Account.CreateRoot(accountSetId, newCode, row.Name, row.Category, row.Direction, isPreset: true);
                    // 现金类科目按编码打标，明细科目经 AddChild 继承；编辑弹窗勾选框与现金流校验都读这个标记。
                    account.SetCashAccount(Account.LooksLikeCashAccount(newCode));
                }

                byOldCode[row.Code] = account;
                newCodeByOldCode[row.Code] = newCode;
                await accountRepository.AddAsync(account, cancellationToken);
                created++;
            }

            await accountRepository.SaveChangesAsync(cancellationToken);
            return created;
        }

        /// <summary>
        /// 切换会计准则后补齐新准则预置科目中缺少的科目：账套已有科目的编码（按当前编码方案对齐后）
        /// 原样保留，仅把新准则清单里账套尚未存在的科目按清单层级挂到对应上级下。
        /// 账套没有任何科目时不做补齐（由建账预置负责）。
        /// </summary>
        public static async Task<int> AddMissingAsync(
            Guid accountSetId,
            AccountingStandard standard,
            string codingScheme,
            IPresetAccountRepository presetRepository,
            IAccountRepository accountRepository,
            CancellationToken cancellationToken = default)
        {
            var existing = await accountRepository.GetAllAsync(accountSetId, cancellationToken);
            if (existing.Count == 0)
            {
                return 0;
            }

            var preset = await presetRepository.GetByStandardAsync(standard, cancellationToken);
            if (preset.Count == 0)
            {
                return 0;
            }

            var scheme = AccountSet.ParseCodingScheme(codingScheme);
            var byCode = existing.ToDictionary(a => a.Code, StringComparer.Ordinal);
            var usedCodes = new HashSet<string>(byCode.Keys, StringComparer.Ordinal);
            var byOldCode = new Dictionary<string, Account>(StringComparer.Ordinal);
            var newCodeByOldCode = new Dictionary<string, string>(StringComparer.Ordinal);
            var created = 0;

            foreach (var row in preset.OrderBy(r => r.Code.Length).ThenBy(r => r.OrderNo))
            {
                Account? parent = null;
                string candidate;

                if (row.ParentCode is { Length: > 0 } parentCode
                    && byOldCode.TryGetValue(parentCode, out parent)
                    && newCodeByOldCode.TryGetValue(parentCode, out var parentNewCode))
                {
                    var ownSegment = row.Code.StartsWith(parentCode, StringComparison.Ordinal)
                        ? row.Code[parentCode.Length..]
                        : row.Code;
                    candidate = parentNewCode + AlignSegment(ownSegment, parent.Level + 1, scheme);
                }
                else
                {
                    candidate = AlignSegment(row.Code, 1, scheme);
                }

                // 对齐后的编码已存在（或账套里留有清单原码的旧科目）即视为已有该科目，原样保留。
                if (byCode.TryGetValue(candidate, out var found)
                    || byCode.TryGetValue(row.Code, out found))
                {
                    byOldCode[row.Code] = found;
                    newCodeByOldCode[row.Code] = found.Code;
                    continue;
                }

                var newCode = EnsureUnique(candidate, usedCodes);
                Account account;
                if (parent is not null)
                {
                    account = parent.AddChild(newCode, row.Name, row.Direction, isPreset: true);
                }
                else
                {
                    account = Account.CreateRoot(accountSetId, newCode, row.Name, row.Category, row.Direction, isPreset: true);
                    account.SetCashAccount(Account.LooksLikeCashAccount(newCode));
                }

                byCode[newCode] = account;
                byOldCode[row.Code] = account;
                newCodeByOldCode[row.Code] = newCode;
                await accountRepository.AddAsync(account, cancellationToken);
                created++;
            }

            if (created > 0)
            {
                await accountRepository.SaveChangesAsync(cancellationToken);
            }

            return created;
        }

        /// <summary>把本级片段对齐到新方案指定级次的位数：不足左侧补零，超出取末尾。</summary>
        private static string AlignSegment(string segment, int level, int[] scheme)
        {
            var index = level - 1;
            var width = index >= 0 && index < scheme.Length ? scheme[index] : segment.Length;
            var aligned = segment.PadLeft(width, '0');
            return aligned.Length > width ? aligned[(aligned.Length - width)..] : aligned;
        }

        /// <summary>转换后极少数情况下可能撞码，附加数字后缀消解。</summary>
        private static string EnsureUnique(string code, HashSet<string> used)
        {
            if (used.Add(code))
            {
                return code;
            }

            var suffix = 1;
            string candidate;
            do
            {
                candidate = $"{code}_{suffix++}";
            }
            while (!used.Add(candidate));

            return candidate;
        }
    }
}
