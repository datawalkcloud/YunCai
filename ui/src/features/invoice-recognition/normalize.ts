/** 票号归一：trim → 全角转半角 → 去非字母数字 → 大写。 */
export function normalizeInvoiceNo(raw: string): string {
  const trimmed = raw.trim();
  let out = "";
  for (const ch of trimmed) {
    const c = fullWidthToAscii(ch);
    if (c !== null && /[A-Za-z0-9]/.test(c)) {
      out += c.toUpperCase();
    }
  }
  return out;
}

function fullWidthToAscii(ch: string): string | null {
  const code = ch.charCodeAt(0);
  // 全角数字 ０(FF10)–９(FF19)
  if (code >= 0xff10 && code <= 0xff19) return String.fromCharCode(0x30 + (code - 0xff10));
  // 全角大写字母 Ａ(FF21)–Ｚ(FF3A)
  if (code >= 0xff21 && code <= 0xff3a) return String.fromCharCode(0x41 + (code - 0xff21));
  // 全角小写字母 ａ(FF41)–ｚ(FF5A)
  if (code >= 0xff41 && code <= 0xff5a) return String.fromCharCode(0x41 + (code - 0xff41));
  // ASCII 可打印
  if (code >= 0x20 && code <= 0x7e) return ch;
  return null;
}

/** 安全解析十进制字符串为分为单位的整数，避免浮点。 */
export function parseAmountToCents(s: string): number | null {
  if (!s || typeof s !== "string") return null;
  const cleaned = s.replace(/[¥￥,，\s]/g, "");
  if (!/^-?\d+(\.\d{1,2})?$/.test(cleaned)) return null;
  const parts = cleaned.split(".");
  const intPart = parseInt(parts[0], 10);
  const decStr = (parts[1] ?? "").padEnd(2, "0").slice(0, 2);
  const decPart = parseInt(decStr, 10);
  const sign = intPart < 0 ? -1 : 1;
  return sign * (Math.abs(intPart) * 100 + decPart);
}

/** 十进制字符串标准化（去多余尾零，保留两位小数格式）。 */
export function normalizeDecimal(s: string): string {
  const cents = parseAmountToCents(s);
  if (cents === null) return s;
  const sign = cents < 0 ? "-" : "";
  const abs = Math.abs(cents);
  return `${sign}${Math.floor(abs / 100)}.${String(abs % 100).padStart(2, "0")}`;
}

/**
 * 税率归一的唯一入口（设计文档 §4 税率行）：输出百分数口径的十进制字符串。
 * - 带 %／％ 的值本身就是百分数口径：只去符号，禁止再换算（"0.5%" → "0.5"）。
 * - 不带符号且 0 < v < 1 的纯小数按小数口径移位（"0.13" → "13"，"0.005" → "0.5"）；
 *   移位用字符串操作，全程不走浮点乘法。
 * - "1" 按 1%（减征率常见）处理，不按小数口径放大为 100——票面不存在 100% 税率。
 * - 非数值（免税 / 不征税 / 星号）原样返回，由校验层标记 TAX_RATE_AMBIGUOUS，禁止自动映射为零税率。
 */
export function normalizeTaxRateToPercent(raw: string | null | undefined): string {
  if (!raw) return "";
  const hadPercent = /[％%]/.test(raw);
  const s = raw.replace(/[％%\s]/g, "");
  if (!/^-?\d+(\.\d+)?$/.test(s)) return raw.trim();
  if (hadPercent) return trimDecimalString(s);
  const n = Number(s);
  if (n > 0 && n < 1) return shiftDecimalRight(s, 2);
  return trimDecimalString(s);
}

/** 字符串小数点右移 n 位（"0.13" → "13"，"0.005" → "0.5"），全程不走浮点。 */
function shiftDecimalRight(s: string, places: number): string {
  const m = /^(-?)(\d+)(?:\.(\d+))?$/.exec(s);
  if (!m) return s;
  const [, sign, intPart, decPart = ""] = m;
  if (decPart.length >= places) {
    const newInt = intPart + decPart.slice(0, places);
    const newDec = decPart.slice(places).replace(/0+$/, "");
    const trimmed = newInt.replace(/^0+(?=\d)/, "");
    return sign + (newDec ? `${trimmed}.${newDec}` : trimmed);
  }
  const merged = (intPart + decPart + "0".repeat(places - decPart.length)).replace(/^0+(?=\d)/, "");
  return sign + merged;
}

/** 去掉整数前导零与小数尾零（"0.50" → "0.5"，"013" → "13"）。 */
function trimDecimalString(s: string): string {
  const m = /^(-?)(\d+)(?:\.(\d+))?$/.exec(s);
  if (!m) return s;
  const [, sign, intPart, decPart] = m;
  const int = intPart.replace(/^0+(?=\d)/, "");
  const dec = (decPart ?? "").replace(/0+$/, "");
  return sign + (dec ? `${int}.${dec}` : int);
}
