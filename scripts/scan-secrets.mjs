#!/usr/bin/env node
// 敏感信息扫描器（防回归）。
// 目的：阻止两类泄露再次进入版本库——
//   1) 通用凭据格式：云厂商 AK/SK、GitHub/Slack token、私钥、钉钉/企微 webhook、带真实口令的连接串；
//   2) 本仓库历史上误提交过的具体敏感值（生产 IP / 生产库名 / 运维会话名 / 真人姓名 / 厂商公司名）。
// 纯 Node、无第三方依赖、离线确定。命中即以非 0 退出并打印 文件:行号:片段。
//
// 用法：
//   node scripts/scan-secrets.mjs            # 扫描全部 git 跟踪文件
//   node scripts/scan-secrets.mjs --staged    # 只扫描 git 暂存区（pre-commit 用）
//   node scripts/scan-secrets.mjs --all       # 含未跟踪文件（本地自查）
// 安装提交钩子：git config core.hooksPath .githooks

import { execFileSync } from 'node:child_process';
import { readFileSync, existsSync } from 'node:fs';
import { relative, resolve } from 'node:path';

// ---- 通用凭据特征（正则） ----
const PATTERNS = [
  { id: 'aliyun-ak', re: /\bLTAI[A-Za-z0-9]{12,30}\b/ },
  { id: 'aws-akid', re: /\bAKIA[0-9A-Z]{16}\b/ },
  { id: 'github-token', re: /\bgh[pousr]_[A-Za-z0-9]{36,}\b|\bgithub_pat_[A-Za-z0-9_]{40,}\b/ },
  { id: 'slack-token', re: /\bxox[baprs]-[A-Za-z0-9-]{10,}\b/ },
  { id: 'private-key', re: /-----BEGIN (?:RSA |EC |OPENSSH |DSA |PGP )?PRIVATE KEY-----/ },
  { id: 'dingtalk-webhook', re: /oapi\.dingtalk\.com\/robot\/send\?access_token=[0-9a-fA-F]{16,}/ },
  { id: 'wecom-webhook', re: /qyapi\.weixin\.qq\.com\/cgi-bin\/webhook\/send\?key=[0-9a-fA-F-]{16,}/ },
  { id: 'openai-key', re: /\bsk-[A-Za-z0-9]{24,}\b/ },
  // 连接串里的明文口令：必须与 Host/Server/Data Source 同行，避免把 `password = 变量` 之类的代码误判。
  { id: 'conn-password', re: /(?:Password|Pwd)\s*=\s*([^\s;&"',]{6,})/i, secretValue: true, requires: /(?:Host|Server|Data Source)\s*=/i },
  // 数据源 URL 内嵌口令：scheme://user:pass@host
  { id: 'url-cred', re: /[a-z][a-z0-9+.-]*:\/\/[^\/@\s"']*?:([^\/@\s"']{6,})@/i, secretValue: true },
];

// ---- 本仓库历史泄露过的具体值（禁止再出现）----
// 真人姓名/公司/生产拓扑属隐私与基础设施信息，明文写在测试夹具或文档里都会泄露。
const FORBIDDEN_LITERALS = [
  '101.37.166.120',
  'yuncai_pro',
  '数从-阿里云',
  '韩柯钦',
  '杭州数从',
  '数从科技',
];

// 命中这些路径模式则整体跳过（生成物 / 依赖 / 构建产物 / 本扫描器自身）。
const SKIP_PATH = [
  /(^|\/)node_modules\//, /(^|\/)bin\//, /(^|\/)obj\//, /(^|\/)dist(-[^/]*)?\//,
  /(^|\/)binVerify/, /(^|\/)logs?\//, /(^|\/)\.coverage\//, /(^|\/)posters\//,
  /(^|\/)\.workbuddy\//, /(^|\/)\.scratch/, /(^|\/)\.playwright-cli\//,
  /(^|\/)\.qoder-input-/,
  /package-lock\.json$/, /yarn\.lock$/, /pnpm-lock\.yaml$/,
  /apis-gen\//, // 生成的 API 客户端，量大且非机密
  /scan-secrets\.mjs$/, // 扫描器自身含禁止字面量
  /\.min\.(js|css)$/,
];

// 连接串口令里允许出现的“占位 / 一次性”值（CI/本地，非真实机密）。
const PLACEHOLDER_VALUES = /^(?:yuncai|test|postgres|root|changeme|example|placeholder|your[_-].*|ci-only.*|<.*>|\$\{.*\}|\$\([^\s]+\)|你的.*|请.*|请填.*)$/i;

// 允许出现 token/password 等“词”但值为占位的行（示例配置、注释）。
function isSkippablePath(rel) {
  const p = rel.replace(/\\/g, '/');
  return SKIP_PATH.some((r) => r.test(p));
}

function listFiles(mode) {
  // git -c core.quotepath=false → 中文路径不转义，便于与 SKIP_PATH 匹配。
  const git = (args) =>
    execFileSync('git', ['-c', 'core.quotepath=false', ...args], {
      encoding: 'utf8',
      maxBuffer: 256 * 1024 * 1024,
    });
  let raw;
  if (mode === 'staged') raw = git(['diff', '--cached', '--name-only', '--diff-filter=ACM']);
  else if (mode === 'all') raw = git(['ls-files', '--cached', '--others', '--exclude-standard']);
  else raw = git(['ls-files']);
  return raw.split(/\r?\n/).map((s) => s.trim()).filter(Boolean);
}

function findRepoRoot() {
  return execFileSync('git', ['rev-parse', '--show-toplevel'], { encoding: 'utf8' }).trim();
}

function redact(line, col) {
  // 只展示命中附近片段，避免把整行密钥原样打到 CI 日志里造成二次泄露。
  const start = Math.max(0, col - 8);
  const head = line.slice(start, col);
  return head + '***';
}

function main() {
  const modeArg = process.argv.slice(2).find((a) => a === '--staged' || a === '--all');
  const mode = modeArg ? modeArg.slice(2) : 'tracked';
  const root = findRepoRoot();
  const files = listFiles(mode);

  const findings = [];
  let scanned = 0;

  for (const rel of files) {
    if (isSkippablePath(rel)) continue;
    const abs = resolve(root, rel);
    if (!existsSync(abs)) continue; // 已删除但仍在 ls-files / 暂存
    let text;
    try {
      text = readFileSync(abs, 'utf8');
    } catch {
      continue; // 二进制或读不动
    }
    scanned++;
    if (text.includes('\u0000')) continue; // 二进制

    const lines = text.split(/\r?\n/);
    for (let i = 0; i < lines.length; i++) {
      const line = lines[i];

      for (const { id, re, secretValue, requires } of PATTERNS) {
        if (requires && !requires.test(line)) continue;
        const m = re.exec(line);
        if (!m) continue;
        if (secretValue) {
          const val = m[1];
          if (!val || PLACEHOLDER_VALUES.test(val)) continue; // 占位 / env 插值不算泄露
        }
        findings.push({ file: rel, line: i + 1, id, snippet: redact(line, m.index) });
      }

      for (const lit of FORBIDDEN_LITERALS) {
        const col = line.indexOf(lit);
        if (col >= 0) findings.push({ file: rel, line: i + 1, id: 'forbidden', snippet: redact(line, col) });
      }
    }
  }

  if (findings.length === 0) {
    console.log(`✓ 敏感信息扫描通过（检查 ${scanned} 个文件，模式：${mode}）`);
    return 0;
  }

  console.error(`\n✗ 发现 ${findings.length} 处疑似敏感信息（请清除后重试）：\n`);
  const byFile = new Map();
  for (const f of findings) {
    if (!byFile.has(f.file)) byFile.set(f.file, []);
    byFile.get(f.file).push(f);
  }
  for (const [file, list] of byFile) {
    console.error(`  ${file}`);
    for (const f of list) console.error(`    :${f.line}  [${f.id}]  ${f.snippet}`);
  }
  console.error(
    '\n提示：密钥请用环境变量 / K8s Secret / .env（已 gitignore）注入，' +
      '生产 IP/库名/会话名移入内部部署文档，测试夹具用明显假名与明显假号段。\n'
  );
  return 1;
}

process.exit(main());
