(function() {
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
	/** postMessage 的 source 标记，避免和页面自身的消息混淆。 */
	var POST_SOURCE = "yuncai-extension-bridge";
	// src/bridge.ts
	/**
	* content script（isolated world） ↔ inject（MAIN world）的 postMessage 桥。
	* MAIN world 的 hook 拿到报文后 postMessage 到 window，content script 在这里收，
	* 再用 chrome.runtime.sendMessage 转给 background。P0 只有一条读取任务，
	* 但桥的形状按 P1 多任务复用设计：带 taskId、带 source 标记。
	*/
	function onFromInject(handler) {
		window.addEventListener("message", (event) => {
			if (event.source !== window) return;
			const data = event.data;
			if (data?.source !== "yuncai-extension-bridge") return;
			handler(data.payload);
		});
	}
	/** content script 主动给 MAIN world 下指令。 */
	function postToInject(payload) {
		window.postMessage({
			source: POST_SOURCE,
			payload
		}, "*");
	}
	// src/actions/probeDom.ts
	/** 类型守卫：把 postMessage 带回的未知对象收窄成任务结果。 */
	function isProbeResult(payload) {
		if (!payload || typeof payload !== "object") return false;
		const candidate = payload;
		return candidate.type === MESSAGE.result && typeof candidate.taskId === "string" && typeof candidate.ok === "boolean";
	}
	// src/content.ts
	/**
	* content script：运行在税局页面的 isolated world。
	* 它本身不碰页面 DOM，只做三件事：
	*   1. 收 background 派来的任务，postMessage 转发给 MAIN world 的 inject；
	*   2. 收 inject 回传的结果，用 chrome.runtime.sendMessage 转给 background；
	*   3. 页面一加载就请 background 把「明文抓手」插进主世界——页面脚本随时可能取数，
	*      抓手晚一步就抓不到刚解出来的那份明文。
	*/
	onFromInject((payload) => {
		if (!isProbeResult(payload)) return;
		chrome.runtime.sendMessage(payload);
	});
	chrome.runtime.onMessage.addListener((message) => {
		if (!message || typeof message !== "object") return;
		const dispatch = message;
		if (dispatch.type !== MESSAGE.dispatch) return;
		postToInject(dispatch);
	});
	chrome.runtime.sendMessage({ type: MESSAGE.installHook }).catch(() => {});
})();
