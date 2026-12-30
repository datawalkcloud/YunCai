/**
 * 商店文案与素材配置。
 *
 * 为什么要按商店分开：
 * 两个商店对同一个 manifest 字段的要求是冲突的，不是风格差异：
 *  - Chrome 网上应用商店：manifest 的 description **上限 132 字符**，超出直接拒收；
 *  - Edge 加载项商店：listing 的「说明」字段**下限 250 字符**，且该字段**只读**、
 *    直接取自 manifest 的 description（改文案必须重新打包重新上传）。
 * 因此同一个 zip 不可能同时过两家，必须按商店出两个包。
 *
 * 另一处差异：Edge 按 manifest 声明的语言识别 listing。若包里没有 _locales，
 * Edge 会把默认语言当成 English (United States)，并**强制要求**提供英文 listing。
 * 所以两个包都声明 default_locale = zh_CN，listing 只维护中文一套。
 *
 * 另外 Edge 的「简短说明」取自 manifest 的 short_description（Chrome 不认这个键，
 * 所以只写进 Edge 包，避免 Chrome 侧出现「未识别清单键」警告）。
 */

/**
 * Edge 加载项商店后台要逐栏填的内容。
 *
 * 这份结构化数据有两个用途：
 *  1. **机器可读**：用脚本驱动 Partner Center 后台填表时直接读这里，不必从 markdown 抠文案；
 *  2. **对照检查**：store/上架清单.md 是给人看的，本对象是给脚本看的，
 *     两边内容必须一致，改文案时两边一起改（gen_listing.mjs 会生成 JSON 快照）。
 *
 * 字段名与 Partner Center 后台栏目对应，填表脚本按这个结构定位控件。
 */
const EDGE_LISTING = {
  /** 后台「Microsoft Store 一览」里要填的语言，只维护中文一套。 */
  locale: 'zh_CN',

  // ---- 可用性 ----
  /** 可见性：Edge 只有 Public / Hidden 两项，Hidden = 不进搜索、只靠列表 URL 分发。 */
  visibility: 'Hidden',
  /** 市场（ISO 3166 国家代码）。默认是「所有市场」，这里显式限定首发区域。 */
  markets: ['CN', 'SG'],

  // ---- 属性 ----
  category: 'Productivity',
  website: 'https://yuncai.datawalk.cn',
  supportContact: 'https://yuncai.datawalk.cn',
  adultContent: false,

  // ---- 隐私 ----
  privacyPolicyUrl: 'https://yuncai.datawalk.cn/privacy',
  /** 「单一用途说明」——必须窄而明确，避免写成「提升办公效率」这类空话。 */
  singlePurpose:
    '在用户主动发起的操作中读取已登录电子税务局的申报数据或杭州银行实时明细，用于用户自己的云财财务账套。',
  /**
   * 「权限理由」——后台按 manifest 声明的权限逐条列出，一个都不能留空。
   *
   * ⚠️ 实测：后台给 scripting / tabs / storage 各一栏，但**主机权限只有一栏**
   * （两条主机权限要合并写进同一个框）。
   *
   * key 用脚本内的标识（不是 manifest 原文），填表脚本据此匹配后台控件。
   */
  permissionJustifications: {
    scripting:
      '用于在用户已打开的电子税务局或杭州银行明细查询页内注入读取脚本，读取已渲染的申报数据或银行流水。' +
      '银行取数仅在用户主动点击银企互联时执行，只读日期查询结果，不接触登录凭据或付款功能。',
    tabs:
      '用于查找用户已打开的电子税务局或杭州银行标签页并向其派发读取任务，以及在弹窗中显示已打开的税局页面数量。' +
      '不读取其他标签页的内容。',
    storage:
      '用于保存扩展的界面偏好（明暗主题）与后端地址配置，以及本次取数任务的短期会话令牌。' +
      '用户登录凭证不写入存储。',
    'host:chinatax':
      '仅用于在电子税务局页面内注入读取脚本与接收页面数据。',
    'host:bank': '仅用于用户主动发起的杭州银行实时明细查询，读取银行账号、交易日期、流水号、摘要和收支金额，回传云财供确认登记。',
    'host:yuncai':
      '用于扩展与云财后端通信（换取一次性票据、领取任务、回传取数结果），' +
      '以及允许云财网页唤醒扩展发起取数。',
  },
  /**
   * 「主机权限理由」——后台只有这一栏，把两条主机权限合并写进去。
   * 注意别只写一条：两条都得交代，否则审阅者无法判断第二条主机权限是否必要。
   */
  hostPermissionJustification:
    '扩展申请的取数和通信主机权限：\n' +
    '1) https://*.chinatax.gov.cn/* —— 仅用于在电子税务局页面内注入读取脚本与接收页面数据。\n' +
    '2) https://yuncai.datawalk.cn/* —— 用于扩展与云财后端通信（换取一次性票据、领取任务、回传取数结果），' +
    '以及允许云财网页唤醒扩展发起取数。\n' +
    '3) https://ebank.hzbank.com.cn/* —— 仅在用户主动发起银企互联时查询实时明细，用户确认后登记日记账；不读取登录凭据，不执行支付。',
  /** 「你是否正在使用远程代码？」——清单 V3 不允许，选否。 */
  remoteCode: false,
  /**
   * 「你计划现在或将来从用户收集哪些用户数据？」——如实勾选，漏报与误报同样会被处理。
   *
   * 类型名按 Edge 后台的实际选项写（实测），不是 Chrome 那套：
   * 个人身份信息 / 健康信息 / 财务和付款信息 / 身份验证信息 / 个人通信 / 位置 /
   * Web 历史记录 / 用户活动 / 网站内容。
   *
   * 勾选结论：
   *  - 财务和付款信息 ✔ —— 读取并回传申报数据（税种、金额、申报记录）
   *  - 网站内容 ✔ —— 扩展的职责就是读取电子税务局页面上已渲染的文本内容
   *  - Web 历史记录 ✘ —— 不记录用户访问过哪些页面、页面标题或访问时间
   */
  dataDisclosures: [
    { type: '个人身份信息', collected: false, note: '不采集姓名、身份证号等' },
    { type: '健康信息', collected: false, note: '' },
    { type: '财务和付款信息', collected: true, note: '读取并回传申报数据或银行账号、银行交易流水等财务数据，用于用户自己的账套' },
    { type: '身份验证信息', collected: false, note: '登录凭证仅在内存中用于换票据，不存储、不上传' },
    { type: '个人通信', collected: false, note: '' },
    { type: '位置', collected: false, note: '' },
    { type: 'Web 历史记录', collected: false, note: '不记录用户访问过的页面列表、页面标题或访问时间' },
    { type: '用户活动', collected: false, note: '不记录点击、键盘、滚动等交互行为' },
    { type: '网站内容', collected: true, note: '读取用户主动打开的电子税务局申报查询页面或杭州银行实时明细查询页面已渲染的文本内容' },
  ],

  // ---- Microsoft Store 一览 ----
  /** 搜索词：最多 7 个、单个 ≤30 字符、合计 ≤21 字。 */
  searchTerms: ['云财', '报税', '电子税务局', '申报数据', '财务', '取数', '会计'],

  // ---- 素材（相对仓库根目录）----
  assets: {
    badge: 'src/YunCaiTaxExtension/store/logo-300x300.png',
    promoTile: 'src/YunCaiTaxExtension/store/promo-440x280.png',
    marquee: 'src/YunCaiTaxExtension/store/marquee-1400x560.png',
    screenshots: ['src/YunCaiTaxExtension/store/screenshot-1280x800.png'],
  },

  /**
   * 「认证说明」——给微软认证测试人员看的，上限 2000 字符。
   * ⚠️ 四个测试账号是占位符，提交前必须人工替换，否则大概率因「无法测试」被退回。
   */
  certificationNotes:
    '您好，这是一款用于把电子税务局申报数据回传到云财财务系统的辅助扩展。\n\n' +
    '【扩展做什么】\n' +
    '在用户已经打开并登录的电子税务局页面内读取该页面已渲染的申报数据，并回传到用户自己的云财账套。' +
    '扩展不会自动打开税局页面，也不会在后台抓取。\n\n' +
    '【如何测试】\n' +
    '1. 访问 https://yuncai.datawalk.cn ，用下方「测试站点账号」注册或登录，进入任意账套。\n' +
    '2. 在浏览器工具栏上固定「云财报税助手」图标，点击图标，弹窗会显示与云财后端的连接状态。\n' +
    '3. 取数需要用户在云财网页内点击「浏览器取数」按钮发起，该按钮会向扩展派发取数任务。\n' +
    '4. 取数目标是电子税务局页面，需要用下方「测试税局账号」登录电子税务局并进入申报查询页。\n' +
    '5. 弹窗中的「最近的取数」会显示回传结果（申报记录、税费种、缴款信息）。\n\n' +
    '【测试账号】\n' +
    '测试站点账号：<<待填：云财站点测试用户名>>\n' +
    '测试站点密码：<<待填：云财站点测试密码>>\n' +
    '测试税局账号：<<待填：电子税务局测试用户名>>\n' +
    '测试税局密码：<<待填：电子税务局测试密码>>\n\n' +
    '【说明】\n' +
    '- 扩展只在用户主动发起取数时才注入脚本，只作用于 *.chinatax.gov.cn 域名。\n' +
    '- 扩展不采集姓名、身份证号等身份信息；登录凭证仅在内存中用于换取一次性票据，用完即弃。\n' +
    '- 如需查看网络请求，扩展与后端通信地址为 https://yuncai.datawalk.cn/api 。\n' +
    '- 本次提交为 1.0.0 首个版本。',
}

/** 两个商店共用的品牌信息。 */
const BRAND = {
  /** 扩展名称，解析后 ≤75 字符。 */
  name: '云财报税助手',
  /** 工具栏按钮悬停提示。 */
  title: '云财报税助手',
  /** 扩展内声明的语言（Chrome 与 Edge 的 _locales 目录名都用这个写法）。 */
  locale: 'zh_CN',
}

/** 一行短说明：Edge 的「简短说明」以及 Chrome 侧 manifest description。 */
const SHORT_DESCRIPTION = '读取电子税务局申报数据及杭州银行实时明细，回传云财财务系统，银行流水确认后登记。'

/**
 * Edge 版的长说明。
 *
 * ⚠️ 这里有一个**实测**得出的、文档没写清楚的限制：
 * Edge 的**包校验**（上传 zip 那一步）对「区域设置解析后的 Description」要求 **≤190 字符**，
 * 超了直接拒收：
 *   「区域设置 zh_CN 中字段 Description 的转换过长……超出了 190 字符的最大大小限制。」
 * 而 Edge 后台「Microsoft Store 一览」的「说明」字段又要求 **250–10000 字符**。
 * 两者若都必须来自 manifest 的 description，就自相矛盾——所以后台那个「说明」框
 * 实际上是**可编辑**的（文档说「只读」不准确），长文应当填在那里，而不是塞进 manifest。
 *
 * 因此拆成两个字段：
 *  - EDGE_MANIFEST_DESCRIPTION：进 manifest，走包校验，长度必须 ≤190。
 *  - EDGE_LISTING_DESCRIPTION：进后台「Store 一览 → 说明」框，长度要 ≥250。
 */
const EDGE_LISTING_DESCRIPTION = `${SHORT_DESCRIPTION}

云财报税助手是云财财务系统配套的浏览器扩展，帮助财务人员把电子税务局里的申报数据直接取回账套，省去对着申报表一行行誊抄，也省去在两个系统之间来回导出导入。

【能做什么】
• 在电子税务局页面内读取申报记录、税费种、缴款信息等数据
• 在杭州银行已登录的实时明细查询页面读取银行流水，预览并确认后登记日记账
• 读取结果回传到你的云财账套，按账套与用户权限隔离
• 工具栏弹窗随时查看连接状态与最近几次取数结果
• 登录态过期时给出明确提示，不会静默失败

【怎么用】
1. 安装扩展，并在浏览器工具栏上固定「云财报税助手」图标
2. 打开并登录电子税务局，进入要取数的页面
3. 回到云财网页，点击「浏览器取数」，扩展会自动读取并回传
4. 也可以点工具栏图标，随时查看连接状态与历史记录

【关于隐私】
• 扩展在你已经打开并登录的电子税务局或杭州银行页面内按需查询，不做银行后台抓取，不保存网银凭据、不执行支付
• 你的云财登录凭证只在本次操作中用于换取一次性票据，用完即弃，不写入浏览器存储
• 读取到的申报数据只回传给你自己的云财账套，用于你自己的财税处理
• 不做广告、不用于画像、不向第三方出售任何数据

【适用人群】
中小企业财务人员、税务会计、代账机构，以及需要频繁录入申报数据的财务团队。`

/**
 * 进 manifest 的 description（Edge 包）。
 *
 * Edge 的包校验对解析后的 Description 要求 ≤190 字符（实测，见上）。
 * 这里用与短说明同一句话，190 以内绰绰有余；
 * 真正给用户看的长文放在后台「Store 一览 → 说明」框里。
 */
const EDGE_MANIFEST_DESCRIPTION = SHORT_DESCRIPTION

export const STORES = {
  chrome: {
    id: 'chrome',
    label: 'Chrome 网上应用商店',
    /**
     * manifest description：Chrome 上限 132 字符，这里用短说明。
     * Edge 那条长说明不写进来——超 132 字符 Chrome 直接拒收。
     */
    description: SHORT_DESCRIPTION,
    /** Chrome 不认识 short_description，这个键只写进 Edge 包。 */
    shortDescription: null,
    /** Chrome 商店的分类从 18 个平铺类别里选，最贴近的是「效率」。 */
    category: 'Productivity',
    /** 商店可见性。Chrome 的 Unlisted（未列出）= 仅凭链接可安装、不进搜索。 */
    visibility: 'Unlisted',
    /** 商店截图尺寸要求。 */
    screenshot: '1280x800',
  },
  edge: {
    id: 'edge',
    label: 'Edge 加载项商店',
    /**
     * manifest description：进 zip、走 Edge 包校验，长度上限 **190 字符**（实测拒收过）。
     * 注意别跟后台「说明」框混为一谈——那个框要 ≥250 字符，填的是 listingDescription。
     */
    description: EDGE_MANIFEST_DESCRIPTION,
    /** Edge 的「简短说明」取自 manifest 的 short_description。 */
    shortDescription: SHORT_DESCRIPTION,
    /** Edge 的分类表里没有「财务」，最接近的是「效率」。 */
    category: 'Productivity',
    /**
     * 可见性。Edge 官方文档只列了 Public / Hidden 两项，
     * Hidden 即「从搜索与浏览中移除、只靠 listing URL 分发」，
     * 与 Chrome 的 Unlisted 是同一个意图。
     */
    visibility: 'Hidden',
    /** 商店截图尺寸要求。 */
    screenshot: '1280x800',
    /**
     * 后台逐栏填写内容（结构化，驱动填表脚本）。
     * listingDescription 是「Store 一览 → 说明」框的内容（250–10000 字符），
     * 与 manifest 里的 description 不是一回事。
     */
    listing: { ...EDGE_LISTING, listingDescription: EDGE_LISTING_DESCRIPTION },
  },
}

/** 品牌信息，供 manifest 渲染与文案生成共用。 */
export const BRAND_INFO = BRAND

/** 取商店配置；未知名字直接抛错，避免静默打错包。 */
export function getStore(id) {
  const store = STORES[id]
  if (!store) {
    throw new Error(`未知商店「${id}」，可选：${Object.keys(STORES).join(' / ')}`)
  }
  return store
}
