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
