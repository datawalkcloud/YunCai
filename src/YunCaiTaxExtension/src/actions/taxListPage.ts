type Row = { form: string; periodStart: string; periodEnd: string; declaredOn: string };
type Res = { ok: true; documents: { parent: string[]; details: string[][] }[] } | { ok: true; rows: Row[] } | { ok: false; error: string };

export async function readTaxListPage(origin: string, from: string, to: string, documentMode = false): Promise<Res> {
  const HEADS = documentMode
    ? ['序号', '原凭证号', '税款所属期起', '税款所属期止', '入（退）库日期', '实缴（退）金额']
    : ['序号', '财务报表种类', '报表所属期起', '报表所属期止', '录入日期'];
  const ISO = /^\d{4}-\d{2}-\d{2}$/;
  const bad = (error: string): Res => ({ ok: false, error });
  const sleep = (ms: number): Promise<void> => new Promise<void>((r) => setTimeout(r, ms));
  const vis = (e: Element): boolean => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
  const txt = (e: Element): string => (e.textContent || '').trim();
  const norm = (e: Element): string => txt(e).replace(/[\s　*＊:：]/g, '');
  const wait = async (fn: () => boolean, ms: number): Promise<boolean> => { const t = Date.now(); for (;;) { if (fn()) return true; if (Date.now() - t > ms) return false; await sleep(150); } };
  const isoReal = (v: string) => ISO.test(v) && Number.isFinite(Date.parse(v)) && new Date(v).toISOString().slice(0, 10) === v;
  const routeOk = () => location.origin === origin && (documentMode ? location.pathname === '/skzx/view/skzs/wszm' : location.pathname === '/szc/szzh/sbss/view/' &&
    location.hash.split('?')[0] === '#/zhcx/cwbbxxcx');
  const signedOut = (): boolean => /登录.{0,8}(超时|失效|已失效|过期)|请(重新)?登录|会话.{0,6}过期|未登录/.test(document.body.innerText || '');

  if (!isoReal(from) || !isoReal(to)) return bad('日期格式非法或不是真实存在的日期（如 2 月 30 日）');
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Shanghai' }).format(new Date());
  if (from > to || to > today) return bad('查询日期区间无效');
  if (!routeOk()) return bad('当前页面与所选税局查询不符');
  if (signedOut()) return bad('登录已失效，请重新登录后再试');

  // ---------- 查询条件表单（标签可能带星号或嵌套） ----------
  const inputFor = (label: string): HTMLInputElement[] => {
    const found: HTMLInputElement[] = [];
    const els = Array.from(document.querySelectorAll<HTMLElement>('label, span, div')).filter((e) => vis(e) && norm(e) === label);
    for (const l of els) {
      let n: HTMLElement | null = l;
      for (let d = 0; d < 5 && n; d += 1) {
        const ins = Array.from(n.querySelectorAll<HTMLInputElement>('input')).filter((i) => vis(i) && (documentMode || !i.readOnly) && !i.disabled);
        if (ins.length === 1) { found.push(ins[0]); break; }
        if (ins.length > 1) break;
        n = n.parentElement;
      }
    }
    return Array.from(new Set(found));
  };
  const startLabel = documentMode ? '税款所属期起' : '录入日期起';
  const endLabel = documentMode ? '税款所属期止' : '录入日期止';
  if (documentMode) {
    const tabs = () => Array.from(document.querySelectorAll<HTMLElement>(
      '[role=tab],.t-tabs__nav-item,.el-tabs__item,.ant-tabs-tab,.t-tabs__nav-item-wrapper,span,div',
    )).filter((e) => vis(e) && /^(税收)?完税证明[（(]文书式[）)]$/.test(norm(e)));
    if (!await wait(() => tabs().length > 0, 8000)) return bad('未找到文书式完税证明页签。');
    const matches = tabs().filter((e) => !tabs().some((child) => child !== e && e.contains(child)));
    if (matches.length !== 1 || !routeOk() || signedOut()) return bad('无法确认文书式页签。');
    matches[0].click();
  }
  if (!await wait(() => inputFor(startLabel).length === 1 && inputFor(endLabel).length === 1, 9000))
    return bad('查询条件表单未就绪或日期输入框不唯一');
  const startEl = inputFor(startLabel)[0];
  const endEl = inputFor(endLabel)[0];
  const filtersOk = () => !documentMode || (inputFor('开具类型')[0]?.value === '明细' &&
    inputFor('缴退款时间起')[0]?.value === today.slice(0, 4) + '-01-01' &&
    inputFor('缴退款时间止')[0]?.value === today && inputFor('征收项目')[0]?.value === '');

  // 日期输入可能在失焦时回退，必须确认当前年月及当月日期。
  const panel = () => Array.from(document.querySelectorAll<HTMLElement>(
    '.el-picker-panel,.ant-picker-dropdown,.t-date-picker__panel,.t-date-picker__panel-container,.t-date-picker__popup,[class*=picker-panel],[class*=date-panel],[class*=datepicker],.layui-laydate',
  )).find((e) => vis(e) && e.querySelector('td'));
  let issue = '日期值回退';
  const setDay = async (el: HTMLInputElement, value: string) => {
    if (el.value === value) return true;
    if (!routeOk() || signedOut() || !el.isConnected) return false;
    el.focus();
    el.click();
    if (!el.readOnly) {
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(el, value);
      el.dispatchEvent(new Event('input', { bubbles: true }));
    }
    const [year, month, day] = value.split('-').map(Number);
    // 部分税局日历只接受年月下拉选择，单独派发 input 后会回退。
    if (await wait(() => !!panel(), 1200)) {
      await sleep(300);
      for (const [pattern, target] of [[/^\d{4}$/, year], [/^\d{1,2}月$/, month]] as const) {
        const picker = () => Array.from(panel()?.querySelectorAll('input') ?? [])
          .find((i) => vis(i) && pattern.test(i.value.replace(/\s/g, '')));
        const field = picker();
        if (!field || parseInt(field.value) === target) continue;
        field.click();
        const options = () => Array.from(document.querySelectorAll<HTMLElement>('li,[role=option]'))
          .filter((e) => vis(e) && pattern.test(norm(e)) && parseInt(norm(e)) === target &&
            !e.matches('[aria-disabled=true],.t-is-disabled,.is-disabled'));
        if (!await wait(() => options().length === 1, 2000)) { issue = '年月下拉项不唯一'; return false; }
        options()[0].click();
        if (!await wait(() => parseInt(picker()?.value ?? '') === target, 2000)) { issue = '年月切换未生效'; return false; }
        await sleep(300);
      }
    }
    const dayCell = () => {
      const popup = panel();
      if (!popup) return;
      const values = Array.from(popup.querySelectorAll('input')).filter(vis).map((i) => i.value.trim());
      const title = popup.innerText.replace(/\s+/g, '');
      if (!values.some((v) => parseInt(v) === year) && !title.includes(year + '年')) return;
      if (!values.some((v) => /^\d{1,2}\s*月$/.test(v) && parseInt(v) === month) &&
          !new RegExp('(^|[^0-9])0?' + month + '月').test(title)) return;
      const days = Array.from(popup.querySelectorAll('td')).filter((c) => vis(c) &&
        Number(txt(c)) === day && !/prev|next|last|disabled|outside|other-month|additional/i.test(c.className) &&
        !c.matches('[aria-disabled=true],.ant-picker-cell:not(.ant-picker-cell-in-view)'));
      return days.length === 1 ? days[0] : undefined;
    };
    if (await wait(() => !!dayCell(), 1800)) dayCell()?.click();
    else if (panel()) { issue = '未匹配当月日期'; return false; }
    else el.dispatchEvent(new Event('change', { bubbles: true }));
    await sleep(350);
    el.blur();
    return wait(() => el.value === value && !panel(), 1800);
  };
  if (startEl === endEl || !await setDay(startEl, from) || !await setDay(endEl, to))
    return bad('未能确认查询日期，' + issue + '。');
  const datesOk = () => filtersOk() && startEl.isConnected && endEl.isConnected && startEl.value === from && endEl.value === to;
  const headerOrder = (row: HTMLElement) => Array.from(row.children).map((cell) => norm(cell).replaceAll('(', '（').replaceAll(')', '）'));
  const headerTable = () => {
    const headers = Array.from(document.querySelectorAll<HTMLElement>('tr,[role=row]')).filter((r) =>
      vis(r) && HEADS.every((name) => headerOrder(r).includes(name)));
    if (headers.length !== 1) return;
    const header = headers[0];
    const grid = header.closest<HTMLElement>('.el-table,.ant-table,.t-table,.vxe-table,[role=grid]') ?? header.closest('table');
    return grid ? { grid, order: headerOrder(header) } : undefined;
  };
  const bodyRows = (grid: HTMLElement) => Array.from(grid.querySelectorAll<HTMLElement>('tbody tr,[role=row]'))
    .filter((r) => vis(r) && r.querySelector('td,[role=gridcell]'))
    .map((r) => Array.from(r.children).map(txt)).filter((cells) => cells.length >= HEADS.length);
  const totalOf = (t: HTMLElement): { n: number | null; msg: string } => {
    let scope = t;
    for (let d = 0; d < 8 && scope.parentElement; d += 1) {
      scope = scope.parentElement;
      if (/共\s*\d+\s*(?:条|项数据)/.test(scope.innerText || '')) break;
    }
    const ms = (scope.innerText || '').match(/共\s*\d+\s*(?:条|项数据)/g) || [];
    if (ms.length === 0) return { n: null, msg: '未找到「共 N 条」总数标识' };
    if (ms.length > 1) return { n: null, msg: '总数标识不唯一，无法核对' };
    return { n: Number(ms[0]?.replace(/\D/g, '')), msg: '' };
  };
  const stateOf = () => {
    const table = headerTable();
    return table ? JSON.stringify([bodyRows(table.grid), totalOf(table.grid).n]) : '';
  };
  const busy = () => Array.from(document.querySelectorAll('.el-loading-mask,.ant-spin-spinning,.t-loading,[aria-busy=true]')).some(vis);
  if (!await wait(() => !busy(), 4000)) return bad('税局页面仍在加载');
  const before = stateOf();
  await sleep(500);
  if (before !== stateOf() || busy() || !datesOk() || !routeOk() || signedOut()) return bad('查询前页面或日期发生变化');
  const buttons = Array.from(document.querySelectorAll<HTMLElement>('button,[role=button],a'))
    .filter((e) => vis(e) && norm(e) === '查询' && !e.matches(':disabled,[aria-disabled=true]'));
  if (buttons.length !== 1) return bad('未能确定唯一的查询按钮');
  let changed = false;
  const observer = new MutationObserver(() => { changed = stateOf() !== before; });
  observer.observe(document.body, { childList: true, characterData: true, subtree: true });
  try {
    buttons[0].click();
    if (!await wait(() => changed && !busy() && !!headerTable(), 15000)) return bad('未确认税局列表已刷新，已保留原数据。');
    const after = stateOf();
    await sleep(650);
    if (busy() || after === before || stateOf() !== after) return bad('税局列表尚未稳定。');
  } finally {
    observer.disconnect();
  }
  if (!datesOk() || !routeOk() || signedOut() || /查询失败|系统异常|请求超时/.test(document.body.innerText))
    return bad('税局查询未成功，请检查税局登录及日期。');
  const table = headerTable();
  if (!table) return bad('无法确认查询表头');
  const { grid: t, order } = table;
  const cell = (row: string[], name: string): string => row[order.indexOf(name)];
  const tr = totalOf(t);
  if (tr.n === null) return bad(tr.msg);
  const n = tr.n;
  if (documentMode) {
    const parents = Array.from(t.querySelectorAll<HTMLTableRowElement>('tbody tr')).filter((r) =>
      vis(r) && r.cells.length >= HEADS.length && !r.closest('td'));
    if (parents.length !== n) return bad('文书式凭证数与总数不符，请缩短所属期。');
    const documents = [];
    for (const row of parents) {
      const parent = HEADS.map((h) => row.cells[order.indexOf(h)]?.innerText.trim() ?? '');
      const detail = row.nextElementSibling?.querySelector('table');
      const columns = ['序号', '征收项目', '征收品目', ...HEADS.slice(2, 4), HEADS[5]];
      const head = detail?.querySelector<HTMLElement>('thead tr');
      if (!detail || !head || !vis(head)) return bad('无法确认文书式凭证明细，请在税局核对。');
      const names = headerOrder(head);
      if (!columns.every((name) => names.includes(name))) return bad('文书式明细列不完整。');
      const details = Array.from(detail.querySelectorAll<HTMLTableRowElement>(':scope > tbody > tr')).filter(vis)
        .map((r) => columns.map((h) => r.cells[names.indexOf(h)]?.innerText.trim() ?? ''));
      documents.push({ parent, details });
    }
    return { ok: true, documents };
  }
  const raw = bodyRows(t);
  if (raw.length !== n) return bad('结果行数与总数不符（当前页 ' + raw.length + ' 行 / 共 ' + n + ' 条），数据可能跨页或不完整');

  const rows: Row[] = [];
  for (let i = 0; i < raw.length; i += 1) {
    const r = raw[i];
    if (cell(r, '序号') !== String(i + 1)) return bad('序号不连续，预期 ' + (i + 1) + '，实际 ' + (cell(r, '序号') || '空'));
    const periodStart = cell(r, '报表所属期起');
    const periodEnd = cell(r, '报表所属期止');
    const declaredOn = cell(r, '录入日期');
    const form = cell(r, '财务报表种类');
    if (!/财务报表|财务会计报告/.test(form) || !isoReal(periodStart) || !isoReal(periodEnd) || !isoReal(declaredOn) ||
        periodStart > periodEnd || periodEnd > declaredOn || declaredOn < from || declaredOn > to)
      return bad('财务报表种类、所属期或录入日期不符合查询条件');
    rows.push({ form, periodStart, periodEnd, declaredOn });
  }
  return { ok: true, rows };
}
