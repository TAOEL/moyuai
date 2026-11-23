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

/* ---------- 表单校验 ---------- */
/*
 * 为什么在提交前先校验：后端返回的是一串英文正则报错（minHostVersion must match …），
 * 用户看不出缺的是哪一项，也不知道该填什么。这里按 DTO 规则逐项检查，中文点名并聚焦字段。
 */
const VERSION_PATTERN = /^\d+\.\d+\.\d+$/;
const SHA256_PATTERN = /^[a-f0-9]{64}$/;
const ANNOUNCEMENT_LEVELS = ["info", "warning", "critical"];

const FIELD_LABELS = {
  minHostVersion: "最低宿主版本",
  minBridgeVersion: "最低 Bridge 版本",
  downloadUrl: "下载地址",
  sizeBytes: "大小（字节）",
  productId: "产品",
  dismissible: "允许用户关闭",
  startsAt: "开始时间",
  endsAt: "结束时间",
  channel: "渠道",
  version: "版本号",
  sha256: "SHA256",
  notes: "发布说明",
  reason: "操作原因",
  title: "标题",
  body: "正文",
  level: "级别",
};

/* 后端校验信息里字段名是英文，这里先翻成中文；正则提示改成“该怎么填”。 */
function humanizeValidation(message) {
  let text = String(message || "");
  const pairs = Object.entries(FIELD_LABELS).sort((a, b) => b[0].length - a[0].length);
  for (const [field, label] of pairs) text = text.split(field).join(label);
  const regexHints = [
    ["/^\\d+\\.\\d+\\.\\d+$/", "必须是三段版本号（如 25.0.0）"],
    ["/^[a-f0-9]{64}$/", "必须是 64 位小写十六进制"],
  ];
  for (const [pattern, hint] of regexHints) text = text.split(pattern).join(hint);
  return text
    .replace(/must match \S+ regular expression/g, "格式不对")
    .replace(/should not be empty/g, "不能为空")
    .replace(/must be longer than or equal to 1 characters/g, "不能为空")
    .replace(/must be an integer number/g, "必须是整数");
}

function showFormError(id, message) {
  const node = el(id);
  node.textContent = message || "";
  node.hidden = !message;
}

function validateRelease(body) {
  if (!body.productId) return { field: "productId", message: "产品不能为空" };
  if (!VERSION_PATTERN.test(body.version)) {
    return { field: "version", message: "版本号必须是三段数字，例如 0.1.4" };
  }
  if (!VERSION_PATTERN.test(body.minHostVersion)) {
    return { field: "minHostVersion", message: "最低宿主版本必须是三段数字，例如 25.0.0" };
  }
  if (!VERSION_PATTERN.test(body.minBridgeVersion)) {
    return { field: "minBridgeVersion", message: "最低 Bridge 版本必须是三段数字，例如 0.1.0" };
  }
  if (!SHA256_PATTERN.test(body.sha256)) {
    return { field: "sha256", message: "SHA256 必须是 64 位小写十六进制（0-9、a-f）" };
  }
  if (!Number.isInteger(body.sizeBytes) || body.sizeBytes < 1) {
    return { field: "sizeBytes", message: "大小必须是正整数（单位：字节）" };
  }
  if (body.downloadUrl.length < 8) {
    return { field: "downloadUrl", message: "下载地址太短，至少要 8 个字符" };
  }
  if (!body.reason) return { field: "reason", message: "操作原因必填（审计要用）" };
  if (body.reason.length > 256) return { field: "reason", message: "操作原因最多 256 个字符" };
  return null;
}

function validateAnnouncement(body) {
  if (!body.productId) return { field: "productId", message: "产品不能为空" };
  if (!body.title) return { field: "title", message: "标题不能为空" };
  if (body.title.length > 200) return { field: "title", message: "标题最多 200 个字符" };
  if (!body.body) return { field: "body", message: "正文不能为空" };
  if (body.body.length > 4000) return { field: "body", message: "正文最多 4000 个字符" };
  if (!ANNOUNCEMENT_LEVELS.includes(body.level)) {
    return { field: "level", message: "级别只能是 info / warning / critical" };
  }
  for (const key of ["startsAt", "endsAt"]) {
    const value = body[key];
    if (value && Number.isNaN(new Date(value).getTime())) {
      return {
        field: key,
        message: FIELD_LABELS[key] + "不是合法时间，用 ISO 格式，例如 2026-11-23T10:00:00Z",
      };
    }
  }
  if (!body.reason) return { field: "reason", message: "操作原因必填（审计要用）" };
  if (body.reason.length > 256) return { field: "reason", message: "操作原因最多 256 个字符" };
  return null;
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
    failure.details = info.details;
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
  const problem = validateRelease(body);
  if (problem) {
    showFormError("release-error", "还不能提交：" + problem.message);
    const field = form.elements[problem.field];
    if (field && typeof field.focus === "function") field.focus();
    return;
  }
  showFormError("release-error", "");
  const button = form.querySelector("button[type=submit]");
  button.disabled = true;
  try {
    const created = await withStepUp(() => api("POST", "/admin/ops/releases", body));
    toast("已发布 " + created.channel + "/" + created.version);
    form.reset();
    form.elements["productId"].value = "prod_designstudio";
    form.elements["minHostVersion"].value = "25.0.0";
    form.elements["minBridgeVersion"].value = "0.1.0";
    await loadReleases();
  } catch (failure) {
    if (!handleAuthFailure(failure)) {
      const detail = humanizeValidation(failure.message);
      showFormError("release-error", "发布失败：" + detail);
      toast(failure.code + " · " + detail, true);
    }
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
  const problem = validateAnnouncement(body);
  if (problem) {
    showFormError("announcement-error", "还不能提交：" + problem.message);
    const field = form.elements[problem.field];
    if (field && typeof field.focus === "function") field.focus();
    return;
  }
  showFormError("announcement-error", "");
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
    if (!handleAuthFailure(failure)) {
      const detail = humanizeValidation(failure.message);
      showFormError("announcement-error", "发布失败：" + detail);
      toast(failure.code + " · " + detail, true);
    }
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

/*
 * 反馈工作台。
 * 状态 / 分类交给服务端（本来就支持），宿主与搜索在前端过滤：
 * 单次最多 200 条、默认 50 条，当前量级远小于需要分页的规模；
 * 为两个纯展示性筛选去改契约与校验脚本，收益不成比例。达到上限时页面会提示收窄条件。
 */
const feedbackState = { items: [], openCount: null, limit: 0 };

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
    feedbackState.items = data.items || [];
    feedbackState.openCount = data.openCount;
    feedbackState.limit = data.limit || 0;
    const badge = el("feedback-badge");
    badge.textContent = String(data.openCount == null ? "" : data.openCount);
    badge.classList.toggle("on", Number(data.openCount) > 0);
    renderFeedback();
  } catch (failure) {
    if (handleAuthFailure(failure)) return;
    body.innerHTML =
      '<tr><td colspan="6" class="empty">加载失败：' + esc(failure.message) + "</td></tr>";
  }
}

/** 当前筛选结果：宿主精确匹配，关键词在正文 / 邮箱 / 编号 / 版本里模糊找。 */
function visibleFeedback() {
  const host = el("fb-filter-host").value;
  const keyword = el("fb-filter-q").value.trim().toLowerCase();
  return feedbackState.items.filter((item) => {
    if (host && (item.host || "") !== host) return false;
    if (!keyword) return true;
    const haystack = [
      item.message,
      item.contactEmail,
      item.feedbackId,
      item.userId,
      item.hostVersion,
      item.appVersion,
    ]
      .filter(Boolean)
      .join(" ")
      .toLowerCase();
    return haystack.includes(keyword);
  });
}

function renderFeedback() {
  const body = el("feedback-body");
  const items = visibleFeedback();
  const summary = el("feedback-summary");
  if (summary) {
    const loaded = feedbackState.items.length;
    if (!loaded) {
      summary.textContent = "";
    } else {
      const capped =
        feedbackState.limit && loaded >= feedbackState.limit
          ? "（已达单次上限 " + feedbackState.limit + " 条，可能还有更早的记录，请用状态或分类收窄）"
          : "";
      summary.textContent =
        "已加载 " + loaded + " 条，筛出 " + items.length + " 条" + capped;
    }
  }
  if (!items.length) {
    body.innerHTML =
      '<tr><td colspan="6" class="empty">' +
      (feedbackState.items.length ? "当前筛选条件下没有匹配的反馈" : "暂无反馈") +
      "</td></tr>";
    return;
  }
  body.innerHTML = items.map(feedbackRow).join("");
}

function feedbackRow(item) {
  const id = esc(item.feedbackId);
  const pill =
    item.status === "open"
      ? '<span class="pill off">未处理</span>'
      : '<span class="pill ok">已关闭</span>';
  const action =
    item.status === "open"
      ? '<button class="ghost" type="button" data-close="' + id + '">关闭</button>'
      : "";
  const message = String(item.message || "");
  /*
   * 460px 宽、13px 字号下两行大约能放 60 多个汉字，所以 60 字以上就可能是被截断的，
   * 必须给"展开"按钮；否则用户看到省略号和全文之间没有通路。
   * （不按 DOM 实际高度算：-webkit-line-clamp 元素的 scrollHeight 不可靠。）
   */
  const expandable = message.length > 60 || message.includes("\n");
  return (
    "<tr><td>" +
    esc(fmtTime(item.createdAt)) +
    "</td><td>" +
    esc(item.category) +
    '</td><td class="mono">' +
    esc((item.host || "—") + " / " + (item.hostVersion || "—")) +
    "</td><td>" +
    pill +
    '</td><td class="message"><span class="clamp">' +
    esc(message) +
    "</span>" +
    (expandable
      ? '<button class="link" type="button" data-expand="' + id + '">展开</button>'
      : "") +
    '<button class="link" type="button" data-copy="' + id + '">复制</button>' +
    "</td><td class=\"actions\">" +
    action +
    "</td></tr>"
  );
}

function toggleMessage(button) {
  const cell = button.closest("td");
  const span = cell && cell.querySelector(".clamp");
  if (!span) return;
  const opened = span.classList.toggle("open");
  button.textContent = opened ? "收起" : "展开";
}

async function copyMessage(feedbackId, button) {
  const item = feedbackState.items.find((row) => row.feedbackId === feedbackId);
  if (!item) return;
  const text = item.message || "";
  try {
    await navigator.clipboard.writeText(text);
    toast("已复制正文（" + text.length + " 字）");
  } catch (failure) {
    // 非安全上下文（比如用 http 打开远程地址）时 clipboard 不可用，退回复制到隐藏 textarea。
    const area = document.createElement("textarea");
    area.value = text;
    document.body.appendChild(area);
    area.select();
    let ok = false;
    try {
      ok = document.execCommand("copy");
    } catch (ignored) {
      ok = false;
    }
    area.remove();
    toast(ok ? "已复制正文（" + text.length + " 字）" : "复制失败，请手动选中正文", !ok);
  }
  if (button) button.textContent = "已复制";
  setTimeout(() => {
    if (button) button.textContent = "复制";
  }, 1600);
}

/**
 * 导出当前筛选结果为 CSV。
 * 两个坑都要处理：Excel 读 UTF-8 需要 BOM；以 = + - @ 开头的单元格会被当成公式执行（CSV 注入）。
 */
function exportFeedbackCsv() {
  const items = visibleFeedback();
  if (!items.length) {
    toast("当前筛选结果为空，没有可导出的内容", true);
    return;
  }
  const columns = [
    "feedbackId",
    "createdAt",
    "category",
    "host",
    "hostVersion",
    "appVersion",
    "status",
    "contactEmail",
    "userId",
    "message",
  ];
  const cell = (value) => {
    let text = value == null ? "" : String(value);
    if (/^[=+\-@]/.test(text)) text = "'" + text;
    return /[",\n\r]/.test(text) ? '"' + text.replace(/"/g, '""') + '"' : text;
  };
  const lines = [columns.join(",")].concat(
    items.map((item) => columns.map((key) => cell(item[key])).join(",")),
  );
  const blob = new Blob(["\ufeff" + lines.join("\r\n")], { type: "text/csv;charset=utf-8" });
  const link = document.createElement("a");
  const stamp = new Date().toISOString().slice(0, 19).replace(/[:T]/g, "-");
  link.href = URL.createObjectURL(blob);
  link.download = "feedback-" + stamp + ".csv";
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(link.href);
  toast("已导出 " + items.length + " 条反馈");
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
  // 宿主与搜索只在前端过滤已加载的数据，不需要再向服务端要一次。
  el("fb-filter-host").addEventListener("change", renderFeedback);
  let feedbackQueryTimer;
  el("fb-filter-q").addEventListener("input", () => {
    clearTimeout(feedbackQueryTimer);
    feedbackQueryTimer = setTimeout(renderFeedback, 250);
  });
  el("btn-export-feedback").addEventListener("click", exportFeedbackCsv);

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
    const closeButton = event.target.closest("button[data-close]");
    if (closeButton) {
      closeFeedback(closeButton.dataset.close);
      return;
    }
    const expandButton = event.target.closest("button[data-expand]");
    if (expandButton) {
      toggleMessage(expandButton);
      return;
    }
    const copyButton = event.target.closest("button[data-copy]");
    if (copyButton) {
      copyMessage(copyButton.dataset.copy, copyButton);
    }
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
