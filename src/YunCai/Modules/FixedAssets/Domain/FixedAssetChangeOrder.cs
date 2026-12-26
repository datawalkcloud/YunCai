using System.Text.Json;

namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>
    /// 资产变动单：发起一次部门调拨 / 原值变更 / 使用年限变更 / 折旧方法变更 / 停用 / 启用 / 累计折旧调整的单据留痕。
    /// 发起即生效：同一事务内作用到卡片并写一条 <see cref="FixedAssetChange"/> 变更记录；
    /// 变更前后快照以 JSON 文本保存（字段名 → 「旧值 → 新值」），单据状态见 <see cref="ChangeOrderStatus"/>。
    /// </summary>
    public class FixedAssetChangeOrder
    {
        /// <summary>快照文本最大长度。</summary>
        public const int MaxSnapshotLength = 2000;

        /// <summary>发起人最大长度。</summary>
        public const int MaxInitiatorLength = 50;

        private FixedAssetChangeOrder()
        {
        }

        public FixedAssetChangeOrder(
            Guid id,
            Guid accountSetId,
            Guid assetId,
            FixedAssetChangeKind kind,
            int effectivePeriod,
            string snapshot,
            string initiator,
            Guid changeId)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("变动单必须归属账套。");
            }

            if (assetId == Guid.Empty)
            {
                throw new ArgumentException("变动单必须关联资产卡片。");
            }

            if (effectivePeriod is < 100000 or > 999999)
            {
                throw new ArgumentException("生效期间格式不正确，应为 yyyyMM。");
            }

            if (string.IsNullOrWhiteSpace(snapshot) || snapshot.Length > MaxSnapshotLength)
            {
                throw new ArgumentException($"变动快照不能为空且不能超过 {MaxSnapshotLength} 个字符。");
            }

            Id = id;
            AccountSetId = accountSetId;
            AssetId = assetId;
            Kind = kind;
            EffectivePeriod = effectivePeriod;
            Snapshot = snapshot.Trim();
            Initiator = string.IsNullOrWhiteSpace(initiator) ? "系统" : initiator.Trim();
            if (Initiator.Length > MaxInitiatorLength)
            {
                throw new ArgumentException($"发起人不能超过 {MaxInitiatorLength} 个字符。");
            }
            ChangeId = changeId;
            Status = ChangeOrderStatus.Applied;
            CreatedAt = DateTime.UtcNow;
        }

        /// <summary>变动单标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>关联资产卡片标识。</summary>
        public Guid AssetId { get; private set; }

        /// <summary>变动类型。</summary>
        public FixedAssetChangeKind Kind { get; private set; }

        /// <summary>生效期间（yyyyMM）：从该期间起按新参数计提 / 切换费用归属。</summary>
        public int EffectivePeriod { get; private set; }

        /// <summary>变更前后快照（JSON 文本，字段名 → 「旧值 → 新值」）。</summary>
        public string Snapshot { get; private set; } = null!;

        /// <summary>发起人。</summary>
        public string Initiator { get; private set; } = null!;

        /// <summary>关联变更记录标识（同事务写入的 <see cref="FixedAssetChange"/>，凭证状态由其派生）。</summary>
        public Guid ChangeId { get; private set; }

        /// <summary>单据状态。</summary>
        public ChangeOrderStatus Status { get; private set; }

        /// <summary>发起时间。</summary>
        public DateTime CreatedAt { get; private set; }

        /// <summary>把「字段 → 旧 / 新」映射序列化为快照文本（服务层构造，实体只管落库口径）。</summary>
        public static string BuildSnapshot(IReadOnlyDictionary<string, (string Before, string After)> changes)
        {
            var payload = changes.ToDictionary(
                p => p.Key,
                p => new { before = p.Value.Before, after = p.Value.After });
            return JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
        }
    }
}
