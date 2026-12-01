#!/usr/bin/env node
// 覆盖率报告与门禁：汇总 .coverage 下所有 coverage.cobertura.xml，按 docs/测试规范.md 的口径
// 把 EF 生成的 Migrations 剔出分母，输出总覆盖率、按模块明细与未覆盖行数 TOP 榜。
// 用法：node scripts/coverage-report.mjs [--gate 40] [--dir .coverage]
// CI 里覆盖率退化到 gate 以下即以退出码 1 让 job 变红。

import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';

function readArgs(argv) {
  const args = { gate: null, dir: '.coverage', top: 15 };
  for (let i = 0; i < argv.length; i++) {
    const key = argv[i];
    if (key === '--gate') args.gate = Number(argv[++i]);
    else if (key === '--dir') args.dir = argv[++i];
    else if (key === '--top') args.top = Number(argv[++i]);
    else if (key === '--help' || key === '-h') args.help = true;
  }
  return args;
}

const args = readArgs(process.argv.slice(2));
if (args.help) {
  console.log('用法：node scripts/coverage-report.mjs [--gate N] [--dir .coverage] [--top 15]');
  process.exit(0);
}

function collectFiles(dir) {
  const out = [];
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) out.push(...collectFiles(full));
    else if (entry === 'coverage.cobertura.xml') out.push(full);
  }
  return out;
}

const dir = resolve(process.cwd(), args.dir);
if (!existsSync(dir)) {
  console.error(`找不到覆盖率目录 ${args.dir}，先跑：`);
  console.error('  dotnet test src/YunCai.Tests/YunCai.Tests.csproj --collect:"XPlat Code Coverage" --settings coverlet.runsettings --results-directory .coverage');
  process.exit(1);
}

const files = collectFiles(dir);
if (files.length === 0) {
  console.error(`${args.dir} 下没有 coverage.cobertura.xml，覆盖率采集没跑成功。`);
  process.exit(1);
}

// coverlet 给的是绝对路径（Windows 带盘符），报告里统一显示成仓库内相对路径。
const rel = (file) => {
  const p = file.replace(/\\/g, '/');
  const idx = p.indexOf('/src/');
  return idx >= 0 ? p.slice(idx + 1) : p.replace(/^\//, '');
};

// 生成代码不算分母：迁移能不能建库由 CI 的「迁移脚本可执行性」job 保证。
const isExcluded = (file) => /(^|\/)Migrations\//.test(file);

// coverlet 的 filename 相对于 src/（也可能是绝对路径），先归一成仓库内显示路径再归类。
function moduleOf(file) {
  const p = rel(file);
  let m = p.match(/^YunCai\.TaxGateway\.Contracts\//);
  if (m) return 'TaxGateway.Contracts';
  m = p.match(/^YunCai\.TaxGateway\/([^/]+)\//);
  if (m) return `TaxGateway/${m[1]}`;
  if (/^YunCai\.TaxGateway\/[^/]+$/.test(p)) return 'TaxGateway (根)';
  m = p.match(/^YunCai\/Modules\/([^/]+)\//);
  if (m) return `Modules/${m[1]}`;
  m = p.match(/^YunCai\/Shared\/([^/]+)\//);
  if (m) return `Shared/${m[1]}`;
  if (/^YunCai\/[^/]+$/.test(p)) return 'YunCai (根)';
  m = p.match(/^YunCai\/([^/]+)\//);
  if (m) return m[1];
  return '其他';
}

const CLASS_OPEN = /<class\b([^>]*?)(\/?)>/g;
const LINE = /<line\b([^>]*?)\/?>/g;

function attr(blob, name) {
  const m = blob.match(new RegExp(`\\b${name}="([^"]*)"`));
  return m ? m[1] : '';
}

// 同一行在多个测试批次里各有一份记录，按命中次数取最大值合并。
const merged = new Map();
let skippedFiles = 0;
for (const xmlFile of files) {
  const xml = readFileSync(xmlFile, 'utf8');
  CLASS_OPEN.lastIndex = 0;
  let cls;
  while ((cls = CLASS_OPEN.exec(xml))) {
    const attrs = cls[1];
    const selfClosed = cls[2] === '/';
    let body = '';
    if (!selfClosed) {
      const end = xml.indexOf('</class>', CLASS_OPEN.lastIndex);
      body = xml.slice(CLASS_OPEN.lastIndex, end < 0 ? xml.length : end);
      if (end >= 0) CLASS_OPEN.lastIndex = end + '</class>'.length;
    }

    const rawPath = attr(attrs, 'filename').replace(/\\/g, '/');
    if (!rawPath) continue;
    // coverlet 输出的是绝对路径，统一成仓库相对路径，便于按模块归类。
    const file = rawPath.startsWith('/') ? rawPath : `/${rawPath}`;
    if (isExcluded(file)) continue;

    LINE.lastIndex = 0;
    let line;
    while ((line = LINE.exec(body))) {
      const number = Number(attr(line[1], 'number'));
      const hits = Number(attr(line[1], 'hits'));
      if (!Number.isFinite(number)) continue;
      const key = `${file}:${number}`;
      merged.set(key, Math.max(merged.get(key) ?? 0, hits));
    }
  }
  skippedFiles += isExcluded(xmlFile) ? 1 : 0;
}

const perFile = new Map();
for (const [key, hits] of merged) {
  const file = key.slice(0, key.lastIndexOf(':'));
  const stat = perFile.get(file) ?? { total: 0, covered: 0 };
  stat.total++;
  if (hits > 0) stat.covered++;
  perFile.set(file, stat);
}

let total = 0;
let covered = 0;
for (const stat of perFile.values()) {
  total += stat.total;
  covered += stat.covered;
}
if (total === 0) {
  console.error('覆盖率文件里没有可执行行，采集结果不可用。');
  process.exit(1);
}

const pct = (part, whole) => (whole === 0 ? 0 : (part / whole) * 100);
const overall = pct(covered, total);
const pad = (text, width) => String(text).padEnd(width);

console.log(`覆盖率报告（${files.length} 份采集结果合并，分母已剔除 Migrations 生成代码）`);
console.log(`总行覆盖：${overall.toFixed(2)}％ （${covered}/${total}）`);
if (skippedFiles) console.log(`（另有 ${skippedFiles} 份采集文件本身在 Migrations 路径下，整体跳过）`);

const byModule = new Map();
for (const [file, stat] of perFile) {
  const name = moduleOf(file);
  const acc = byModule.get(name) ?? { total: 0, covered: 0 };
  acc.total += stat.total;
  acc.covered += stat.covered;
  byModule.set(name, acc);
}

console.log('\n按模块：');
console.log(pad('模块', 34) + pad('覆盖率', 10) + '覆盖/总行');
for (const [name, stat] of [...byModule].sort((a, b) => pct(b[1].covered, b[1].total) - pct(a[1].covered, a[1].total))) {
  console.log(pad(name, 34) + pad(`${pct(stat.covered, stat.total).toFixed(2)}%`, 10) + `${stat.covered}/${stat.total}`);
}

const gaps = [...perFile]
  .map(([file, stat]) => ({ file, missed: stat.total - stat.covered, stat }))
  .filter((row) => row.missed > 0)
  .sort((a, b) => b.missed - a.missed)
  .slice(0, args.top);

console.log(`\n未覆盖行数 TOP ${gaps.length}：`);
for (const row of gaps) {
  console.log(`${pad(row.missed, 6)}${rel(row.file)} （${pct(row.stat.covered, row.stat.total).toFixed(1)}%）`);
}

if (Number.isFinite(args.gate)) {
  if (overall < args.gate) {
    console.error(`\n覆盖率 ${overall.toFixed(2)}％ 低于门禁 ${args.gate}％：补测试或说明为什么这批代码不该有断言。`);
    process.exit(1);
  }
  console.log(`\n门禁 ${args.gate}％：通过。`);
}
