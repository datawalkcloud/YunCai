# AGENTS.md

开发与评审前先读 [开发规范](docs/开发规范.md)，补测试时对照 [测试规范](docs/测试规范.md)。新增和修改的代码遵守分层、账套隔离及事务约定。交付时按开发规范末尾的清单说明验证证据、例外和未验证项。

面向 AI 编码助手 / 新成员的项目指南。云财（YunCai）是一个前后端分离的会计记账系统：ASP.NET Core 后端（模块化 DDD）+ React SPA 前端，覆盖账套、科目、凭证、资金出纳、发票、工资、固定资产、票据、电子档案、期末结转结账及全套报表（科目余额表、资产负债表、利润表/季报、现金流量表、部门/项目利润表、自定义报表等）。

## 技术栈

| 部分 | 技术 |
| --- | --- |
| 后端 | .NET 10 / ASP.NET Core Web API、EF Core + PostgreSQL（Npgsql）、MediatR、Serilog、JWT Bearer 认证 |
| 智能报税 | Playwright + 无头 Chromium，跑在独立的 `YunCai.TaxGateway` 服务里（Chromium 是镜像体积大头，不随主站构建） |
| Excel | MiniExcel（.xlsx 读取）、NPOI 2.8（.xls 凭证解析，csproj 中已接受 OSMF EULA） |
| 前端 | React 19 + TypeScript、Vite 8（rolldown）、shadcn/radix-ui + lucide-react、Tailwind CSS 4、react-router 8、React Compiler（babel 插件） |
| API 客户端 | openapi-generator（typescript-fetch），产物在 `ui/src/apis-gen/` |
| Lint | oxlint（前端） |

## 目录结构（模块化 DDD）

```
src/YunCai/                      后端（单项目，按限界上下文分模块；API 契约与旧版兼容）
  Modules/<上下文>/               每个模块内分 Domain / Application / Infrastructure / Api
    Identity/                     用户与认证（User、Jwt、PasswordHasher）
    AccountSets/                  账套 + 币别/凭证字/重新初始化
    Accounting/                   科目与期初
    Assist/                       辅助核算档案（七类 AssistType）
    Vouchers/                     凭证 + 凭证模板
    Funds/                        日记账/收支类别/内部转账/票据（原 Journals+Drafts）
    Ledgers/                      账簿查询（纯读：ILedgerSource + LedgerDataSetFactory）
    Reports/                      财务报表（含现金流分类器 Domain/CashFlow、自定义报表聚合）
    Closing/                      期末结转与结账
    FixedAssets/ Invoices/ Salary/ Archives/ Auditing   资产/发票/工资/电子档案/操作日志
  Shared/Infrastructure/          AppDbContext（28+ DbSet，全部实体配置）、LenientDateOnlyModelBinder
  Program.cs                      组合根：全部 DI 注册在此（按模块全名 AddScoped）
  Migrations/                     EF Core 迁移（已合并为单个 InitialCreate，启动时自动执行 Migrate）
src/YunCai.TaxGateway.Contracts/  主站 ↔ 税局服务的跨界契约（DTO、请求体、内部密钥、地区表），无第三方依赖
src/YunCai.TaxGateway/            税局浏览器服务（独立进程/镜像）：Playwright 无头 Chromium、报文解析器、
                                  internal/tax/* 接口；不连数据库，登录态经 Internal/TaxPortalState 回调主站
src/YunCai.TaxGateway.Tests/      报文解析器与申报种类推导的测试（跟着代码走，不进主站测试项目）
src/YunCaiTaxExtension/           浏览器插件（MV3，独立 npm 包，与 ui/ 依赖隔离）：background 唤醒/票据换 token/
                                  领任务回传、MAIN world 注入、tab 注册表；P0 自检 + P1 真实链路测试页在 test/test.html
  src/apiClient.ts                插件侧 HTTP 客户端，只凭短期 token 办事，云财 JWT 不进插件
  src/popup.ts / public/popup.html 工具栏弹窗：连接状态 / 配置诊断 / 一键取数 / 任务历史四区；
                                  经 chrome.runtime.onMessage 与 background 通信，JWT 只在弹窗内存换票后即弃
  src/config.ts                   环境常量（构建期由 Vite define 注入：默认 API/站点地址、dev 标志）
  src/actions/plainHook.ts        真机明文抓手（MAIN world）：hook JSON.parse / Response.json / XHR responseType=json，
                                  截税局页面解密后的明文报文；buffer 挂在 window.__yuncaiPlain
  src/actions/plainTake.ts        background 侧读明文缓冲（executeScript({world:'MAIN', func}) 直接读 window）
  public/icons/                   扩展图标 PNG（16/32/48/128），品牌蓝底 + 白色开口环 C 记号；
                                  真相源是 ui/public/favicon.svg，改品牌后跑 python scripts/gen_icons.py 重生成
  scripts/envs.mjs                环境配置唯一真相源（dev/prod 的地址与开关），改地址只改这里
  scripts/stores.mjs              商店文案与规则唯一真相源（Chrome/Edge 的 description、类别、可见性，
                                  以及 Edge 后台逐栏填写内容 EDGE_LISTING）；
                                  ⚠️ Edge 的 manifest description 上限是 190 字符（实测），长文放后台不放开 manifest
  scripts/messages.mjs            生成 _locales/zh_CN/messages.json（无 _locales 会让 Edge 强制要求英文 listing）
  scripts/manifest.mjs            按环境 + 商店渲染 MV3 清单（生产包剔除全部 localhost，商店审核硬要求；
                                  name/description 走 __MSG_ 占位符，Edge 包额外写 short_description）
  scripts/gen_listing.mjs         把 stores.mjs 的后台填写内容导出成 store/edge-listing.json
  scripts/fill_edge_listing.mjs   用 playwright-cli 驱动真实 Edge 逐页填 Partner Center 后台
                                  （默认不点「发布」；加 --publish 才点，且认证说明里还有 <<待填>>
                                  占位符时拒绝执行）
                                  ⚠️ 实测：Edge「提交你的扩展」页不落库，认证说明与凭据单选刷新即回初始值，
                                  只在点「发布」那一刻提交 ⇒ 填完必须立刻发布，别刷新页面
  scripts/probe_manifest_key.mjs  一次性探针：验证 Chromium 是否对 manifest 未知键告警（结论：静默忽略）
  scripts/gen_icons.py            由 favicon.svg 生成各尺寸 PNG（headless Chromium 原生尺寸渲染，勿手改产物）
  scripts/gen_store_assets.mjs    生成商店截图/小宣传图/横幅（渲染真实 popup.html，审核要求截图与功能一致）
  scripts/zip.mjs                 纯 Node ZIP 打包器（GNU tar 不能出 zip，Windows 无 zip 命令）
  scripts/package.mjs             构建生产版 + 打 zip + 提交前合规自检（按商店分流校验文案长度）
  store/                          商店素材 + 上架清单.md（Edge）/ 上架清单-Chrome.md（后台逐栏填写内容）
  dist/ dist-prod/ dist-prod-edge/ release/
                                  开发版产物 / Chrome 生产版 / Edge 生产版 / 商店上传包
ui/                              前端
  src/apis-gen/                   openapi-generator 生成代码，禁止手改，重新生成覆盖
  src/api/                        手写 API 封装（auth、accountSets）
  src/pages/                      既有实页（vouchers、reports、ledger、funds、settings、closing、dashboard）
  src/pages/business/              业务页面（正式 UI 的一部分，已接真实 API；侧边栏菜单在
                                  components/layout/dashboard/DashboardLayout.tsx，与实页互补共存）
  src/accountSets/                当前账套 Context（useCurrentAccountSetId 从路由取账套）
  src/auth/                       登录态 Context
```

模块边界约定：跨模块只能引用对方 **Domain**（如 Accounting.Domain 的枚举）；Application/Infrastructure 不跨模块引用；新增业务一律放进对应模块（没有就新建），不要回填到根级分层。

## 常用命令

```powershell
# 后端（工作目录 src/YunCai）
dotnet build
dotnet run                    # 监听 http://localhost:5271（launchSettings http profile，开发环境自动迁移）
dotnet ef migrations add <名称>   # 修改实体后新增迁移（当前基线是单个 InitialCreate）
dotnet ef database update     # 手动应用迁移（生产环境的做法）；或 dotnet run -- --migrate-only

# 前端（工作目录 ui）
npm run dev                   # Vite 开发服务器 http://localhost:5173，/api 代理到 5271 并去掉 /api 前缀
npm run build                 # tsc -b && vite build
npm run lint                  # oxlint
npm run gen                   # 重新生成 apis-gen（要求后端已在 5271 运行，读取 /openapi/v1.json）

# 税局服务（工作目录 src/YunCai.TaxGateway，监听 http://localhost:5080）
$env:TaxGateway__InternalKey="<至少 32 位，与主站同一个值>"
$env:TaxGateway__MainApiBaseUrl="http://localhost:5271"
pwsh bin/Debug/net10.0/playwright.ps1 install chromium   # 首次要下无头浏览器
dotnet run
                              # 主站侧在 appsettings.Development.json 里配 YunCai:TaxGateway:BaseUrl=http://localhost:5080
                              # 与 YunCai:TaxGateway:InternalKey；不配则税局接口返回「未启用」中文提示，其余功能照常

# 浏览器插件（工作目录 src/YunCaiTaxExtension）
npm install
npm run typecheck             # tsc --noEmit
npm run build                 # 开发版 → dist/；分四次 Vite 构建：background 出 es module（MV3 worker），content/inject/popup 出 iife
npm run build -- --env=prod   # 生产版 → dist-prod/（默认指向 yuncai.datawalk.cn，清单剔除全部 localhost）
npm run build -- --env=prod --store=edge   # 生产版 → dist-prod-edge/
npm run package               # 两个商店的包都出 + 合规自检 → release/（商店上传用）
npm run package -- --store=edge   # 只出 Edge 包 → release/yuncai-tax-extension-<版本>-edge.zip
npm run package -- --version=1.0.1  # 发新版本，版本号必须严格递增
npm run build:managed         # 一键更新版（固定扩展 ID + nativeMessaging）→ dist-managed/；单测 npm run updater:test
                              # 一键更新的签名/安装包/发布（updater/）见 docs/插件一键更新.md，源码在并列的独立仓库 YunCaiTaxExtension
npm run listing:gen           # 导出后台填写内容 → store/edge-listing.json（含占位符预警）
npm run listing:edge:fill          # 干跑：打印 Partner Center 各页要填什么
npm run listing:edge:fill -- --run # 真跑：playwright-cli 驱动真实 Edge 逐页填（不点「发布」）
npm run listing:edge:fill -- --run --publish  # 填完最后一步直接点「发布」（不可逆）
npm run test:page             # 测试页 http://localhost:5174/test.html，/api 代理到 5271（P1 真实链路要后端已启动）
python scripts/gen_icons.py   # 重新生成扩展图标 PNG（需本机有 Chromium；改品牌标后才需跑）
node scripts/gen_store_assets.mjs   # 重新生成商店截图/小宣传图/横幅（需本机有 Chromium）
                              # 工具栏弹窗：chrome://extensions 重载 dist 后点图标打开，含状态/配置/取数/历史四区
                              # 浏览器实测：chrome://extensions 加载 dist/ → 复制 ID 填入测试页 → 发起任务
                              # 上架流程与商店后台填写内容见 docs/发布-浏览器插件.md；
                              # 商店文案改 scripts/stores.mjs（Edge 清单 store/上架清单.md、Chrome 清单 store/上架清单-Chrome.md）

# 生产部署（仓库根目录，详见 docs/部署上线说明.md）
cp .env.example .env          # 必填 YUNCAI_DB_PASSWORD / YUNCAI_JWT_KEY
docker compose up -d --build  # web(nginx 托管 SPA 并反代 /api) + api + db；migrate 容器先跑 --migrate-only
                              # 也可由 .github/workflows/release-image.yml 推送 ACR，服务器用 docker-compose.acr.yml 拉取
docker compose --profile tax up -d   # 需要智能报税时再加启 tax（yuncai-tax 镜像带 Chromium）
```

- **本机机密**放 `src/YunCai/appsettings.Development.json`（从 `appsettings.Development.example.json` 复制填入真实连接串与 JWT 密钥；该文件已被 `.gitignore` 排除、不入库），由框架在 Development 环境自动加载；`appsettings.json` 里不得出现真实连接串或签名密钥。配置优先级：appsettings.json < appsettings.Development.json < 环境变量。
- shell 是 Windows PowerShell，**不支持 `&&`**，用 `;` 分隔命令。
- `dotnet build` 报 MSB3021/MSB3027（YunCai.exe 被占用）时，先执行
  `Stop-Process -Name "YunCai" -Force -ErrorAction SilentlyContinue` 再构建。

## 开发工作流

1. 后端改动 API（Controller / DTO）后：`dotnet run` 启动后端 → 在 `ui/` 下执行 `npm run gen` 重新生成前端客户端 → 前端使用 `apis-gen` 中的强类型 API。
2. OpenAPI 仅在 Development 环境暴露（`/openapi/v1.json`）；开发环境不做 HTTPS 跳转，方便生成器直连 http。
3. 数据库连接串走 `ConnectionStrings:DefaultConnection`（PostgreSQL），**真实值不入库**：本机放 `appsettings.Development.json`（已被 .gitignore 排除，模板为 appsettings.Development.example.json），容器放环境变量（见 `docs/部署上线说明.md`）。迁移由配置开关控制：开发环境 `YunCai:Database:AutoMigrate=true`；生产由发布时的一次性任务 `dotnet YunCai.dll --migrate-only` 建结构，Compose 侧 `AutoMigrate` 保持关闭。系统不预置账号与账套，首个用户走 `/Auth/register` 注册后自行建账。连接串或 `Jwt:Key` 缺失/过短会直接让进程启动失败。
4. 科目、日记账、凭证均归属于某一账套（AccountSet），接口普遍需要 accountSetId 上下文。
5. 运行时基线（`Program.cs` 组合根）：未捕获异常 → Problem Details（`Shared/Infrastructure/Api/GlobalExceptionHandler`，业务校验类 400 透出中文文案，500 不外泄堆栈）；`/health` 探活含数据库连通；`Auth/login` 按来源 IP 限流 10 次/5 分钟；反向代理后必须开 `YunCai:Networking:TrustForwardedHeaders`，否则限流按代理 IP 计数。

## 编码约定

- 后端分层：Controller 只做参数绑定与转发，业务逻辑放 `Application/` 服务，数据访问经 `Domain/` 仓储接口 + `Infrastructure/` 实现；新服务需在 `Program.cs` 注册 DI。
- 注释、提交信息、面向用户的文案使用中文；代码风格与周边保持一致。
- 前端路径别名 `@` 指向 `ui/src`。
- 前端请求统一走 `/api` 前缀（Vite 代理会剥掉该前缀转发到后端）。
- 不要复制粘贴大段相似代码，优先抽取复用。
- **对外内容不留对标痕迹**：本仓库公开分发。调研外部同类产品得到的口径，落到代码、注释、测试名、数据文件名、UI 文案、文档时一律改写成中性技术表述（说明「怎么做」而不是「参照谁」），不出现外部产品名称、品牌标识或其域名；外部产品专名也不得进入提交信息与历史。对照调研资料、真实账套快照等只放仓库目录之外。提交前跑本机自检：`node <仓库外路径>/check-traces.mjs --staged`（可装 pre-commit 钩子，钩子文件属本机 `.git/`，不入库）。
- **敏感信息防回归（入库扫描）**：本仓库公开分发，严禁提交真实机密与隐私——密钥/口令只走环境变量 / K8s Secret / `.env`（已 gitignore），生产 IP、生产库名、运维会话名、真人姓名、厂商公司名等不得出现在跟踪文件里，测试夹具一律用明显假名与假号段。提交/PR 由 `scripts/scan-secrets.mjs` 把关：它既查通用凭据格式（LTAI/AKIA/ghp_/私钥/webhook/带明文口令的连接串与 URL），也把**历史泄露过的具体值**列进 `FORBIDDEN_LITERALS` 禁止再出现；`.github/workflows/ci.yml` 的「敏感信息扫描」作业会拦截，本地一次性启用钩子：`git config core.hooksPath .githooks`（`.githooks/pre-commit` 跑 `--staged`）。新发现一类泄露，清完现存的后把其特征值补进 `FORBIDDEN_LITERALS`。


## 领域须知（会计）

- **账簿与报表只统计已过账凭证**（`VoucherStatus.Posted`）。没有审核环节：保存凭证即直接入账；草稿只来自导入时借贷不平衡的凭证或「反过账」退回，不入账，补齐后保存即入账。修改已过账凭证需先反过账。
- **查询区间一律归一到自然月**（起始日归到月初、截止日归到月末），见 `Modules/Ledgers/Application/LedgerDataSetFactory`；会计期间标识统一用 `yyyyMM` 整数。
- **余额内部一律按「借 - 贷」净额累计**（`BalanceAmounts`），只在输出层用 `SplitBySign` 拆回借/贷两栏；新增账页请沿用该口径，不要再引入按方向分别累加的写法。
- 账簿取数走 `Modules/Ledgers` 的 `ILedgerSource` + `LedgerDataSetFactory`（EF 投影查询 + 两级聚合）。**新增账页只做投影，不要各自读 `IVoucherRepository.GetAllAsync`**。
- 项目实际使用**旧准则**（2001 版《企业会计制度》）科目编码体系；预置科目以 `Modules/Accounting/Domain/PresetChart.cs` 为准：企业会计准则预置**实收资本 `4001`**（权益类），小企业会计准则预置**实收资本 `3001`**（权益类）。历史账套保持既有编码，不批量迁移。
- 新旧准则编码首位含义不同（旧：3=权益、4=成本；新：4=权益、5=成本），涉及 `InferCategoryAndDirection`、`BalanceSheetService` 等按编码首位/前四位分类的逻辑时，务必兼容两套体系，避免权益类被误判为成本类。
- 科目编码有层级（编码方案控制各级位数，最多 10 级）；批量创建/导入科目时必须按编码长度排序，先建父级再建子级。
- **期末结转与结账（`Modules/Closing`）**：先结转损益、再结账——账套 `CarriedPeriod`（已结转至）必须先于 `ClosedPeriod`（已结账至）推进；结转凭证由系统生成并直接过账（摘要「期末结转损益 / 结转未分配利润」，含 4103/3103 本年利润科目，识别与「撤销结转」均以此为准）；支持自定义结转模板（执行时按当月数据计算并校验平衡，模板凭证摘要用模板行摘要、不参与撤销识别）与批量结账；资产负债表把损益类余额并入未分配利润行、利润表剔除结转凭证，保证结转前后报表口径一致。
- **出纳闭环（`Modules/Funds`）**：资金账户（日记账）支持启停用与开户行信息，停用只拦新流水（记账 / 导入 / 内部转账），历史数据与报表照常；内部转账自动在两端各登记一笔流水（类别「内部转账」、往来单位留空），已生成凭证的转账不可改删；批量生成凭证按合并方式（全部 / 日期 / 类别 / 方向）分组出票，对方科目优先取统一科目、其次取类别「默认对方科目」，任一流水无法确定对方科目则整单拒绝；收支类别可配智能匹配关键字（导入按摘要包含自动归类，同类取最长命中）；资金报表按 账户 / 类别 / 往来 汇总，出纳台账侧为全量流水（含未生成凭证），核对总账的总账侧仅统计已过账凭证 + 科目期初。
- **报表新口径（`Modules/Reports`）**：现金流量表为直接法简化工作底稿——现金科目=一级编码 1001/1002/1012，每张凭证的现金净收付按比例分摊到对手方科目，由 `Domain/CashFlow/CashFlowClassifier` 归类到标准 35 行主表（投资/筹资区分、权益类对手方归筹资），三种页面（月/季/标准）共用一套 DTO；利润表/部门/项目利润表/费用明细表的行次归集统一走 `IncomeLineMapper`（含新旧准则编码兼容），结转凭证（含 4103/3103）一律剔除；所有者权益变动表、纳税统计表、财务概要共享 `AccountNetCalculator`（借-贷净额含期初）；自定义报表（数据透视表）为真实聚合 `CustomReport`（表 custom_reports），渲染=科目×12 个月（余额/发生额两种口径）。

- **智能报税取数（`Modules/Tax`）**：税费种、申报记录、缴款信息、已开具完税证明都在已登录页面内直连数字账户的明文接口（`DescribeSfzrdxx` / `DescribeSbmxcx2` / `DescribeJkxxcx` / `DescribeWszmxx`，`pageSize=500`），被 `9999` 拒时按菜单开一次业务页补建子系统会话再重试，仍失败返回 `NeedLogin`——菜单不再是取数通道，只有税费种保留「点菜单 + 抓 JSON + 读渲染表格」的兜底；一键取票为「抓明文请求 → 改分页参数 → 页面内重发」，钩子只拿到 `Jmbw` 密文时退回逐页点「下一页」；应缴税款无独立接口，回落申报记录的应补（退）税额；个税四页分三种源：人员管理走「单位办税 → 点菜单查询 → 明文钩子/抓包/读渲染 el-table」（本地工资表档案打底，只用税局回的报送/验证状态两列覆盖），报表填写与申报缴款是 `IitReportService` 用本系统工资表按累计预扣法算、不碰税局，查询统计两页签都走 ITS 页面驱动（申报记录 `queryQySbjl`，缴税记录 `kjsbjsxxCx`，可按缴税日期或税款所属期过滤；缴税记录是扣缴端按人按次的流水，不能拿数字账户的企业端 `DescribeJkxxcx` 填）——ITS（`etax.chinatax.gov.cn`）的 `web/dkdj/*` 响应在网络层 100% 是整包密文（`dmnHafHu=`，0 次明文），但密文是页面自己解的，所以取数已在页面解密之后 tap `JSON.parse`（`TaxPortalPageScripts.IitPlainHook` / `IitPlainTake`，三路报文：明文钩子 → 网络层 JSON → 渲染表格），诊断端点 `POST /TaxPortal/{id}/debug/iit-plain` 同时用 `IitCryptoRecon` 摸清加解密落在哪个全局 / 同源脚本 / webpack 模块；这条路只在代码里跑通编译，真机（需收短信登录）尚未验证明文是否回流——下一步是拿 recon 结果在页面内调它自己的加密函数改分页重发，而不是在后端复刻算法；未申报查询只有诊断端点 `probe-undeclared`。直连只在浙江验证过。非 JSON 响应分四种形态（明文 JSON / `9999` 信封 / 整包密文 / 瑞数挑战页 HTML），先按形态判据分类再决定往哪边调查，待调查清单见 `docs/税局取数直连与页面路径.md`。

## 常见陷阱

- **MiniExcel 读 .xlsx**：`Query()` 必须显式传 `excelType: ExcelType.XLSX`，否则报 "The file type could not be inferred automatically"。
- **FormData 枚举参数**：前端用 `FormData.append()` 提交的枚举/标量参数，控制器参数必须加 `[FromForm]`，否则默认从 query string 绑定、永远是默认值。
- **apis-gen 目录**：由 openapi-generator 生成，任何手改都会在下次 `npm run gen` 时丢失。
- **凭证 .xls 导入**：走 NPOI 解析（`XlsVoucherImportReader`）；科目 .xlsx 导入走 MiniExcel（`XlsxAccountImportReader`），两条链路依赖库不同。
- **导入导出往返一致（硬约束，见开发规范 §4）**：凡提供导入的数据表，导出列须与导入模板一致、导出文件可直接回导（只读列可多带、导入端忽略，必填列须被识别）。做法：导出与模板同一构造产出，或导入端用别名表归一（别名首写法＝本系统列名）；改任一侧列须同步另一侧并跑回导样例验收。纯查询报表只出不进，不受此约束。
- **EF 投影后再过滤/分组无法翻译**：把分录投影成自定义记录（`select new EntryRow(...)`）之后，再对其 `.Where(日期)` 或 `.GroupBy` 会抛 "The LINQ expression could not be translated"。日期条件必须写在查询表达式的 `where` 里（聚合则直接对实体 `join` 后 `group e by ...`），见 `Modules/Ledgers/Infrastructure/LedgerSource`。
- **前端日期（DateOnly）序列化**：apis-gen 生成的 Date 参数按 `toISOString().substring(0,10)` 序列化（UTC），直接传本地 `new Date(2026, 0, 1)` 会在东八区回退一天；日期字段一律先构造 `new Date("YYYY-MM-DD")` 再交给生成的 API。
- **apis-gen 日期运行时是 Date 对象**：生成客户端的 `FromJSON` 会把日期字段 `new Date(...)` 解析成真正的 Date（类型与运行时一致），前端展示用 `new Date(x).toISOString().substring(0,10)` 得 yyyy-MM-dd，不要直接 `String(x).slice(0,10)`（会渲染出英文星期）。
- **迁移基线已合并为单个 InitialCreate**：旧库若已存在表结构，`__EFMigrationsHistory` 里仍是历史迁移 ID，直接启动会把 `InitialCreate` 当成未应用并重跑建表。确认库结构与当前模型一致后，清掉旧历史并只登记现基线：`DELETE FROM "__EFMigrationsHistory"; INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261118131000_InitialCreate', '10.0.10');`。全新库无需处理。
- **后端路由本身不带 `/api` 前缀**：`/api` 是前端 Vite/nginx 代理加的，转发时会剥掉。直接 curl 后端或插件直连要用 `http://localhost:5271/TaxExtension/...`，不能带 `/api`；否则 404。
- **`dotnet ef` 报「运行 dotnet tool restore」**：先在仓库根执行一次 `dotnet tool restore`（本地工具清单），再在 `src/YunCai` 下跑 `dotnet ef migrations add`。
- **EF 报 PendingModelChangesWarning**：改了实体/EF 配置后必须先 `dotnet ef migrations add` 再启动；`dotnet run --no-build` 用的是旧 DLL，改完模型要重新 `dotnet build` 才会把新迁移编进去。
- **改实体命名空间必须同步迁移快照**：`Migrations/AppDbContextModelSnapshot.cs` 以**实体全名字符串**（如 `"YunCai.Modules.Vouchers.Domain.Voucher"`）登记实体；改实体命名空间而不同步该文件，下次 `dotnet ef migrations add` 会生成全量删建。验证方法：加一个临时迁移看 Up/Down 是否为空，空则 `dotnet ef migrations remove` 撤掉。
- **oxlint 存量警告**：根目录 `npx oxlint` 有 ~15 条既有 `react(only-export-components)` fast-refresh 提示（shadcn 组件与 router 辅助组件），不属于本次改动；业务页面文件保持 0 警告。
- **启动即失败是设计**：`ConnectionStrings:DefaultConnection` 为空、或 `Jwt:Key` 缺失/短于 32 位时进程直接抛异常退出，不再「吞掉迁移错误照常服务」。CI 里跑 `dotnet ef` 需同时给这两个环境变量（见 `.github/workflows/ci.yml`）。`AutoMigrate=false` 的进程启动前还会比对迁移历史，有未应用迁移就拒绝启动并点名——`/health` 只验连通性，库结构落后时它照常 200 而接口按路径 500（如 `42703: column u.created_at does not exist`），别把探针绿了当成迁移跑过。
- **`AddProblemDetails()` 不等于挂了异常处理器**：`GlobalExceptionHandler`（`InvalidOperationException or ArgumentException` 出自 `YunCai*` 命名空间 → 400 中文文案）只有 `AddExceptionHandler<GlobalExceptionHandler>()` 注册后才生效；漏注册时只 `UseExceptionHandler()` 会把服务层业务校验一律打成 500「服务器处理请求时发生错误」，测试断言按 400 写的会先发现它。
- **浏览器扩展要出两个商店包**：Edge 与 Chrome 对 manifest `description` 的长度上限不同（Edge **190**、Chrome 132），加上 Edge 有 `short_description` 而 Chrome 不认这个键，故按 `--store=chrome|edge` 分流：`dist-prod/` 与 `dist-prod-edge/`、`-chrome.zip` 与 `-edge.zip`。文案唯一真相源是 `scripts/stores.mjs`。⚠️ **Edge 的包校验上限 190 字符是实测出来的，官方文档没写**——长文要填在后台「Store 一览 → 描述」框（可编辑、250–10000），不是塞进 manifest。另：Edge 按 manifest 声明的语言识别 listing，包内若无 `_locales` 会被强制要求英文 listing，故两个包都带 `_locales/zh_CN` + `default_locale`。
- **税局明文不能只 hook `JSON.parse`**（实测）：现代 Chromium 的 `Response.prototype.json()` 与 XHR 的 `responseType='json'` **在 C++ 层自己解析，完全绕开 JS 可见的 `JSON.parse`**。同一页面上 `await r.json()` 后 parse 计数纹丝不动，而 `JSON.parse(await r.text())` 才会被记上。插件侧 `src/actions/plainHook.ts` 与服务端 `TaxPortalPageScripts.IitPlainHook` **都已补上三条路径**。另：抓手必须装成 **document_start 的 MAIN world 内容脚本**，晚一步就抓不到刚解出来的那份明文。
- **扩展调后端必须把 apiBase 的 origin 写进 `host_permissions`**（实测）：service worker 是以 `chrome-extension://<id>` 源发请求的，目标主机不在主机权限里会被 CORS 拦掉，表现为 fetch 抛 `Failed to fetch`。生产环境 apiBase 与 webOrigin 同源（`https://yuncai.datawalk.cn`），**不会多申请权限**；开发环境两者不同源，少了这条本地根本连不上后端。
- **playwright-cli 装扩展的四个坑**：Playwright 默认参数带 `--disable-extensions` 会把 `--load-extension` 加载的扩展全禁掉（要 `launchOptions.ignoreDefaultArgs: ['--disable-extensions']`）；Edge 137+ 默认屏蔽 `--load-extension`（要 `--disable-features=DisableLoadExtensionCommandLineSwitch`）；profile 目录被异常退出弄坏后扩展会「加载了但 service worker 不起来」，换全新 profile 目录即可；**复用同一个 profile 时 Edge 会继续用缓存里的旧 service worker 脚本**（content script 每次导航重读盘、service worker 不重读），表现为「代码改了行为没变」，同样要换新 profile 目录。
- **明文缓冲要去重**：税局登录页几秒一次的状态轮询会把环形缓冲刷成同一封信封，把有价值的报文挤出去。`plainHook.ts` 按「地址 + 长度 + 首尾片段」算指纹，重复报文只刷新时间并累加 `hits`，缓冲上限 40 条 / 正文总量 40 万字符。注意轮询响应每次的 `signature`/`timestamp`/`requestId` 都不同，字节不相同不会被合并。
- **税局浏览器已拆成独立进程**：`src/YunCai/Modules/Tax/Application/TaxPortalService.cs` 只是按 `YunCai:TaxGateway:BaseUrl`  转发的入口（同名不同物），真正跑 Playwright 的是 `src/YunCai.TaxGateway/Application/TaxPortalService.cs`；
  改取数逻辑改后者，改对外行为/参数改前者与 `YunCai.TaxGateway.Contracts`。跨进程类型一律走契约层，
  税局服务不引用主站程序集，也不连数据库（登录态经 `Internal/TaxPortalState/*` 回写主站）。
  浏览器会话存在税局服务进程内存里：**只能单副本**，多副本会让同一用户的连续请求丢会话。
- **前端页面两套并存**：`ui/src/pages/business/*` 是正式 UI，`ui/src/pages/{vouchers,ledger,funds,reports,settings,closing}` 是既有实页，功能重叠但**数据来源接法不同**——改数据链路时先确认改的是哪套，`pages/home`、`pages/vouchers/import` 属不可达孤儿代码。
