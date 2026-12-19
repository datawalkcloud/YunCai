# 云财运营指标日报

每天从**生产库只读查询**一批运营指标，在本地渲染成一个自包含 HTML，直接双击打开看。不发邮件、不写库、不加列。

```
生产库 ──(metrics.sql 单行 JSON)──> /root/yuncai-ops/out/latest.json
                                                     │ gzip + base64
                                                     ▼
                          本地 ops/metrics/out/latest.b64 ──(report.mjs)──> out/report-YYYYMMDD.html + out/latest.html
```

## 文件

| 文件 | 位置 | 作用 |
| --- | --- | --- |
| `metrics.sql` | 本地 + 服务器 `/root/yuncai-ops/metrics.sql` | 一条查询，输出单行 JSON：`meta / daily / scalar / tables / notes` |
| `daily.sh` | 服务器 `/root/yuncai-ops/daily.sh` | 动态找 postgres pod → `kubectl cp` SQL → `psql -At -f` → 落 `out/metrics-<日期>.json` 与 `out/latest.json`，并把 gzip+base64 打在 `@@JSON-BEGIN@@/@@JSON-END@@` 之间 |
| `report.mjs` | 本地 | 解码、按天窗口算今日/昨日/前日/近 7 日/上 7 日与环比，渲染 HTML；无第三方依赖 |
| `out/` | 本地（已 gitignore） | 取数产物与日报，含生产数据，不入库 |

## 手动跑一次

1. 取数（登录生产数据库所在的运维堡垒机，只读操作；主机地址、会话名等环境信息见内部部署文档，勿写进本仓库）：

   ```bash
   bash /root/yuncai-ops/daily.sh
   ```

   把 `@@JSON-BEGIN@@` 与 `@@JSON-END@@` 之间的 base64 原样存进 `ops/metrics/out/latest.b64`（换行保留即可，脚本会去掉空白）。

2. 渲染：

   ```powershell
   node ops/metrics/report.mjs
   ```

   输出 `ops/metrics/out/report-YYYYMMDD.html` 和 `ops/metrics/out/latest.html`。

定时任务由 Qoder 本地自动化承担（每天 08:30 Asia/Shanghai 跑上面两步）。

## 改口径的做法

指标口径都写在 `metrics.sql` 里，窗口和环比计算写在 `report.mjs` 的 `GROUPS` / `STOCK` 里：

- 加一个**按天**的指标：在 `daily` CTE 里 `union all` 一段 `select '<key>', <日期>, <聚合> ...`，再到 `report.mjs` 的 `GROUPS[].keys` 里加 `[key, 中文名, 单位, 格式化函数]`。
- 加一个**存量**指标：在 `scalar` CTE 里 `union all` 一段 `select '<key>', <值>`，再到 `STOCK[].items` 里登记。
- SQL 只出「按北京自然日的明细 + 当前快照」，**不要在 SQL 里算窗口**，否则每加一个口径都要改一遍日期条件。

## 重新同步 SQL 到服务器

服务器不能访问 GitHub，本机也没有免密私钥，只能用 OneCRT 的 heredoc 分片上传（每片 ≤ 50 行，纯文本，中文无损）：

```bash
# 首片覆盖，后续片追加
cat >  /root/yuncai-ops/metrics.sql <<'QEOF'
...本地 1~50 行...
QEOF
cat >> /root/yuncai-ops/metrics.sql <<'QEOF'
...本地 51~100 行...
QEOF
```

传完必须校验，两边都算忽略 CRLF 的 md5：

```bash
tr -d '\r' < /root/yuncai-ops/metrics.sql | md5sum   # 服务器
```

```bash
tr -d '\r' < metrics.sql | md5sum                     # 本地（Git Bash）
```

两个值一致再跑 `daily.sh`。不要用 base64 手抄分片，长度容易错。

## 已知口径限制

- `vouchers` / `journal_entries` / `account_sets` 没有 `created_at`，所以「新增」分两种：**票面/业务日期口径**（可回溯历史）与**录入口径**（按写库时间，来自 `operation_logs`，反映当天真实产出，补录会计入当天）。
- `operation_logs` 由 `AuditSaveChangesInterceptor` 写入，起点见页头「审计日志覆盖」；起点之前无法按天回溯。
- 单次 `SaveChanges` 超过 50 条实体会被折叠成一条「批量数据变更」，录入口径对导入场景偏低，配合「批量变更」次数量级看。
- `users.last_login_at` 每次登录被覆盖，只有「昨日」可信；按天看活跃用「活跃用户（当天有写入）」。
- 生产口令不落任何文件：取数走集群内 `kubectl exec ... psql -U postgres`（本地 socket 免密），连接串只在 Secret 里。
