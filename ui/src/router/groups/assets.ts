/**
 * 固定资产域 chunk：资产卡片、折旧、汇总、类别、盘点。
 * 仅供 router 动态 import，禁止静态引入。
 */
export {
    AssetManage,
    AssetDepreciation,
    AssetSummary,
    AssetCategory,
    AssetCheck,
    AssetDepSummary,
    AssetChangeLedgerPage,
} from "@/pages/business/assets";
export {
    AssetWorkbench,
    AssetDocuments,
    AssetPosting,
    AssetInventory,
    AssetReports,
} from "@/pages/business/assets-v2";
