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
	// src/inject.ts
	/**
	* MAIN world 注入脚本：真正读页面 DOM 的地方。
	* 编译成 IIFE 后由 background 用 chrome.scripting.executeScript({ world: 'MAIN' }) 注入。
	* P0 只做「读一段 DOM 文本」验证链路；P1 在这里挂 fetch / XHR / JSON.parse 的 hook，
	* 拿税局页面解密后的明文报文，形式与这里完全一致：postMessage 出 window 给 content script。
	*/
	if (!window.__yuncaiInjected) {
		window.__yuncaiInjected = true;
		window.addEventListener("message", (event) => {
			if (event.source !== window) return;
			const data = event.data;
			if (data?.source !== "yuncai-extension-bridge") return;
			if (data.payload?.type !== MESSAGE.dispatch) return;
			const { taskId, selector } = data.payload;
			let result;
			try {
				const element = document.querySelector(selector || "body");
				result = {
					type: MESSAGE.result,
					taskId,
					ok: true,
					title: document.title,
					text: (element?.textContent ?? "").trim().slice(0, 2e3),
					url: location.href
				};
			} catch (error) {
				result = {
					type: MESSAGE.result,
					taskId,
					ok: false,
					title: document.title,
					text: "",
					url: location.href,
					error: error instanceof Error ? error.message : String(error)
				};
			}
			window.postMessage({
				source: POST_SOURCE,
				payload: result
			}, "*");
		});
	}
})();
