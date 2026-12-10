(function() {
	// src/actions/plainHook.ts
	if (!window.__yuncaiPlain) {
		const P = {
			rows: [],
			parseCalls: 0,
			big: 0,
			installedAt: Date.now()
		};
		window.__yuncaiPlain = P;
		const raw = JSON.parse;
		/**
		* 记一条明文报文。text 是报文原文。
		* 门槛：长度 ≥120、首字符是 { 或 [、总长 ≤60000 —— 滤掉配置项、埋点这类小报文。
		*/
		const noteText = (url, text) => {
			P.parseCalls += 1;
			if (typeof text !== "string" || text.length < 120) return;
			const c = text.charAt(0);
			if (c !== "{" && c !== "[") return;
			P.big += 1;
			if (text.length > 6e4) return;
			let keys = null;
			let count = null;
			try {
				const v = raw(text);
				if (Array.isArray(v)) {
					count = v.length;
					keys = v.length > 0 && v[0] && typeof v[0] === "object" ? Object.keys(v[0]).slice(0, 40) : [];
				} else if (v && typeof v === "object") keys = Object.keys(v).slice(0, 40);
			} catch {
				return;
			}
			pushRow(url, text.length, count, keys, text);
		};
		/**
		* 记一条已经是对象的报文。
		*
		* 为什么需要这条：现代 Chromium 的 `Response.json()` 与 XHR 的 `responseType='json'`
		* **不走 JS 可见的 JSON.parse**——它们在 C++ 层自己解析，页面里 hook JSON.parse
		* 完全拦不到。实测过：`await r.json()` 之后 parseCalls 纹丝不动，
		* 而 `JSON.parse(await r.text())` 才会被记上。
		* 页面用哪种写法全看它自己，所以两条路都得堵。
		*/
		const noteObject = (url, value) => {
			if (value === null || typeof value !== "object") return;
			let text;
			try {
				text = JSON.stringify(value);
			} catch {
				return;
			}
			if (!text || text.length < 120) return;
			P.big += 1;
			if (text.length > 6e4) return;
			const count = Array.isArray(value) ? value.length : null;
			const keys = Array.isArray(value) ? value.length > 0 && value[0] && typeof value[0] === "object" ? Object.keys(value[0]).slice(0, 40) : [] : Object.keys(value).slice(0, 40);
			pushRow(url, text.length, count, keys, text);
		};
		function pushRow(url, len, count, keys, body) {
			P.rows.push({
				url: String(url || "").slice(0, 180),
				at: Date.now(),
				len,
				count,
				keys,
				body
			});
			if (P.rows.length > 16) P.rows.shift();
		}
		try {
			const XP = XMLHttpRequest.prototype;
			const open = XP.open;
			const send = XP.send;
			XP.open = function(method, url) {
				try {
					this.__yuncaiUrl = String(url);
				} catch {}
				return open.apply(this, arguments);
			};
			XP.send = function() {
				try {
					this.addEventListener("load", () => {
						const self = this;
						window.__yuncaiLastUrl = self.__yuncaiUrl;
						try {
							if (this.responseType === "json" && this.response && typeof this.response === "object") noteObject(self.__yuncaiUrl || "", this.response);
						} catch {}
					});
				} catch {}
				return send.apply(this, arguments);
			};
		} catch (e) {
			P.hookError = "xhr:" + String(e).slice(0, 120);
		}
		try {
			if (typeof window.fetch === "function") {
				const f = window.fetch;
				window.fetch = function(input) {
					try {
						const u = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
						if (u) window.__yuncaiNextUrl = String(u);
					} catch {}
					return f.apply(this, arguments).then((r) => {
						try {
							window.__yuncaiLastUrl = window.__yuncaiNextUrl || window.__yuncaiLastUrl;
						} catch {}
						return r;
					});
				};
			}
		} catch (e) {
			P.hookError = (P.hookError || "") + " fetch:" + String(e).slice(0, 120);
		}
		try {
			if (typeof Response !== "undefined" && Response.prototype) {
				const origJson = Response.prototype.json;
				Response.prototype.json = function() {
					const p = origJson.apply(this, arguments);
					p.then((v) => {
						try {
							noteObject(window.__yuncaiLastUrl || "", v);
						} catch {}
					}, () => {});
					return p;
				};
			}
		} catch (e) {
			P.hookError = (P.hookError || "") + " responseJson:" + String(e).slice(0, 120);
		}
		JSON.parse = function(text) {
			const v = raw.apply(this, arguments);
			try {
				noteText(window.__yuncaiLastUrl || "", text);
			} catch {}
			return v;
		};
	}
})();
