/** 浏览器端资源上限，与设计文档 §4.1 对齐。 */

export const LIMITS = {
  maxFilesPerBatch: 100,
  maxSingleFileSize: 20 * 1024 * 1024,
  maxBatchTotalSize: 200 * 1024 * 1024,
  maxZipEntries: 1000,
  maxPagesPerDoc: 20,
  maxLinesPerInvoice: 500,
  maxConcurrentParses: 2,
  parseTimeoutMs: 30_000,
  maxCheckBatch: 100,
  maxConfirmBatch: 20,
  maxConfirmLines: 500,
  maxRequestBodyBytes: 2 * 1024 * 1024,
} as const;
