/*
 * Admin 运维控制台的前端逻辑（原生 ES 模块，零依赖）。
 * 安全约定：令牌只存在 HttpOnly Cookie 里，这里只保留 CSRF token；
 * CSRF 存在 sessionStorage 是为了刷新页面不必重新登录，关掉标签页即失效。
 */
const state = {
  csrf: sessionStorage.getItem("ds_admin_csrf") || null,
  permissions: [],
  principal: null,
};

const el = (id) => document.getElementById(id);

function esc(value) {
  return String(value == null ? "" : value).replace(/[&<>"']/g, (c) => {
    return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
  });
}

function fmtTime(value) {
  if (!value) return "—";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleString("zh-CN", { hour12: false });
}

function fmtSize(bytes) {
  const value = Number(bytes);
  if (!Number.isFinite(value) || value <= 0) return "—";
  if (value < 1024) return value + " B";
  if (value < 1024 * 1024) return (value / 1024).toFixed(1) + " KB";
  return (value / 1024 / 1024).toFixed(2) + " MB";
}

let toastTimer = null;
function toast(message, bad = false) {
  const node = el("toast");
  node.textContent = message;
  node.classList.toggle("bad", bad);
  node.hidden = false;
  if (toastTimer) clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    node.hidden = true;
  }, 4000);
}

async function api(method, path, body) {
  const init = { method, credentials: "same-origin", headers: { accept: "application/json" } };
  if (body !== undefined) {
    init.headers["content-type"] = "application/json";
    init.body = JSON.stringify(body);
  }
  if (method !== "GET" && state.csrf) init.headers["x-csrf-token"] = state.csrf;
  const response = await fetch(path, init);
  const text = await response.text();
  let data = null;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch (error) {
      data = null;
    }
  }
  if (!response.ok) {
    const info = (data && data.error) || {};
    const failure = new Error(info.message || "HTTP " + response.status);
    failure.code = info.code || "HTTP_" + response.status;
    throw failure;
  }
  return data;
}

function showLogin(message) {
  el("console-view").hidden = true;
  el("session").hidden = true;
  el("login-view").hidden = false;
  const error = el("login-error");
  if (message) {
    error.textContent = message;
    error.hidden = false;
  } else {
    error.hidden = true;
  }
}

function showConsole() {
  el("login-view").hidden = true;
  el("session").hidden = false;
  el("console-view").hidden = false;
  const who = state.principal
    ? state.principal.displayName + " · " + state.principal.email
    : "已登录";
  el("session-who").textContent = who;
}

function handleAuthFailure(error) {
  const code = error && error.code ? error.code : "";
  if (["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"].includes(code)) {
    if (String(error.message || "").includes("step-up")) return false;
    state.csrf = null;
    sessionStorage.removeItem("ds_admin_csrf");
    showLogin("登录状态已失效（" + code + "），请重新登录。");
    return true;
  }
  return false;
}

/* ---------- 登录 / 会话 ---------- */

async function doLogin() {
  const button = el("btn-login");
  const error = el("login-error");
  error.hidden = true;
  button.disabled = true;
  try {
    const result = await api("POST", "/admin/bff/login", {
      email: el("login-email").value.trim(),
      password: el("login-password").value,
      totp: el("login-totp").value.trim(),
    });
    state.csrf = result.csrfToken;
    sessionStorage.setItem("ds_admin_csrf", state.csrf);
    state.principal = result.principal || null;
    el("login-password").value = "";
    el("login-totp").value = "";
    await restoreMe();
    showConsole();
    await Promise.all([loadReleases(), loadAnnouncements(), loadFeedback()]);
    toast("登录成功");
  } catch (failure) {
    error.textContent = failure.code + " · " + failure.message;
    error.hidden = false;
  } finally {
    button.disabled = false;
  }
}

async function restoreMe() {
  const me = await api("GET", "/admin/me");
  state.principal = me.principal;
  state.permissions = me.permissions || [];
  return me;
}

async function doLogout() {
  try {
    await api("POST", "/admin/bff/logout");
  } catch (error) {
    // 退出失败也要清本地状态，避免把失效令牌留在界面上。
  }
  state.csrf = null;
  state.permissions = [];
  state.principal = null;
  sessionStorage.removeItem("ds_admin_csrf");
  showLogin("已退出。");
}

/* ---------- step-up ---------- */

let stepUpResolve = null;

function askTotp() {
  return new Promise((resolve) => {
    stepUpResolve = resolve;
    el("stepup-totp").value = "";
    el("stepup-error").hidden = true;
    const dialog = el("stepup-dialog");
    if (typeof dialog.showModal === "function") dialog.showModal();
    else dialog.setAttribute("open", "");
    el("stepup-totp").focus();
  });
}

function closeStepUp(value) {
  const dialog = el("stepup-dialog");
  if (typeof dialog.close === "function") dialog.close();
  else dialog.removeAttribute("open");
  if (stepUpResolve) {
    const resolve = stepUpResolve;
    stepUpResolve = null;
    resolve(value);
  }
}

async function confirmStepUp() {
  const totp = el("stepup-totp").value.trim();
  const error = el("stepup-error");
  if (!/^\d{6}$/.test(totp)) {
    error.textContent = "需要 6 位数字。";
    error.hidden = false;
    return;
  }
  try {
    await api("POST", "/admin/auth/step-up", { totp });
    closeStepUp(totp);
    toast("TOTP 验证通过");
  } catch (failure) {
    error.textContent = failure.code + " · " + failure.message;
    error.hidden = false;
  }
}

/*
 * 敏感操作统一走这里：先直接试，服务端说需要 step-up 才弹窗验证，再重试一次。
 * 不提前让所有人验证，是因为浏览清单等只读动作不该付这个代价。
 */
async function withStepUp(action) {
  try {
    return await action();
  } catch (failure) {
    const wantsStepUp = String(failure.message || "").includes("step-up");
    if (!wantsStepUp) {
      handleAuthFailure(failure);
      throw failure;
    }
    const totp = await askTotp();
    if (!totp) throw failure;
    return action();
  }
}

/* ---------- 版本 ---------- */

function releaseFilterQuery() {
  const params = new URLSearchParams();
  const channel = el("rel-filter-channel").value.trim();
  const status = el("rel-filter-status").value;
  if (channel) params.set("channel", channel);
  if (status) params.set("status", status);
  return params.toString();
}

async function loadReleases() {
  const body = el("releases-body");
  body.innerHTML = '<tr><td colspan="8" class="empty">加载中…</td></tr>';
  try {
    const data = await api("GET", "/admin/ops/releases?" + releaseFilterQuery());
    const items = data.items || [];
    if (!items.length) {
      body.innerHTML = '<tr><td colspan="8" class="empty">暂无版本</td></tr>';
      return;
    }
    body.innerHTML = items
      .map((item) => {
        const pill =
          item.status === "published"
            ? '<span class="pill ok">已发布</span>'
            : '<span class="pill off">已撤回</span>';
        const action =
          item.status === "published"
            ? '<button class="ghost" type="button" data-withdraw="' +
              esc(item.version) +
              '" data-channel="' +
              esc(item.channel) +
              '" data-product="' +
              esc(item.productId) +
              '">撤回</button>'
            : "";
        return (
          "<tr><td>" +
          esc(item.channel) +
          " / " +
          esc(item.version) +
          "</td><td>" +
          esc(item.minHostVersion) +
          "</td><td>" +
          esc(item.minBridgeVersion) +
          "</td><td>" +
          esc(fmtSize(item.sizeBytes)) +
          '</td><td class="mono">' +
          esc(String(item.sha256 || "").slice(0, 12)) +
          "</td><td>" +
          pill +
          "</td><td>" +
          esc(fmtTime(item.publishedAt)) +
          '</td><td class="actions">' +
          action +
          "</td></tr>"
        );
      })
      .join("");
  } catch (failure) {
    if (handleAuthFailure(failure)) return;
    body.innerHTML =
      '<tr><td colspan="8" class="empty">加载失败：' + esc(failure.message) + "</td></tr>";
  }
}

async function submitRelease(event) {
  event.preventDefault();
  const form = event.target;
  const value = (name) => (form.elements[name] ? String(form.elements[name].value).trim() : "");
  const body = {
    productId: value("productId"),
    channel: value("channel") || "stable",
    version: value("version"),
    minHostVersion: value("minHostVersion"),
    minBridgeVersion: value("minBridgeVersion"),
    sha256: value("sha256"),
    sizeBytes: Number(value("sizeBytes")),
    downloadUrl: value("downloadUrl"),
    reason: value("reason"),
  };
  const notes = value("notes");
  if (notes) body.notes = notes;
  const button = form.querySelector("button[type=submit]");
  button.disabled = true;
  try {
    const created = await withStepUp(() => api("POST", "/admin/ops/releases", body));
    toast("已发布 " + created.channel + "/" + created.version);
    form.reset();
    form.elements["productId"].value = "prod_designstudio";
    await loadReleases();
  } catch (failure) {
    if (!handleAuthFailure(failure)) toast(failure.code + " · " + failure.message, true);
  } finally {
    button.disabled = false;
  }
}

async function withdrawRelease(version, channel, productId) {
  const reason = el("rel-reason").value.trim();
  if (!reason) {
    toast("请先在“操作原因”里写明撤回原因（审计要用）", true);
    el("rel-reason").focus();
    return;
  }
  try {
    await withStepUp(() =>
      api("POST", "/admin/ops/releases/" + encodeURIComponent(version) + "/withdraw", {
        productId,
        channel,
        reason,
      }),
    );
    toast("已撤回 " + channel + "/" + version);
    await loadReleases();
  } catch (failure) {
    if (!handleAuthFailure(failure)) toast(failure.code + " · " + failure.message, true);
  }
}

/* ---------- 公告 ---------- */

async function loadAnnouncements() {
  const body = el("announcements-body");
  body.innerHTML = '<tr><td colspan="7" class="empty">加载中…</td></tr>';
  const status = el("ann-filter-status").value;
  try {
    const path = "/admin/ops/announcements" + (status ? "?status=" + encodeURIComponent(status) : "");
    const data = await api("GET", path);
    const items = data.items || [];
    if (!items.length) {
      body.innerHTML = '<tr><td colspan="7" class="empty">暂无公告</td></tr>';
      return;
    }
    body.innerHTML = items
      .map((item) => {
        const pill =
          item.status === "active"
            ? '<span class="pill ok">生效中</span>'
            : '<span class="pill off">已下架</span>';
        const action =
          item.status === "active"
            ? '<button class="ghost" type="button" data-retire="' +
              esc(item.announcementId) +
              '" data-product="' +
              esc(item.productId || "prod_designstudio") +
              '">下架</button>'
            : "";
        return (
          "<tr><td>" +
          esc(item.title) +
          "</td><td>" +
          esc(item.level) +
          "</td><td>" +
          (item.dismissible ? "是" : "否") +
          "</td><td>" +
          esc(fmtTime(item.startsAt)) +
          "</td><td>" +
          esc(item.endsAt ? fmtTime(item.endsAt) : "长期") +
          "</td><td>" +
          pill +
          '</td><td class="actions">' +
          action +
          "</td></tr>"
        );
      })
      .join("");
  } catch (failure) {
    if (handleAuthFailure(failure)) return;
    body.innerHTML =
      '<tr><td colspan="7" class="empty">加载失败：' + esc(failure.message) + "</td></tr>";
  }
}

async function submitAnnouncement(event) {
  event.preventDefault();
  const form = event.target;
  const value = (name) => (form.elements[name] ? String(form.elements[name].value).trim() : "");
  const body = {
    productId: value("productId"),
    title: value("title"),
    body: value("body"),
    level: value("level"),
    dismissible: Boolean(form.elements["dismissible"].checked),
    reason: value("reason"),
  };
  const startsAt = value("startsAt");
  const endsAt = value("endsAt");
  if (startsAt) body.startsAt = startsAt;
  if (endsAt) body.endsAt = endsAt;
  const button = form.querySelector("button[type=submit]");
  button.disabled = true;
  try {
    const created = await withStepUp(() => api("POST", "/admin/ops/announcements", body));
    toast("已发布公告：" + created.title);
    form.reset();
    form.elements["productId"].value = "prod_designstudio";
    form.elements["dismissible"].checked = true;
    await loadAnnouncements();
  } catch (failure) {
    if (!handleAuthFailure(failure)) toast(failure.code + " · " + failure.message, true);
  } finally {
    button.disabled = false;
  }
}

async function retireAnnouncement(announcementId, productId) {
  const reason = el("ann-reason").value.trim();
  if (!reason) {
    toast("请先在“操作原因”里写下架原因（审计要用）", true);
    el("ann-reason").focus();
    return;
  }
  try {
    await withStepUp(() =>
      api("POST", "/admin/ops/announcements/" + encodeURIComponent(announcementId) + "/retire", {
        productId,
        reason,
      }),
    );
    toast("已下架公告");
    await loadAnnouncements();
  } catch (failure) {
    if (!handleAuthFailure(failure)) toast(failure.code + " · " + failure.message, true);
  }
}

/* ---------- 反馈 ---------- */

async function loadFeedback() {
  const body = el("feedback-body");
  body.innerHTML = '<tr><td colspan="6" class="empty">加载中…</td></tr>';
  const params = new URLSearchParams();
  const status = el("fb-filter-status").value;
  const category = el("fb-filter-category").value;
  if (status) params.set("status", status);
  if (category) params.set("category", category);
  try {
    const data = await api("GET", "/admin/ops/feedback?" + params.toString());
    const items = data.items || [];
    const badge = el("feedback-badge");
    badge.textContent = String(data.openCount == null ? "" : data.openCount);
    badge.classList.toggle("on", Number(data.openCount) > 0);
    if (!items.length) {
      body.innerHTML = '<tr><td colspan="6" class="empty">暂无反馈</td></tr>';
      return;
    }
    body.innerHTML = items
      .map((item) => {
        const pill =
          item.status === "open"
            ? '<span class="pill off">未处理</span>'
            : '<span class="pill ok">已关闭</span>';
        const action =
          item.status === "open"
            ? '<button class="ghost" type="button" data-close="' +
              esc(item.feedbackId) +
              '">关闭</button>'
            : "";
        return (
          "<tr><td>" +
          esc(fmtTime(item.createdAt)) +
          "</td><td>" +
          esc(item.category) +
          '</td><td class="mono">' +
          esc((item.host || "—") + " / " + (item.hostVersion || "—")) +
          "</td><td>" +
          pill +
          '</td><td class="message">' +
          esc(item.message) +
          '</td><td class="actions">' +
          action +
          "</td></tr>"
        );
      })
      .join("");
  } catch (failure) {
    if (handleAuthFailure(failure)) return;
    body.innerHTML =
      '<tr><td colspan="6" class="empty">加载失败：' + esc(failure.message) + "</td></tr>";
  }
}

async function closeFeedback(feedbackId) {
  const reason = el("fb-reason").value.trim();
  if (!reason) {
    toast("请先在“操作原因”里写明关闭原因（审计要用）", true);
    el("fb-reason").focus();
    return;
  }
  try {
    // 服务端把关闭反馈当敏感写操作（要求 5 分钟内验过 TOTP），这里必须走 withStepUp，
    // 否则第一次点只会看到 403，用户还得自己想办法重新验证。
    await withStepUp(() =>
      api("POST", "/admin/ops/feedback/" + encodeURIComponent(feedbackId) + "/close", { reason }),
    );
    toast("已关闭反馈");
    await loadFeedback();
  } catch (failure) {
    if (!handleAuthFailure(failure)) toast(failure.code + " · " + failure.message, true);
  }
}

/* ---------- 事件绑定与启动 ---------- */

function activateTab(name) {
  for (const button of el("tabs").querySelectorAll("button")) {
    button.classList.toggle("active", button.dataset.tab === name);
  }
  for (const panel of document.querySelectorAll(".panel")) {
    panel.hidden = panel.dataset.panel !== name;
  }
}

function bindEvents() {
  el("btn-login").addEventListener("click", doLogin);
  el("login-password").addEventListener("keydown", (event) => {
    if (event.key === "Enter") doLogin();
  });
  el("login-totp").addEventListener("keydown", (event) => {
    if (event.key === "Enter") doLogin();
  });
  el("btn-logout").addEventListener("click", doLogout);
  el("btn-stepup").addEventListener("click", () => askTotp());
  el("btn-stepup-cancel").addEventListener("click", () => closeStepUp(null));
  el("btn-stepup-confirm").addEventListener("click", confirmStepUp);
  el("stepup-totp").addEventListener("keydown", (event) => {
    if (event.key === "Enter") confirmStepUp();
  });

  el("tabs").addEventListener("click", (event) => {
    const button = event.target.closest("button[data-tab]");
    if (!button) return;
    activateTab(button.dataset.tab);
  });

  el("btn-reload-releases").addEventListener("click", loadReleases);
  el("btn-reload-announcements").addEventListener("click", loadAnnouncements);
  el("btn-reload-feedback").addEventListener("click", loadFeedback);
  el("rel-filter-status").addEventListener("change", loadReleases);
  el("ann-filter-status").addEventListener("change", loadAnnouncements);
  el("fb-filter-status").addEventListener("change", loadFeedback);
  el("fb-filter-category").addEventListener("change", loadFeedback);

  el("release-form").addEventListener("submit", submitRelease);
  el("announcement-form").addEventListener("submit", submitAnnouncement);

  el("releases-body").addEventListener("click", (event) => {
    const button = event.target.closest("button[data-withdraw]");
    if (!button) return;
    withdrawRelease(button.dataset.withdraw, button.dataset.channel, button.dataset.product);
  });

  el("announcements-body").addEventListener("click", (event) => {
    const button = event.target.closest("button[data-retire]");
    if (!button) return;
    retireAnnouncement(button.dataset.retire, button.dataset.product);
  });

  el("feedback-body").addEventListener("click", (event) => {
    const button = event.target.closest("button[data-close]");
    if (!button) return;
    closeFeedback(button.dataset.close);
  });
}

async function boot() {
  bindEvents();
  if (!state.csrf) {
    showLogin();
    return;
  }
  try {
    await restoreMe();
    showConsole();
    activateTab("releases");
    await Promise.all([loadReleases(), loadAnnouncements(), loadFeedback()]);
  } catch (failure) {
    showLogin("会话不可用（" + (failure.code || "ERROR") + "），请重新登录。");
  }
}

boot();
