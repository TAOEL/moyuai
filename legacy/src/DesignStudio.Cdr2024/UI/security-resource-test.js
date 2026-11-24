(() => {
  "use strict";

  const result = document.getElementById("probeResult");
  const probe = document.getElementById("externalProbe");
  const target = `https://example.com/favicon.ico?ds=${Date.now()}`;

  const timer = setTimeout(() => {
    result.textContent = "4 秒内无明确结果；请查看宿主日志 webview.security。";
  }, 4000);

  probe.addEventListener("load", () => {
    clearTimeout(timer);
    result.textContent = "外部资源被允许加载；不符合预期。";
  });
  probe.addEventListener("error", () => {
    clearTimeout(timer);
    result.textContent = "外部资源请求失败；预期为 WebResourceRequested 返回 403。";
  });

  probe.src = target;

  document.getElementById("back").addEventListener("click", () => {
    window.location.href = "index.html";
  });
})();
