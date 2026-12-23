/**
 * 本地 OCR（tesseract.js + chi_sim）：为无文字层的图片 / 扫描 PDF 产出带坐标文本行。
 *
 * 资源全部本地自托管（public/vendor/tesseract/，构建插件从 node_modules 复制），
 * 私有部署不依赖外网。worker 为会话级单例，识别任务由单 worker 天然串行。
 * 模型加载失败抛 OcrUnavailableError，由调用方退回「请手工录入」提示（设计 §1 P1 约定）。
 */
// tesseract.js 是 CJS 包；rolldown/vite 预构建后命名空间只有 default 导出，
// 命名导入会拿到 undefined（实测浏览器里 createWorker 挂死），必须走 default 解构。
import Tesseract from "tesseract.js";
const { createWorker } = Tesseract;
import type { Worker } from "tesseract.js";
import type { InvoiceDraft } from "../types";
import type { TextLine } from "./pdf";
import { draftFromTextLines } from "./pdf";

const WORKER_PATH = "/vendor/tesseract/worker.min.js";
const CORE_PATH = "/vendor/tesseract/core";
const LANG_PATH = "/vendor/tesseract/lang";

/** 扫描 PDF 最多 OCR 的页数（单页 2–5s，再多的收益骤减）。 */
const MAX_OCR_PAGES = 5;
/** 渲染目标：A4 票面约 200 DPI，长边像素上限防爆内存。 */
const RENDER_SCALE = 2.2;
const MAX_RENDER_EDGE_PX = 2600;
/** 低于该宽度的图片先放大再识别（小图汉字召回率断崖下跌）。 */
const MIN_OCR_WIDTH_PX = 1400;
const TARGET_OCR_WIDTH_PX = 1800;
/** 坐标归一目标宽度：把任意像素坐标折算到 PDF 用户单位（A4 宽 595pt），与 pdf.ts 容差常量同口径。 */
const VIRTUAL_PAGE_WIDTH = 595;

export class OcrUnavailableError extends Error {}

let workerPromise: Promise<Worker> | null = null;

function getOcrWorker(): Promise<Worker> {
  if (!workerPromise) {
    workerPromise = createWorker("chi_sim", 1, {
      workerPath: WORKER_PATH,
      corePath: CORE_PATH,
      langPath: LANG_PATH,
      gzip: true,
    }).catch((err: unknown) => {
      workerPromise = null;
      throw new OcrUnavailableError(
        `OCR 模型加载失败：${err instanceof Error ? err.message : String(err)}`,
      );
    });
  }
  return workerPromise;
}

// ─── 坐标折算 ────────────────────────────────────────────────────────────

/** tesseract 行（bbox 像素、y 向下）→ TextLine（PDF 用户单位、y 向上）。 */
function toTextLines(
  blocks: Awaited<ReturnType<Worker["recognize"]>>["data"]["blocks"],
  pageNo: number,
  widthPx: number,
  heightPx: number,
): TextLine[] {
  const lines: TextLine[] = [];
  const f = VIRTUAL_PAGE_WIDTH / widthPx;
  for (const block of blocks ?? []) {
    for (const para of block.paragraphs) {
      for (const line of para.lines) {
        const pieces = line.words
          .map((w) => ({
            str: (w.text ?? "").trim(),
            center: ((w.bbox.x0 + w.bbox.x1) / 2) * f,
            x0: w.bbox.x0 * f,
          }))
          .filter((p) => p.str !== "");
        if (pieces.length === 0) continue;
        lines.push({
          page: pageNo,
          y: (heightPx - line.bbox.y1) * f,
          text: pieces.map((p) => p.str).join(" "),
          pieces,
        });
      }
    }
  }
  return lines;
}

// ─── 入口 ────────────────────────────────────────────────────────────────

/**
 * pdf.js 的 render 由 ContinueTask + requestAnimationFrame 驱动：页面切到后台
 * （visibilityState=hidden）时 rAF 被浏览器冻结，render promise 永不 resolve，
 * 整条扫描识别链会无声挂死。渲染窗口内用 setTimeout 垫片替换 rAF。
 */
async function renderPage(page: any, ctx: CanvasRenderingContext2D, viewport: any): Promise<void> {
  const raf = window.requestAnimationFrame;
  const caf = window.cancelAnimationFrame;
  const shim = document.visibilityState === "hidden";
  if (shim) {
    window.requestAnimationFrame = ((cb: FrameRequestCallback) =>
      setTimeout(() => cb(performance.now()), 16)) as typeof window.requestAnimationFrame;
    window.cancelAnimationFrame = ((id: number) => clearTimeout(id)) as typeof window.cancelAnimationFrame;
  }
  try {
    // intent:"print" 让 pdf.js 用微任务而非 rAF 驱动渲染（hidden 页 rAF 冻结时永不 resolve）。
    await page.render({ canvasContext: ctx, viewport, intent: "print" }).promise;
  } finally {
    if (shim) {
      window.requestAnimationFrame = raf;
      window.cancelAnimationFrame = caf;
    }
  }
}

/** 扫描版 PDF：逐页渲染到离屏画布 OCR，返回每页文本行。 */
export async function ocrPdfPages(
  doc: { getPage(n: number): Promise<any> },
  pageCount: number,
): Promise<TextLine[][]> {
  const worker = await getOcrWorker();
  const pages = Math.min(pageCount, MAX_OCR_PAGES);
  const out: TextLine[][] = [];
  for (let i = 1; i <= pages; i++) {
    const page = await doc.getPage(i);
    const base = page.getViewport({ scale: 1 });
    const scale = Math.min(RENDER_SCALE, MAX_RENDER_EDGE_PX / Math.max(base.width, base.height));
    const viewport = page.getViewport({ scale });
    const canvas = document.createElement("canvas");
    canvas.width = Math.ceil(viewport.width);
    canvas.height = Math.ceil(viewport.height);
    const ctx = canvas.getContext("2d", { willReadFrequently: true });
    if (!ctx) throw new OcrUnavailableError("无法创建画布，设备可能不支持图像识别");
    await renderPage(page, ctx, viewport);
    // 只要文本与分块坐标，砍掉 hocr/tsv 等序列化开销。
    const { data } = await worker.recognize(canvas, undefined, { text: true, blocks: true });
    out.push(toTextLines(data.blocks, i, canvas.width, canvas.height));
  }
  return out;
}

/** 图片文件（JPG/PNG）：必要时放大 → OCR → 草稿。 */
export async function parseImage(data: ArrayBuffer, sourceFile: string): Promise<InvoiceDraft> {
  const draft = createImageDraft(sourceFile);
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(new Blob([data]));
  } catch (err) {
    draft.issues.push({
      code: "SCAN_DETECTED",
      message: `图片无法解码：${err instanceof Error ? err.message : String(err)}，请手工录入`,
    });
    return draft;
  }
  const scale = bitmap.width < MIN_OCR_WIDTH_PX ? TARGET_OCR_WIDTH_PX / bitmap.width : 1;
  const w = Math.min(Math.ceil(bitmap.width * scale), MAX_RENDER_EDGE_PX);
  const h = Math.ceil(bitmap.height * (w / bitmap.width));

  let canvas: HTMLCanvasElement | OffscreenCanvas;
  if (typeof OffscreenCanvas !== "undefined") {
    canvas = new OffscreenCanvas(w, h);
  } else {
    const c = document.createElement("canvas");
    c.width = w;
    c.height = h;
    canvas = c;
  }
  const ctx = canvas.getContext("2d") as CanvasRenderingContext2D | null;
  if (!ctx) {
    draft.issues.push({ code: "SCAN_DETECTED", message: "无法创建画布，请手工录入" });
    bitmap.close();
    return draft;
  }
  ctx.drawImage(bitmap, 0, 0, w, h);
  bitmap.close();

  try {
    const worker = await getOcrWorker();
    const { data } = await worker.recognize(canvas as HTMLCanvasElement, undefined, { text: true, blocks: true });
    const lines = toTextLines(data.blocks, 1, w, h);
    if (lines.length === 0) {
      draft.issues.push({ code: "SCAN_DETECTED", message: "图片 OCR 未识别出任何文字，请手工录入" });
      return draft;
    }
    draft.recognizedBy = "ocr";
    return draftFromTextLines(draft, [lines]);
  } catch (err) {
    draft.issues.push({
      code: "SCAN_DETECTED",
      message: err instanceof OcrUnavailableError
        ? `${err.message}，图片识别不可用，请手工录入`
        : `图片识别失败：${err instanceof Error ? err.message : String(err)}`,
    });
    return draft;
  }
}

/** 与 pdf.ts createDraft 同构的最小占位（避免为单个字段引入跨模块依赖）。 */
function createImageDraft(sourceFile: string): InvoiceDraft {
  return {
    clientId: `img-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`,
    format: "image",
    sourceFile,
    invoiceType: "",
    invoiceCode: null,
    invoiceNo: "",
    issueDate: "",
    inputDate: new Date().toISOString().slice(0, 10),
    buyer: { name: "", taxNo: null },
    seller: { name: "", taxNo: null },
    totals: { amount: "", taxAmount: "", withTax: "" },
    lines: [],
    issues: [],
    confirmations: new Set(),
    editedFields: new Set(),
    remark: null,
    bizType: null,
  };
}
