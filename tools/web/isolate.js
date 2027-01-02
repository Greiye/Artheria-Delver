// The game's threads need two headers, Cross-Origin-Opener-Policy and Cross-Origin-Embedder-Policy. itch.io sends them when
// "SharedArrayBuffer support" is ticked. Without it the game can't run inside itch.io's frame, but it can in a tab of its own,
// where this file, as the page's service worker, adds them.
if (typeof document === "undefined") {
	self.oninstall = () => self.skipWaiting();
	self.onactivate = e => e.waitUntil(self.clients.claim());
	self.onfetch = e => {
		if (!e.request.url.startsWith(self.location.origin)) return;
		e.respondWith(fetch(e.request).then(r => {
			if (!r.status) return r;
			const headers = new Headers(r.headers);
			headers.set("Cross-Origin-Opener-Policy", "same-origin");
			headers.set("Cross-Origin-Embedder-Policy", "require-corp");
			return new Response(r.body, { status: r.status, statusText: r.statusText, headers });
		}));
	};
} else if (!window.crossOriginIsolated) {
	const cover = (text, click) => addEventListener("DOMContentLoaded", () => {
		const b = document.createElement("button");
		b.textContent = text; b.onclick = click;
		b.style.cssText = "position:fixed;inset:0;width:100%;height:100%;z-index:99;border:0;background:#14161a;color:#eee;font:600 24px sans-serif;cursor:pointer";
		document.body.append(b);
	});
	if (window.top !== window) cover("Play in a new tab", () => open(location.href, "_blank", "noopener"));
	else if (navigator.serviceWorker && !sessionStorage.isolated) {
		cover("Loading...");
		navigator.serviceWorker.register("isolate.js").then(() => navigator.serviceWorker.ready).then(() => { sessionStorage.isolated = 1; location.reload(); });
	}
} else sessionStorage.removeItem("isolated");
