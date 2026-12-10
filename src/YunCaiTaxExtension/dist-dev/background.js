// src/types.ts
var MESSAGE = {
	probe: "YUNCAI_PROBE",
	dispatch: "YUNCAI_DISPATCH",
	result: "YUNCAI_PROBE_RESULT",
	start: "YUNCAI_START",
	/** content script → background：请把明文抓手装到这个 tab 的主世界。 */
	installHook: "YUNCAI_INSTALL_HOOK",
	popupStatus: "YUNCAI_POPUP_STATUS",
	popupStart: "YUNCAI_POPUP_START",
	popupHistory: "YUNCAI_POPUP_HISTORY",
	popupClear: "YUNCAI_POPUP_CLEAR"
};
// src/apiClient.ts
/**
* 云财后端插件通道的 HTTP 客户端。挂在 background service worker 上运行，
* 只凭短期 token 办事——云财 JWT 始终留在网页侧，绝不进插件。
*
* baseUrl 由网页唤醒消息带来（缺省取 src/config.ts 的构建期默认值），token 缓存在 chrome.storage.session，
* service worker 被回收后 token 仍在（session 存储随浏览器会话，不随 worker 生命周期）。
*/
var TOKEN_KEY = "yuncai.extension.token";
async function exchangeTicket(baseUrl, ticket, extensionId) {
	const reply = await postJson(`${baseUrl}/TaxExtension/session/exchange`, {
		ticket,
		extensionId
	});
	await chrome.storage.session.set({ [TOKEN_KEY]: reply });
	return reply;
}
async function getCachedToken() {
	const token = (await chrome.storage.session.get(TOKEN_KEY))[TOKEN_KEY];
	if (!token || Date.parse(token.expiresAt) <= Date.now()) return null;
	return token;
}
async function clearCachedToken() {
	await chrome.storage.session.remove(TOKEN_KEY);
}
/** 后端探活：/health 含数据库连通检查。 */
async function checkHealth(baseUrl) {
	try {
		return (await fetch(`${baseUrl}/health`)).ok;
	} catch {
		return false;
	}
}
/** 网页侧换票据（弹窗代网页发起时使用 JWT，仅内存不落盘）。 */
async function issueTicket(baseUrl, accountSetId, jwt, extensionId) {
	return postJson(`${baseUrl}/TaxExtension/${accountSetId}/session/ticket`, { extensionId }, jwt);
}
/** 网页侧建任务。 */
async function createTask(baseUrl, accountSetId, jwt, kind, payload) {
	return postJson(`${baseUrl}/TaxExtension/${accountSetId}/tasks`, {
		kind,
		payload
	}, jwt);
}
/** 网页侧查任务状态与原始报文。 */
async function getTaskStatus(baseUrl, accountSetId, jwt, taskId) {
	return getJson(`${baseUrl}/TaxExtension/${accountSetId}/tasks/${taskId}/status`, jwt);
}
/** 插件凭短期 token 查自己的任务历史。 */
async function listTasks(baseUrl, token, take = 20) {
	return postJson(`${baseUrl}/TaxExtension/tasks/list`, {
		token,
		take
	});
}
async function pollTasks(baseUrl, token, maxTasks = 5) {
	return postJson(`${baseUrl}/TaxExtension/tasks/poll`, {
		token,
		maxTasks
	});
}
async function reportProgress(baseUrl, token, taskId, message) {
	await postJson(`${baseUrl}/TaxExtension/tasks/${taskId}/progress`, {
		token,
		message
	});
}
async function submitResult(baseUrl, taskId, result) {
	return postJson(`${baseUrl}/TaxExtension/tasks/${taskId}/result`, result);
}
async function postJson(url, body, jwt) {
	const response = await fetch(url, {
		method: "POST",
		headers: {
			"Content-Type": "application/json",
			...jwt ? { Authorization: `Bearer ${jwt}` } : {}
		},
		body: JSON.stringify(body)
	});
	const text = await response.text();
	if (!response.ok) throw new Error(parseError(text, response.status));
	return text ? JSON.parse(text) : void 0;
}
async function getJson(url, jwt) {
	const response = await fetch(url, { headers: { Authorization: `Bearer ${jwt}` } });
	const text = await response.text();
	if (!response.ok) throw new Error(parseError(text, response.status));
	return text ? JSON.parse(text) : void 0;
}
function parseError(text, status) {
	try {
		const parsed = JSON.parse(text);
		if (parsed.message) return parsed.message;
	} catch {}
	return `后端返回 ${status}`;
}
/** 本地测试页地址（仅 dev 用），生产包不引用。 */
var LOCAL_TEST_PAGE = "http://localhost:5174/test.html";
// src/tabRegistry.ts
/**
* P0 的 tab 注册表：按 URL 判断哪些 tab 是「税局页面」。
* 真实税局入口带 :8443 端口，见 TaxPortalRegions.cs（etax.<省>.chinatax.gov.cn:8443/loginb/）。
* 本地测试页（含 #tax 视图）只在开发构建里算税局页，生产包不识别它。
*/
var TAX_URL_PATTERNS = [
	/^https:\/\/etax\.[^/:]+\.chinatax\.gov\.cn(:\d+)?\//,
	/^https:\/\/etax\.chinatax\.gov\.cn(:\d+)?\//,
	/^https:\/\/tpass\.[^/:]+\.chinatax\.gov\.cn(:\d+)?\//
];
TAX_URL_PATTERNS.push(new RegExp(`^${LOCAL_TEST_PAGE.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}`));
function isTaxPage(url) {
	if (!url) return false;
	return TAX_URL_PATTERNS.some((pattern) => pattern.test(url));
}
/**
* 找到第一个可用于取数的税局 tab。
* 关掉页面后 content script 随之销毁，所以 P0 只挑「还开着」的 tab；
* 自动打开新页面与 waiting_environment 状态是 P1 的内容。
*/
async function findTaxTab() {
	const candidates = (await chrome.tabs.query({})).filter((tab) => isTaxPage(tab.url) && tab.id !== void 0);
	return (candidates.find((tab) => tab.url?.includes("#tax")) ?? candidates[0])?.id ?? null;
}
/** 给目标 tab 派发任务；若是最后一个 tab，Chrome 会报错，交由调用方转成中文提示。 */
async function dispatchToTab(tabId, task) {
	await chrome.tabs.sendMessage(tabId, task);
}
// src/actions/probeDom.ts
/** 类型守卫：把 postMessage 带回的未知对象收窄成任务结果。 */
function isProbeResult(payload) {
	if (!payload || typeof payload !== "object") return false;
	const candidate = payload;
	return candidate.type === MESSAGE.result && typeof candidate.taskId === "string" && typeof candidate.ok === "boolean";
}
// src/actions/plainTake.ts
/**
* 读取目标 tab 的明文缓冲。
* @param tabId 税局标签页
* @param limit 最多返回几条（从最新的往前取）
*/
async function takePlainRows(tabId, limit = 6) {
	const empty = {
		installed: false,
		parseCalls: 0,
		big: 0,
		lastUrl: "",
		rows: []
	};
	try {
		const result = (await chrome.scripting.executeScript({
			target: { tabId },
			world: "MAIN",
			func: () => {
				const w = window;
				const P = w.__yuncaiPlain;
				if (!P) return {
					installed: false,
					parseCalls: 0,
					big: 0,
					lastUrl: "",
					rows: []
				};
				return {
					installed: true,
					parseCalls: P.parseCalls || 0,
					big: P.big || 0,
					lastUrl: String(w.__yuncaiLastUrl || "").slice(0, 180),
					hookError: P.hookError || "",
					rows: (P.rows || []).slice(-8)
				};
			}
		}))[0]?.result;
		if (!result) return empty;
		return {
			...result,
			rows: (result.rows || []).slice(-limit)
		};
	} catch {
		return empty;
	}
}
/**
* 把快照压成一行行摘要，便于塞进任务结果里回传给网页/后端。
* 报文正文只截前 4000 字符：验证「拿到的确实是税局业务数据」够用了，
* 完整报文留给后端解析器按需取。
*/
function summarizePlain(snapshot) {
	return {
		installed: snapshot.installed,
		parseCalls: snapshot.parseCalls,
		big: snapshot.big,
		lastUrl: snapshot.lastUrl,
		hookError: snapshot.hookError || void 0,
		rows: snapshot.rows.map((row) => ({
			url: row.url,
			len: row.len,
			count: row.count,
			keys: row.keys,
			head: row.body.slice(0, 4e3)
		}))
	};
}
// src/background.ts
/**
* background service worker：插件的总调度。
*
* P0：网页唤醒 → 找税局 tab → 注入 inject → 派任务 → 收结果回网页（自检模式）。
* P1：网页带一次性票据唤醒 → 票据换短期 token → poll 领任务 → 执行动作 → result 回传后端。
*     云财 JWT 始终留在网页侧，插件只拿票据与短期 token。
*
* 真机取数（hook fetch/XHR/JSON.parse 拿明文报文）要在税局环境验证，本轮 P1 用 probe
* 读 DOM 作为执行动作，验证的是「票据→token→任务→回传」这条通信链路是否打通。
*/
var seq = 0;
var nextTaskId = () => `p0-${Date.now()}-${++seq}`;
/** 收 content script 转发回来的结果，投给对应的等待者。 */
var waiters = /* @__PURE__ */ new Map();
chrome.runtime.onMessage.addListener((message, sender) => {
	if (message && typeof message === "object" && message.type === MESSAGE.installHook) {
		const tabId = sender.tab?.id;
		if (tabId !== void 0) installPlainHook(tabId);
		return false;
	}
	if (!isProbeResult(message)) return;
	const resolve = waiters.get(message.taskId);
	if (!resolve) return;
	waiters.delete(message.taskId);
	resolve(message);
});
/** 注册 MAIN world 内容脚本用的固定 id。 */
var PLAIN_HOOK_ID = "yuncai-plain-hook";
/**
* 把明文抓手注册成 document_start 的 MAIN world 内容脚本。
*
* 为什么要这么早：税局页面（尤其个税 ITS）的取数请求在导航后很快就发出去，
* 等任务到达再注入就晚了——明文已经解完并交给过 JSON.parse，抓手只能看到后续的。
* 注册成 MAIN world + document_start，钩子能赶在页面自己的脚本之前装上。
*
* 内核不支持 MAIN world 注册时（旧版本 Chromium）静默失败，
* 由 content script 的兜底请求在页面加载时补插。
*/
async function registerPlainHook() {
	const matches = chrome.runtime.getManifest().content_scripts?.[0]?.matches ?? [];
	if (matches.length === 0) return;
	try {
		if ((await chrome.scripting.getRegisteredContentScripts({ ids: [PLAIN_HOOK_ID] })).length > 0) await chrome.scripting.unregisterContentScripts({ ids: [PLAIN_HOOK_ID] });
		await chrome.scripting.registerContentScripts([{
			id: PLAIN_HOOK_ID,
			js: ["plainHook.js"],
			matches,
			runAt: "document_start",
			world: "MAIN",
			persistAcrossSessions: true
		}]);
	} catch (error) {
		console.warn("[云财] MAIN world 内容脚本注册失败，改由 content script 兜底注入：", error);
	}
}
/** 往指定 tab 的主世界插一次明文抓手（脚本内部有幂等守卫，重复调用无副作用）。 */
async function installPlainHook(tabId) {
	try {
		await chrome.scripting.executeScript({
			target: { tabId },
			world: "MAIN",
			files: ["plainHook.js"]
		});
	} catch (error) {
		console.warn("[云财] 明文抓手注入失败：", error);
	}
}
chrome.runtime.onInstalled.addListener(() => {
	registerPlainHook();
});
chrome.runtime.onStartup.addListener(() => {
	registerPlainHook();
});
registerPlainHook();
/** 网页通过 externally_connectable 直接唤醒插件，不走轮询。 */
chrome.runtime.onMessageExternal.addListener((message, _sender, sendResponse) => {
	if (!message || typeof message !== "object") return false;
	const request = message;
	if (request.type === MESSAGE.start) {
		runSession(message).then(sendResponse).catch((error) => sendResponse({
			ok: false,
			error: error instanceof Error ? error.message : String(error)
		}));
		return true;
	}
	if (request.type === MESSAGE.probe) {
		runProbe(message.selector ?? "body").then(sendResponse).catch((error) => sendResponse({
			ok: false,
			error: error instanceof Error ? error.message : String(error)
		}));
		return true;
	}
	return false;
});
/**
* 弹窗（扩展内部页面）用 chrome.runtime.sendMessage 走这个通道。
* 与 onMessageExternal（网页唤醒）分开：弹窗要代网页做换票据/建任务，会短暂持有 JWT，
* 但只在本次消息的内存里，绝不写 storage、不缓存；票据换到 token 后仍按原链路办事。
*/
chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
	if (!message || typeof message !== "object") return false;
	const request = message;
	if (request.type === MESSAGE.popupStatus) {
		popupStatus(request).then(sendResponse).catch((error) => sendResponse({
			extensionId: chrome.runtime.id,
			backendHealthy: false,
			session: null,
			taxTabCount: 0,
			error: errorText(error)
		}));
		return true;
	}
	if (request.type === MESSAGE.popupStart) {
		popupStart(request).then(sendResponse).catch((error) => sendResponse({
			ok: false,
			error: errorText(error)
		}));
		return true;
	}
	if (request.type === MESSAGE.popupHistory) {
		popupHistory(request).then(sendResponse).catch((error) => sendResponse({
			tasks: [],
			error: errorText(error)
		}));
		return true;
	}
	if (request.type === MESSAGE.popupClear) {
		clearCachedToken().then(() => sendResponse({ ok: true })).catch((error) => sendResponse({
			ok: false,
			error: errorText(error)
		}));
		return true;
	}
	return false;
});
/** 弹窗「连接与环境状态」：后端健康、当前会话归属、税局 tab 数。 */
async function popupStatus(request) {
	const baseUrl = (request.baseUrl || "http://localhost:5271").replace(/\/$/, "");
	const [healthy, session, tabs] = await Promise.all([
		checkHealth(baseUrl),
		getCachedToken(),
		chrome.tabs.query({})
	]);
	const taxTabCount = tabs.filter((tab) => isTaxPage(tab.url)).length;
	return {
		extensionId: chrome.runtime.id,
		backendHealthy: healthy,
		session: session ? {
			accountSetId: session.accountSetId,
			userId: session.userId,
			expiresAt: session.expiresAt
		} : null,
		taxTabCount
	};
}
/** 弹窗「一键发起取数」：换票据 → 建任务 → 复用 P1 链路 → 回查终态原始报文。 */
async function popupStart(request) {
	const baseUrl = (request.baseUrl || "http://localhost:5271").replace(/\/$/, "");
	if (!request.jwt) return {
		ok: false,
		error: "请填入云财登录 JWT。"
	};
	if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(request.accountSetId)) return {
		ok: false,
		error: "账套 ID 格式不正确。"
	};
	const extensionId = request.extensionId || chrome.runtime.id;
	const ticket = await issueTicket(baseUrl, request.accountSetId, request.jwt, extensionId);
	const created = await createTask(baseUrl, request.accountSetId, request.jwt, 1, JSON.stringify({ selector: request.selector || "body" }));
	const run = await runSession({
		type: MESSAGE.start,
		baseUrl,
		ticket: ticket.ticket,
		extensionId,
		selector: request.selector
	});
	if (!run.ok) return {
		ok: false,
		error: run.error
	};
	let status;
	for (let i = 0; i < 20; i++) {
		status = await getTaskStatus(baseUrl, request.accountSetId, request.jwt, created.taskId);
		if ([
			"succeeded",
			"failed",
			"needs_human"
		].includes(status.status)) break;
		await new Promise((resolve) => setTimeout(resolve, 300));
	}
	return {
		ok: status?.status === "succeeded",
		processed: run.processed,
		taskId: created.taskId,
		status: status?.status,
		resultJson: status?.resultJson ?? void 0,
		suggestion: status?.suggestion ?? void 0
	};
}
/** 弹窗「任务历史与结果」：没有会话时给出提示，让弹窗引导用户先发起一次取数。 */
async function popupHistory(request) {
	const baseUrl = (request.baseUrl || "http://localhost:5271").replace(/\/$/, "");
	const session = await getCachedToken();
	if (!session) return {
		tasks: [],
		error: "暂无插件会话，请先在云财网页或本弹窗发起一次取数。"
	};
	return { tasks: await listTasks(baseUrl, session.token, 20) };
}
/** P1 主链路：票据换 token → 领任务 → 逐个执行 → 回传结果。 */
async function runSession(request) {
	const baseUrl = (request.baseUrl ?? "http://localhost:5271").replace(/\/$/, "");
	if (!request.ticket) return {
		ok: false,
		error: "缺少一次性票据，请在网页上重新发起。"
	};
	let session;
	try {
		session = await exchangeTicket(baseUrl, request.ticket, request.extensionId);
	} catch (error) {
		const cached = await getCachedToken();
		if (!cached) return {
			ok: false,
			error: `票据兑换失败：${errorText(error)}`
		};
		session = cached;
	}
	const tasks = await pollTasks(baseUrl, session.token, 5);
	if (tasks.length === 0) return {
		ok: true,
		processed: 0
	};
	let processed = 0;
	for (const task of tasks) try {
		await reportProgress(baseUrl, session.token, task.taskId, "插件已领取，准备读取税局页面");
		const probe = await executeTask(task, request.selector);
		if (probe.ok) {
			const plain = await takePlainRowsForTaxTab();
			await submitResult(baseUrl, task.taskId, {
				token: session.token,
				idempotencyKey: task.idempotencyKey,
				success: true,
				resultJson: JSON.stringify({
					kind: task.kind,
					title: probe.title,
					text: probe.text,
					url: probe.url,
					plain: summarizePlain(plain)
				})
			});
		} else await submitResult(baseUrl, task.taskId, {
			token: session.token,
			idempotencyKey: task.idempotencyKey,
			success: false,
			suggestion: probe.error ?? "取数失败"
		});
		processed += 1;
	} catch (error) {
		try {
			await submitResult(baseUrl, task.taskId, {
				token: session.token,
				idempotencyKey: task.idempotencyKey,
				success: false,
				suggestion: errorText(error)
			});
		} catch {}
	}
	return {
		ok: true,
		processed
	};
}
/** 找到税局 tab 并读它的明文缓冲；找不到 tab 就返回空快照。 */
async function takePlainRowsForTaxTab() {
	const tabId = await findTaxTab();
	if (tabId === null) return {
		installed: false,
		parseCalls: 0,
		big: 0,
		lastUrl: "",
		rows: []
	};
	return takePlainRows(tabId);
}
/** 执行一条任务：解析 payload 里的选择器，走 P0 的注入读取流程。 */
async function executeTask(task, fallbackSelector) {
	let selector = fallbackSelector ?? "body";
	try {
		const parsed = JSON.parse(task.payload);
		if (parsed.selector) selector = parsed.selector;
	} catch {}
	return runProbeInternal(selector);
}
/** P0 自检入口：直接读 DOM 回给网页，不经过后端。 */
async function runProbe(selector) {
	const result = await runProbeInternal(selector);
	return {
		ok: result.ok,
		taskId: result.taskId,
		title: result.title,
		text: result.text,
		url: result.url,
		error: result.error
	};
}
async function runProbeInternal(selector) {
	const tabId = await findTaxTab();
	if (tabId === null) return {
		type: MESSAGE.result,
		taskId: `err-${Date.now()}`,
		ok: false,
		title: "",
		text: "",
		url: "",
		error: `没有打开的税局页面。请先打开税局页面，或用 ${LOCAL_TEST_PAGE} 发起自检。`
	};
	const taskId = nextTaskId();
	const resultPromise = new Promise((resolve) => waiters.set(taskId, resolve));
	await installPlainHook(tabId);
	await chrome.scripting.executeScript({
		target: { tabId },
		world: "MAIN",
		files: ["inject.js"]
	});
	await dispatchToTab(tabId, {
		type: MESSAGE.dispatch,
		taskId,
		selector
	});
	const timeout = new Promise((_, reject) => setTimeout(() => {
		waiters.delete(taskId);
		reject(/* @__PURE__ */ new Error("等待税局页面回传超时（10 秒）。"));
	}, 1e4));
	return Promise.race([resultPromise, timeout]);
}
function errorText(error) {
	return error instanceof Error ? error.message : String(error);
}
