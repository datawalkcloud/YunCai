/**
 * 外层 ZIP 分发：解包数电票常见的「PDF + XML」打包件。
 *
 * 安全与资源约束（与 ../limits 对齐）：
 * - 条目数上限 LIMITS.maxZipEntries（1000）；
 * - 解压后累计字节上限 LIMITS.maxBatchTotalSize（200MB）：先读中央目录的
 *   声明尺寸做预检，解压后再按实际字节复核，两侧任一超限即拒绝，防压缩炸弹；
 * - 拒绝绝对路径与 `..` 穿越路径条目；
 * - 加密条目跳过并记 ENCRYPTED 说明（fflate 对加密条目会抛错，兜底捕获归一）；
 * - 内层通用 ZIP（ZIP 套 ZIP）不递归解压，仅记 note；OFD 本身是 ZIP 容器，
 *   按其内容（根目录 OFD.xml）识别为 "ofd" 条目原样返回给 OFD 解析器。
 *
 * 与 ./index 存在模块环引用（本文件用 detectFormatBytes 嗅探条目格式，
 * index 用 parseZip / containsOfdRoot 分发），双方均为运行期才调用的函数
 * 声明，ESM 循环绑定安全。
 */
import { unzipSync } from "fflate";
import type { DraftIssue } from "../types";
import { LIMITS } from "../limits";
import { detectFormatBytes } from "./index";

/** 压缩包解出并通过过滤的单个候选文件。 */
export interface ZipEntry {
  /** 归一化后的相对路径（统一用 "/" 分隔，已去除 "./" 段）。 */
  relativePath: string;
  /** 解压后的完整字节。 */
  data: ArrayBuffer;
  /** 内容嗅探结果；parseZip 只会返回 xml/ofd/pdf，"unknown" 供调用方防御。 */
  format: "xml" | "ofd" | "pdf" | "image" | "unknown";
}

/** 解包失败（结构损坏 / 加密 / 超资源）。携带可直接落入草稿的 issues。 */
export class ZipParseError extends Error {
  readonly issues: DraftIssue[];

  constructor(message: string, issues: DraftIssue[]) {
    super(message);
    this.name = "ZipParseError";
    this.issues = issues;
  }
}

// ─── 中央目录扫描（预算预检 + OFD 判定共用） ─────────────────────────────

interface CentralEntry {
  /** 已解码（UTF-8 → GBK 回退）的条目名 */
  name: string;
  directory: boolean;
  encrypted: boolean;
  /** 头部声明的解压后大小；ZIP64 标记（0xffffffff）按 0 处理，靠解压后复核兜底 */
  uncompressedSize: number;
}

/**
 * 解析 ZIP 中央目录，返回全部条目元信息（不解压数据）。
 * 结构损坏或 ZIP64 EOCD 返回 null，由调用方归一为错误。
 * 外层包受 maxSingleFileSize（20MB）约束，不会出现需要 zip64 读表的大包。
 */
function scanCentralDirectory(bytes: Uint8Array): CentralEntry[] | null {
  const EOCD_SIG = 0x06054b50;
  const CD_SIG = 0x02014b50;
  if (bytes.length < 22) return null;
  const dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);

  // EOCD 记录在最末尾 22 字节起、允许 65535 字节注释的范围内
  const min = Math.max(0, bytes.length - (22 + 0xffff));
  let eocd = -1;
  for (let i = bytes.length - 22; i >= min; i--) {
    if (dv.getUint32(i, true) === EOCD_SIG) {
      eocd = i;
      break;
    }
  }
  if (eocd < 0) return null;

  const count = dv.getUint16(eocd + 10, true);
  const cdOffset = dv.getUint32(eocd + 16, true);
  if (count === 0xffff || cdOffset === 0xffffffff) return null; // ZIP64 不支持

  const entries: CentralEntry[] = [];
  let off = cdOffset;
  for (let n = 0; n < count; n++) {
    if (off + 46 > bytes.length || dv.getUint32(off, true) !== CD_SIG) return null;
    const flags = dv.getUint16(off + 8, true);
    // 外部属性高字节：DOS 属性，0x10 = directory
    const externalAttrs = dv.getUint32(off + 38, true);
    const nameLen = dv.getUint16(off + 28, true);
    const extraLen = dv.getUint16(off + 30, true);
    const commentLen = dv.getUint16(off + 32, true);
    const raw = bytes.subarray(off + 46, off + 46 + nameLen);
    if (raw.length < nameLen) return null;
    const name = decodeFilenameBytes(raw);
    entries.push({
      name,
      directory: (externalAttrs & 0x10) !== 0 || name.endsWith("/"),
      encrypted: (flags & 0x1) !== 0,
      uncompressedSize: dv.getUint32(off + 24, true) >>> 0,
    });
    off += 46 + nameLen + extraLen + commentLen;
  }
  return entries;
}

/**
 * 按内容判定是否为 OFD：ZIP 容器且根目录存在 OFD.xml（OFD 规范强制文件名）。
 * 供 index 的格式嗅探调用，避免对 OFD 做通用 ZIP 解包。
 */
export function containsOfdRoot(bytes: Uint8Array): boolean {
  const entries = scanCentralDirectory(bytes);
  if (!entries) return false;
  return entries.some((e) => !e.directory && e.name === "OFD.xml");
}

// ─── 文件名解码（UTF-8 → GBK 回退） ─────────────────────────────────────

const REPLACEMENT_CHAR = "\uFFFD";

/**
 * 条目名字节 → 字符串。fflate 对未带 UTF-8 标志的文件名默认按 Latin-1 解码，
 * 国内开票平台的 ZIP 大量使用 GBK 文件名，故自定义 filenameDecoder 走这里：
 * 先按严格 UTF-8，失败（或结果满是替换字符、即乱码）再试 GBK，
 * 最后回退到非严格 UTF-8（带替换符也总比丢条目好）。
 */
function decodeFilenameBytes(raw: Uint8Array): string {
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(raw);
  } catch {
    // 非合法 UTF-8，进入 GBK 回退
  }
  try {
    const gbk = new TextDecoder("gbk").decode(raw);
    if (!gbk.includes(REPLACEMENT_CHAR)) return gbk;
  } catch {
    // 当前环境无 GBK 解码器
  }
  return new TextDecoder("utf-8").decode(raw);
}

// ─── 解包主流程 ───────────────────────────────────────────────────────────

/**
 * 解压外层 ZIP，返回其中可继续识别的发票文件条目。
 *
 * @param buffer     外层 ZIP 的完整字节
 * @param sourceFile 来源文件名（仅用于 issue 文案定位）
 * @param notes      可选：非致命跳过项说明的收集器（内层 ZIP、非法路径、加密条目等）
 */
export async function parseZip(
  buffer: ArrayBuffer,
  sourceFile: string,
  notes?: DraftIssue[],
): Promise<ZipEntry[]> {
  const bytes = new Uint8Array(buffer);
  if (bytes.length < 4 || bytes[0] !== 0x50 || bytes[1] !== 0x4b) {
    throw new ZipParseError(`"${sourceFile}" 不是有效的 ZIP 容器`, [
      { code: "PARSE_INCOMPLETE", message: "ZIP 魔数（PK）缺失，文件可能已损坏" },
    ]);
  }

  const collected = notes ?? [];

  // 1) 中央目录预检：条目数 / 声明解压尺寸 / 加密条目，全部在解压前拦截
  const central = scanCentralDirectory(bytes);
  if (central === null) {
    throw new ZipParseError(`压缩包 "${sourceFile}" 结构损坏`, [
      {
        code: "PARSE_INCOMPLETE",
        message: "无法读取压缩包中央目录（结构损坏或使用了不受支持的 ZIP64 布局）",
      },
    ]);
  }
  if (central.length > LIMITS.maxZipEntries) {
    throw new ZipParseError(`压缩包 "${sourceFile}" 条目数超过上限`, [
      {
        code: "RESOURCE_EXCEEDED",
        message: `压缩包内条目数 ${central.length} 超过上限 ${LIMITS.maxZipEntries}`,
      },
    ]);
  }
  let declaredBytes = 0;
  let encryptedCount = 0;
  for (const e of central) {
    if (e.directory) continue;
    if (e.encrypted) {
      encryptedCount += 1;
      continue;
    }
    declaredBytes += e.uncompressedSize;
    if (declaredBytes > LIMITS.maxBatchTotalSize) {
      throw new ZipParseError(`压缩包 "${sourceFile}" 解压后总大小超过上限`, [
        {
          code: "RESOURCE_EXCEEDED",
          message: `声明的解压后累计大小超过 ${bytesToMb(LIMITS.maxBatchTotalSize)}MB，疑似压缩炸弹，已拒绝解压`,
        },
      ]);
    }
  }
  if (encryptedCount === central.filter((e) => !e.directory).length && encryptedCount > 0) {
    throw new ZipParseError(`压缩包 "${sourceFile}" 已加密`, [
      { code: "ENCRYPTED", message: "压缩包带口令加密，浏览器端无法解析，请解压后单独上传" },
    ]);
  }
  if (encryptedCount > 0) {
    collected.push({
      code: "ENCRYPTED",
      message: `跳过 ${encryptedCount} 个加密条目：浏览器端无法解密带口令的文件`,
    });
  }

  // 2) 解压。目录与加密条目用 filter 排除（unzipSync 遇到未过滤的加密条目会抛错）；
  //    若打包工具不合规、中央目录未标加密位，则由 catch 按错误文案兜底归一。
  let files: Record<string, Uint8Array>;
  try {
    files = unzipSync(bytes, {
      filenameDecoder: decodeFilenameBytes,
      filter: (f) => !f.name.endsWith("/") && !containsEncrypted(central, f.name),
    });
  } catch (err) {
    throw classifyUnzipError(err, sourceFile);
  }

  // 3) 复核实际解压字节（防头部谎报），并按内容过滤出发票条目
  const out: ZipEntry[] = [];
  let actualBytes = 0;
  for (const [name, data] of Object.entries(files)) {
    actualBytes += data.length;
    if (actualBytes > LIMITS.maxBatchTotalSize) {
      throw new ZipParseError(`压缩包 "${sourceFile}" 解压后总大小超过上限`, [
        {
          code: "RESOURCE_EXCEEDED",
          message: `实际解压累计大小超过 ${bytesToMb(LIMITS.maxBatchTotalSize)}MB（中央目录声明与实际不符），已中止`,
        },
      ]);
    }
    handleEntry(name, data, out, collected);
  }
  return out;
}

/** 中央目录里该条目是否被标记为加密（filter 阶段只有名字可用）。 */
function containsEncrypted(central: CentralEntry[], name: string): boolean {
  const e = central.find((c) => c.name === name);
  return e !== undefined && e.encrypted;
}

/** 把单个条目按内容归类：保留 xml/ofd/pdf，拒绝内层 ZIP，跳过杂项与非法路径。 */
function handleEntry(
  name: string,
  data: Uint8Array,
  out: ZipEntry[],
  notes: DraftIssue[],
): void {
  if (name.endsWith("/")) return; // 目录（filter 正常已排除，防御漏网）

  const relativePath = sanitizeRelativePath(name);
  if (relativePath === null) {
    notes.push({
      code: "PARSE_INCOMPLETE",
      message: `拒绝不安全的压缩包路径 "${name}"（绝对路径或包含 ".."）`,
    });
    return;
  }

  const format = detectFormatBytes(data);
  switch (format) {
    case "pdf":
    case "xml":
    case "ofd":
    case "image":
      out.push({ relativePath, data: toArrayBuffer(data), format });
      return;
    case "zip":
      // OFD 已在上一分支按 "ofd" 放行；这里剩下的是 ZIP 套 ZIP，不递归展开
      notes.push({
        code: "UNSUPPORTED_LAYOUT",
        message: `跳过内层压缩包 "${relativePath}"：不支持 ZIP 嵌套，请单独上传其中的发票文件`,
      });
      return;
    default:
      // 图片 / .txt / .sig 等非发票载荷：静默跳过
      return;
  }
}

/**
 * 校验并归一化相对路径。非法（绝对路径、Windows 盘符、".." 穿越）返回 null。
 */
function sanitizeRelativePath(name: string): string | null {
  const unified = name.replace(/\\/g, "/");
  if (unified.startsWith("/")) return null;
  if (/^[a-zA-Z]:/.test(unified)) return null;
  const parts: string[] = [];
  for (const seg of unified.split("/")) {
    if (seg === "" || seg === ".") continue;
    if (seg === "..") return null;
    parts.push(seg);
  }
  return parts.length > 0 ? parts.join("/") : null;
}

// ─── 错误归一 ─────────────────────────────────────────────────────────────

/** fflate 对加密/损坏条目抛错且无稳定错误码，按文案识别。 */
function classifyUnzipError(err: unknown, sourceFile: string): ZipParseError {
  if (err instanceof ZipParseError) return err;
  const message = err instanceof Error ? err.message : String(err);
  if (/encrypt|password/i.test(message)) {
    return new ZipParseError(`压缩包 "${sourceFile}" 已加密，无法解压`, [
      { code: "ENCRYPTED", message: "压缩包带口令加密，浏览器端无法解析，请解压后单独上传" },
    ]);
  }
  return new ZipParseError(`压缩包 "${sourceFile}" 解析失败`, [
    { code: "PARSE_INCOMPLETE", message: `压缩包结构损坏或含不支持的压缩算法：${message}` },
  ]);
}

// ─── 小工具 ─────────────────────────────────────────────────────────────

/** 复制到独立 ArrayBuffer（unzipSync 通常已是，防御共享缓冲的极端情形）。 */
function toArrayBuffer(u8: Uint8Array): ArrayBuffer {
  if (u8.byteOffset === 0 && u8.byteLength === u8.buffer.byteLength) {
    return u8.buffer as ArrayBuffer;
  }
  return u8.slice().buffer;
}

function bytesToMb(n: number): number {
  return Math.round(n / (1024 * 1024));
}
