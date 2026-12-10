/**
 * 插件生命周期的后端侧自测：用脚本扮演插件，把扩展真正会发的那几个 HTTP 调用跑一遍。
 *
 * 验证四件事：
 *  1. waiting_environment：没有税局页面时任务转入「等待环境」，不是失败；
 *  2. 可续跑：waiting_environment 的任务还能被再次领走（否则会烂在库里）；
 *  3. portal-url：按账套的报税地区给出该省电子税务局首页；
 *  4. 心跳与在线状态：网页据此判断走插件通道还是回落到服务器通道。
 *
 * 用法（测试账号只经 CLI 或环境变量传入，脚本不内置任何口令）：
 *   node scripts/test_lifecycle.mjs [--api=http://localhost:5271] --user=<账号> --password=<口令>
 *   或：$env:YUNCAI_TEST_USER=…; $env:YUNCAI_TEST_PASSWORD=…; node scripts/test_lifecycle.mjs
 */

const args = process.argv.slice(2)
const argOf = (name, fallback) => {
  const hit = args.find((a) => a.startsWith(`--${name}=`))
  return hit ? hit.slice(name.length + 3) : fallback
}

/** 必填项：优先取 --name=，其次环境变量；都没有就报错退出，绝不写死默认值。 */
const requireArg = (name, envName) => {
  const hit = args.find((a) => a.startsWith(`--${name}=`))
  const val = (hit ? hit.slice(name.length + 3) : process.env[envName])?.trim()
  if (!val) {
    console.error(`✗ 缺少 ${name}：请用 --${name}=… 或环境变量 ${envName} 提供，脚本不内置测试口令。`)
    process.exit(2)
  }
  return val
}

const API = argOf('api', 'http://localhost:5271').replace(/\/$/, '')
const USER = requireArg('user', 'YUNCAI_TEST_USER')
const PASSWORD = requireArg('password', 'YUNCAI_TEST_PASSWORD')
const EXTENSION_ID = 'fidheppcekhbkcapadonligkakfkjeco'

let failures = 0

function check(label, ok, detail = '') {
  console.log(`${ok ? '✓' : '✗'} ${label}${detail ? ` — ${detail}` : ''}`)
  if (!ok) failures += 1
}

async function call(method, path, { body, token } = {}) {
  const response = await fetch(`${API}${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    ...(body ? { body: JSON.stringify(body) } : {}),
  })
  const text = await response.text()
  let parsed = null
  try {
    parsed = text ? JSON.parse(text) : null
  } catch {
    parsed = text
  }
  return { ok: response.ok, status: response.status, body: parsed }
}

// ---------- 1. 登录，拿网页侧的 JWT ----------
const login = await call('POST', '/Auth/login', { body: { username: USER, password: PASSWORD } })
if (!login.ok) {
  console.error(`✗ 登录失败（${login.status}）：${JSON.stringify(login.body)}`)
  process.exit(1)
}
const jwt = login.body.token
check('登录成功', Boolean(jwt))

// ---------- 2. 找一个属于当前用户的账套 ----------
const sets = await call('GET', '/AccountSets', { token: jwt })
if (!sets.ok || !Array.isArray(sets.body) || sets.body.length === 0) {
  console.error('✗ 拿不到账套列表：', JSON.stringify(sets.body))
  process.exit(1)
}
const accountSet = sets.body[0]
const accountSetId = accountSet.id
check('拿到账套', Boolean(accountSetId), `${accountSet.name}（地区：${accountSet.taxRegion ?? '未填'}）`)

// ---------- 3. 网页换票据 → 插件换 token ----------
const ticket = await call('POST', `/TaxExtension/${accountSetId}/session/ticket`, {
  token: jwt,
  body: { extensionId: EXTENSION_ID },
})
check('签发一次性票据', ticket.ok, JSON.stringify(ticket.body))

const exchanged = await call('POST', '/TaxExtension/session/exchange', {
  body: { ticket: ticket.body.ticket, extensionId: EXTENSION_ID },
})
if (!exchanged.ok) {
  console.error('✗ 票据兑换失败：', JSON.stringify(exchanged.body))
  process.exit(1)
}
const token = exchanged.body.token
check('票据换短期 token', Boolean(token))

// ---------- 4. 建任务 → 领任务 ----------
const created = await call('POST', `/TaxExtension/${accountSetId}/tasks`, {
  token: jwt,
  body: { kind: 1, payload: JSON.stringify({ selector: 'body' }) },
})
check('创建任务', created.ok, created.body?.taskId ?? '')

const taskId = created.body.taskId
const polled = await call('POST', '/TaxExtension/tasks/poll', { body: { token, maxTasks: 5 } })
check('领到任务', polled.ok && polled.body.length > 0, `领到 ${polled.body?.length ?? 0} 条`)
const claimed = (polled.body ?? []).find((t) => t.taskId === taskId)
check('领到的就是刚建的那条', Boolean(claimed))

// ---------- 5. 上报 waiting_environment：环境没准备好，不算失败 ----------
const waiting = await call('POST', `/TaxExtension/tasks/${taskId}/waiting-environment`, {
  body: { token, message: '还没有打开电子税务局页面，已自动为你打开；请在浏览器中登录后继续取数。' },
})
check('上报等待环境', waiting.ok, JSON.stringify(waiting.body))

const statusAfterWaiting = await call('GET', `/TaxExtension/${accountSetId}/tasks/${taskId}/status`, { token: jwt })
check(
  '任务状态变为 waiting_environment',
  statusAfterWaiting.body?.status === 'waiting_environment',
  `实际：${statusAfterWaiting.body?.status}`,
)
check(
  '等待环境不是终态（success 应为 null）',
  statusAfterWaiting.body?.success === null,
  `实际：${JSON.stringify(statusAfterWaiting.body?.success)}`,
)

// ---------- 6. 再次领取：环境就绪后必须能续跑 ----------
const repoll = await call('POST', '/TaxExtension/tasks/poll', { body: { token, maxTasks: 5 } })
const reClaimed = (repoll.body ?? []).find((t) => t.taskId === taskId)
check('waiting_environment 的任务可以重新领走', Boolean(reClaimed))

// ---------- 7. portal-url：按账套地区给出税局入口 ----------
const portal = await call('POST', '/TaxExtension/portal-url', { body: { token } })
check(
  'portal-url 返回税局首页',
  portal.ok && String(portal.body?.url ?? '').startsWith('https://'),
  `${portal.body?.url}（地区：${portal.body?.region ?? '未填'}）`,
)

// ---------- 8. 心跳 → 网页查到插件在线 ----------
// 注意：心跳有 5 分钟保鲜期，脚本连跑两遍时「心跳前」可能仍是上一次的在线记录，
// 所以这里只作说明，不作断言；真正要断言的是心跳后一定在线且版本号对得上。
const presenceBefore = await call('GET', `/TaxExtension/${accountSetId}/plugin/presence`, { token: jwt })
console.log(`· 心跳前的在线状态：${JSON.stringify(presenceBefore.body)}`)

const beat = await call('POST', '/TaxExtension/plugin/heartbeat', {
  body: { token, extensionId: EXTENSION_ID, version: '1.0.0' },
})
check('上报心跳', beat.ok)

const presenceAfter = await call('GET', `/TaxExtension/${accountSetId}/plugin/presence`, { token: jwt })
check('心跳后：插件在线', presenceAfter.body?.online === true, JSON.stringify(presenceAfter.body))
check('在线状态带上插件版本', presenceAfter.body?.version === '1.0.0', `实际：${presenceAfter.body?.version}`)

// ---------- 9. 收尾：把任务置成终态，别留半截任务 ----------
const finished = await call('POST', `/TaxExtension/tasks/${taskId}/result`, {
  body: {
    token,
    idempotencyKey: claimed?.idempotencyKey ?? reClaimed?.idempotencyKey,
    success: false,
    needsHuman: true,
    suggestion: '请在浏览器里重新登录电子税务局，登录完成后在云财网页上重新发起取数。',
  },
})
check('回传终态（needs_human）', finished.ok, JSON.stringify(finished.body))

const finalStatus = await call('GET', `/TaxExtension/${accountSetId}/tasks/${taskId}/status`, { token: jwt })
check('任务状态为 needs_human', finalStatus.body?.status === 'needs_human', `实际：${finalStatus.body?.status}`)

console.log(`\n${failures === 0 ? '✓ 生命周期自测全部通过' : `✗ ${failures} 项未通过`}`)
process.exit(failures === 0 ? 0 : 1)
