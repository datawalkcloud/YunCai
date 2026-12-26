namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产模块 Excel 导出生成抽象：Application 层依赖本接口而非 Infrastructure 具体实现
    /// （分层约束：Application 禁止直接引用 Infrastructure 类型），实现见 FixedAssetExportBuilder。
    /// </summary>
    public interface IAssetExcelExporter
    {
        byte[] BuildAssets(IReadOnlyList<FixedAssetDto> assets);

        byte[] BuildAssetTemplate();

        byte[] BuildDepreciationLedger(IReadOnlyList<DepreciationLedgerRowDto> rows, int period);

        byte[] BuildSummary(IReadOnlyList<FixedAssetSummaryRowDto> rows, bool byCategory);

        byte[] BuildCategories(IReadOnlyList<FixedAssetCategoryDto> categories);

        byte[] BuildCheck(IReadOnlyList<FixedAssetCheckRowDto> rows);

        byte[] BuildDepreciationSummary(IReadOnlyList<DepreciationSummaryRowDto> rows, bool byCategory, int period);

        byte[] BuildChangeLedger(IReadOnlyList<AssetChangeLedgerRowDto> rows, int startPeriod, int endPeriod);

        byte[] BuildInventory(AssetInventoryDto inventory);
    }
}
