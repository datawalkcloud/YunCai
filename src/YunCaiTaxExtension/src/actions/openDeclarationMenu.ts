// 通过 Chrome executeScript 注入到已登录的浙江电子税务局后台标签页（https://etax.zhejiang.chinatax.gov.cn:8443/loginb/），
// 沿现有公开导航依次点击：我要查询 → 一户式查询 → 申报信息查询。
// 仅执行导航点击，不碰申报/缴款/身份验证等控件，不填表，不读取凭证或用户数据。
// 完全自包含：所有常量与辅助函数均在函数体内，不依赖外部模块；总计最多等待 8 秒。
export type DeclarationNavigation = 'opened' | 'unavailable' | 'not-portal' | { url: string }

export function openDeclarationMenu(): Promise<DeclarationNavigation> {
  const PORTAL_ORIGIN = 'https://etax.zhejiang.chinatax.gov.cn:8443';
  const TOTAL_BUDGET_MS = 8000;
  const LEVEL1 = '我要查询';
  const LEVEL2 = '一户式查询';
  const LEVEL3 = '申报信息查询';
  const POLL_MS = 100;
  const deadline = Date.now() + TOTAL_BUDGET_MS;

  const sleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms));
  const onPortal = () => location.origin === PORTAL_ORIGIN && location.pathname === '/loginb/';

  // 可见性：忽略隐藏、零尺寸、aria-hidden 元素
  const isVisible = (el: Element): boolean => {
    if (el.closest('[hidden], [aria-hidden="true"]')) return false;
    const rect = el.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return false;
    const cs = getComputedStyle(el);
    return cs.display !== 'none' && cs.visibility !== 'hidden';
  };

  // 精确文本比对（trim 后全等）。无障碍树中三项均以 text 暴露，故兼容 span/div/li 及交互元素。
  // 同文案多元素时：先剔除包含匹配后代的父节点只留最深层，再优先真实按钮/链接/role=menuitem/tab。
  const findVisibleExact = (text: string): HTMLElement | null => {
    const all = Array.from(
      document.querySelectorAll<HTMLElement>(
        'span, div, li, a, button, [role="menuitem"], [role="tab"]'
      )
    ).filter((el) => isVisible(el) && (el.textContent ?? '').trim() === text);
    const leaves = all.filter((el) => !all.some((o) => o !== el && el.contains(o)));
    const controls = [...new Set(leaves.map((el) =>
      el.closest<HTMLElement>('a,button,[role="menuitem"],[role="tab"]') ?? el))];
    const rank = (el: Element): number => {
      const role = el.getAttribute('role');
      const tag = el.tagName;
      if (tag === 'A' || tag === 'BUTTON' || role === 'menuitem' || role === 'tab') return 0;
      if (el.closest('nav,[role="navigation"],[role="menu"],ul')) return 1;
      return 2;
    };
    controls.sort((a, b) => rank(a) - rank(b));
    const first = controls[0];
    return first && (!controls[1] || rank(first) < rank(controls[1])) ? first : null;
  };

  // 在剩余总预算内轮询等待目标可见；超时返回 null
  const waitForVisible = async (text: string, until = deadline): Promise<HTMLElement | null> => {
    for (;;) {
      if (!onPortal()) return null;
      const el = findVisibleExact(text);
      if (el) return el;
      if (Date.now() >= until) return null;
      await sleep(POLL_MS);
    }
  };

  // 模拟鼠标进入（普通 DOM 事件），触发官方菜单的 hover 展开；enter 类事件不冒泡
  const hover = (el: HTMLElement): void => {
    const opts: MouseEventInit = { bubbles: true, cancelable: true, view: window };
    const noBubble: MouseEventInit = { bubbles: false, cancelable: true, view: window };
    el.dispatchEvent(new PointerEvent('pointerover', opts));
    el.dispatchEvent(new MouseEvent('mouseover', opts));
    // 菜单监听器可能绑定在文字外层，但 enter 事件不会冒泡。
    for (const item of [el, el.parentElement, el.closest('li,[role="menuitem"]')]) {
      if (!item) continue;
      item.dispatchEvent(new PointerEvent('pointerenter', noBubble));
      item.dispatchEvent(new MouseEvent('mouseenter', noBubble));
    }
    el.dispatchEvent(new MouseEvent('mousemove', opts));
  };

  // 仅一次正常 click，不构造弹窗逻辑；若页面触发 popup，由后台其他模块接管
  const clickOnce = (el: HTMLElement): void => {
    el.click();
  };

  // 展开某一层：若下一层已可见则视为已展开，不重复点击以避免折叠；先 hover，不成再单次 click 兜底
  const expandLevel = async (
    trigger: HTMLElement,
    nextText: string
  ): Promise<HTMLElement | null> => {
    const already = findVisibleExact(nextText);
    if (already) return already; // 已展开，跳过点击
    hover(trigger);
    let next = await waitForVisible(nextText, Math.min(deadline, Date.now() + 650));
    if (!next && onPortal() && Date.now() < deadline) {
      clickOnce(trigger);
      next = await waitForVisible(nextText);
    }
    return next;
  };

  const main = async (): Promise<DeclarationNavigation> => {
    // 起点校验：必须仍在官方 origin
    if (!onPortal()) return 'not-portal';

    let level3 = findVisibleExact(LEVEL3);
    if (!level3) {
      let level2 = findVisibleExact(LEVEL2);
      if (!level2) {
        const level1 = await waitForVisible(LEVEL1);
        if (!level1) return 'unavailable';
        level2 = await expandLevel(level1, LEVEL2);
      }
      if (!level2 || !onPortal()) return 'unavailable';
      level3 = await expandLevel(level2, LEVEL3);
    }
    if (!level3) return 'unavailable';
    if (!onPortal()) return 'not-portal';

    const anchor = level3.closest<HTMLAnchorElement>('a[href]');
    if (anchor) {
      const url = new URL(anchor.href);
      if (url.origin === PORTAL_ORIGIN && url.pathname.startsWith('/szzh/')) return { url: url.href };
    }
    // 菜单由前端事件导航时，只点一次准确匹配的业务入口。
    clickOnce(level3);
    return 'opened';
  };

  return main();
}
