using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Assist.Application
{
    /// <summary>
    /// 辅助核算类别元数据服务：内置类别懒播种、改名、自定义类别增删与列配置。
    /// 内置类别沿用枚举编号 1–7 且不可删除（现金流、部门/项目等专用报表绑定其编号），
    /// 自定义类别从 8 起按账套内递增编号分配，存档结构沿用 voucher_entry_assists 的通用 type 列。
    /// </summary>
    public sealed class AssistCategoryService
    {
        /// <summary>自定义列键前缀，列键在类别内唯一（档案的扩展属性按该键存取）。</summary>
        private const string CustomKeyPrefix = "custom_";

        private readonly AppDbContext _db;

        public AssistCategoryService(AppDbContext db) => _db = db;

        /// <summary>确保账套的内置类别与预设列已播种，返回全部类别（含列定义）。</summary>
        public async Task<IReadOnlyList<AssistCategory>> EnsureSeededAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var existing = await LoadAsync(accountSetId, cancellationToken);
            if (existing.Count > 0) return existing;

            var seeds = AssistTypeText.All
                .Select((type, index) => new
                {
                    Type = (int)type,
                    Name = AssistTypeText.Of(type),
                    Hierarchical = AssistTypeText.SupportsHierarchy(type),
                    Order = index + 1,
                })
                .ToList();

            foreach (var seed in seeds)
            {
                var category = AssistCategory.CreateBuiltIn(accountSetId, seed.Type, seed.Name, seed.Hierarchical, seed.Order);
                AddPresetColumns(category, seed.Name);
                _db.AssistCategories.Add(category);
            }
            await _db.SaveChangesAsync(cancellationToken);
            return await LoadAsync(accountSetId, cancellationToken);
        }

        /// <summary>
        /// 只取「类别编号 → 名称」，供仅需回显类别名的调用方使用。不加载列定义、不统计档案数，
        /// 也不做懒播种写库；类别尚未初始化的账套返回空字典，由调用方回落到内置枚举文案。
        /// </summary>
        public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _db.AssistCategories
                .AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .Select(c => new { c.Type, c.Name })
                .ToDictionaryAsync(c => c.Type, c => c.Name, cancellationToken);
        }

        /// <summary>获取账套全部类别（含列定义、启用状态与档案数）。</summary>
        public async Task<IReadOnlyList<AssistCategoryDto>> GetListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            var accountSet = await _db.Set<AccountSet>().FindAsync(new object[] { accountSetId }, cancellationToken)
                             ?? throw new AssistanceException("指定的账套不存在。");
            var enabled = accountSet.EnabledAssistTypeList();
            var counts = await _db.AssistItems
                .Where(i => i.AccountSetId == accountSetId)
                .GroupBy(i => i.Type)
                .Select(g => new { Type = (int)g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Type, x => x.Count, cancellationToken);

            return categories.Select(c => new AssistCategoryDto
            {
                Type = c.Type,
                Name = c.Name,
                TypeText = c.Name,
                BuiltIn = c.BuiltIn,
                Hierarchical = c.Hierarchical,
                IsEnabled = enabled.Any(t => (int)t == c.Type),
                ItemCount = counts.GetValueOrDefault(c.Type),
                Columns = c.Columns.OrderBy(x => x.SortOrder).Select(x => new AssistColumnDto
                {
                    Id = x.Id,
                    Key = x.Key,
                    Label = x.Label,
                    IsPreset = x.IsPreset,
                    IsEnabled = x.IsEnabled,
                    SortOrder = x.SortOrder,
                }).ToList(),
            }).ToList();
        }

        /// <summary>新增自定义类别；编号从 8 起，创建后默认未启用，需在账套设置中打开。</summary>
        public async Task<AssistCategoryDto> CreateCustomAsync(Guid accountSetId, CreateAssistCategoryRequest request, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name)) throw new AssistanceException("请填写类别名称。");
            if (categories.Any(c => c.Name == name)) throw new AssistanceException("已存在同名辅助核算类别。");

            var type = Math.Max(8, categories.Count == 0 ? 8 : categories.Max(c => c.Type) + 1);
            var category = AssistCategory.CreateCustom(accountSetId, type, name, request.Hierarchical, categories.Count + 1);
            AddPresetColumns(category, name);
            _db.AssistCategories.Add(category);
            await _db.SaveChangesAsync(cancellationToken);
            return (await GetListAsync(accountSetId, cancellationToken)).First(c => c.Type == type);
        }

        /// <summary>修改类别名称；仅自定义类别可改层级规则。</summary>
        public async Task RenameAsync(Guid accountSetId, int type, UpdateAssistCategoryRequest request, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            var category = categories.FirstOrDefault(c => c.Type == type)
                           ?? throw new AssistanceException("指定的辅助核算类别不存在。");
            if (request.Name is not null)
            {
                if (categories.Any(c => c.Type != type && c.Name == request.Name.Trim()))
                    throw new AssistanceException("已存在同名辅助核算类别。");
                category.Rename(request.Name);
            }
            if (request.Hierarchical.HasValue && !category.BuiltIn)
                category.SetHierarchical(request.Hierarchical.Value);
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>删除自定义类别；内置类别、已有档案或已被科目引用的类别不可删除。</summary>
        public async Task DeleteAsync(Guid accountSetId, int type, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            var category = categories.FirstOrDefault(c => c.Type == type)
                           ?? throw new AssistanceException("指定的辅助核算类别不存在。");
            if (category.BuiltIn) throw new AssistanceException("内置类别不可删除。");
            if (await _db.AssistItems.AnyAsync(i => i.AccountSetId == accountSetId && i.Type == (AssistType)type, cancellationToken))
                throw new AssistanceException("该类别下已有档案，请先删除档案后再删除类别。");

            var referenced = await (from setting in _db.Set<AccountAssistType>()
                                    join account in _db.Accounts on setting.AccountId equals account.Id
                                    where account.AccountSetId == accountSetId && setting.Type == (AssistType)type
                                    select setting).AnyAsync(cancellationToken);
            if (referenced) throw new AssistanceException("已有科目挂接该类别，请先取消科目上的辅助核算维度。");

            _db.AssistCategories.Remove(category);
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>整体保存列配置：内置列不可删除（未提交时自动停用），自定义列未提交则删除。</summary>
        public async Task SaveColumnsAsync(Guid accountSetId, int type, SaveAssistColumnsRequest request, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            var category = categories.FirstOrDefault(c => c.Type == type)
                           ?? throw new AssistanceException("指定的辅助核算类别不存在。");

            foreach (var column in category.Columns.ToList())
            {
                var submitted = request.Columns.FirstOrDefault(x => x.Id == column.Id);
                if (submitted is null)
                {
                    if (column.IsPreset) column.SetEnabled(false);
                    else category.RemoveColumn(column);
                    continue;
                }
                column.Rename(submitted.Label);
                column.SetEnabled(submitted.IsEnabled);
            }

            // 自定义列键按「现存最大编号 + 1」推号：列数会被删除过的列拉低，用它推号会撞回仍在用的键，
            // 而 (category_id, key) 上有唯一索引，撞号直接让整次保存抛 DbUpdateException。
            var customIndex = 0;
            foreach (var key in category.Columns.Where(c => !c.IsPreset).Select(c => c.Key))
            {
                if (key.StartsWith(CustomKeyPrefix, StringComparison.Ordinal)
                    && int.TryParse(key.AsSpan(CustomKeyPrefix.Length), out var number)
                    && number > customIndex)
                {
                    customIndex = number;
                }
            }
            foreach (var item in request.Columns.Where(x => x.Id is null))
            {
                customIndex++;
                category.AddColumn($"{CustomKeyPrefix}{customIndex}", item.Label, false, item.IsEnabled, item.SortOrder);
            }
            category.ReorderColumns(request.Columns.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToList());
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>取类别显示名；找不到时回落到内置枚举文案。</summary>
        public async Task<string> GetNameAsync(Guid accountSetId, int type, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            return categories.FirstOrDefault(c => c.Type == type)?.Name ?? AssistTypeText.Of((AssistType)type);
        }

        /// <summary>取类别是否支持层级；找不到时回落到内置枚举规则。</summary>
        public async Task<bool> IsHierarchicalAsync(Guid accountSetId, int type, CancellationToken cancellationToken = default)
        {
            var categories = await EnsureSeededAsync(accountSetId, cancellationToken);
            return categories.FirstOrDefault(c => c.Type == type)?.Hierarchical
                   ?? AssistTypeText.SupportsHierarchy((AssistType)type);
        }

        private Task<List<AssistCategory>> LoadAsync(Guid accountSetId, CancellationToken cancellationToken) =>
            _db.AssistCategories
               .Include(c => c.Columns)
               .Where(c => c.AccountSetId == accountSetId)
               .OrderBy(c => c.SortOrder)
               .ToListAsync(cancellationToken);

        private static void AddPresetColumns(AssistCategory category, string name)
        {
            category.AddColumn("code", $"{name}编码", true, true, 1);
            category.AddColumn("name", $"{name}名称", true, true, 2);
            category.AddColumn("contact", "联系资料", true, true, 3);
            category.AddColumn("remark", "备注", true, true, 4);
        }
    }
}
