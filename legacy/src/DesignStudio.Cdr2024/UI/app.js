(() => {
  "use strict";

  const protocolVersion = "1";
  const REQUEST_TIMEOUT_MS = 35000;
  const LONG_REQUEST_TIMEOUT_MS = 65000;
  const LOCK_STALE_MS = 120000;
  const CAPABILITY_BINDINGS = {
    refresh: "host.getSnapshot",
    create: "host.createRectangle",
    modify: "host.modifySelection",
    subscribe: "events.subscribe",
    unsubscribe: "events.unsubscribe",
    readTexts: "text.list",
    refreshFonts: "font.list",
    replaceFont: "text.replaceFont",
    setFillColor: "text.setFillColor",
    fitText: "text.fitSize"
  };
  const pending = new Map();
  const lines = [];
  let hostSessionId = null;
  let subscriptionId = null;
  let requestCounter = 0;
  let busySince = 0;
  let fontsLoaded = false;
  let lastTextItems = [];
  let capabilities = new Set();
  let capabilitiesLoaded = false;
  let licenseActive = false;
  let cloudLoggedIn = false;
  // 只记“本次会话已关掉哪些公告”，不落盘：下次打开面板还会看到未过期公告。
  const dismissedAnnouncements = new Set();
  // 反馈提交和更新检查也要按授权态禁用，所以和业务按钮放在同一组门禁里。
  const businessIds = new Set([...Object.keys(CAPABILITY_BINDINGS), "submitFeedback", "checkReleases"]);

  const $ = (id) => document.getElementById(id);
  const logElement = $("log");

  function appendLog(label, data, isError = false) {
    const timestamp = new Date().toLocaleTimeString("zh-CN", { hour12: false });
    const body = data === undefined ? "" : `\n${typeof data === "string" ? data : JSON.stringify(data, null, 2)}`;
    lines.push(`[${timestamp}] ${isError ? "ERROR " : ""}${label}${body}`);
    if (lines.length > 80) lines.shift();
    logElement.textContent = lines.join("\n\n");
    logElement.scrollTop = logElement.scrollHeight;
  }

  function setConnection(connected, text) {
    const pill = $("connection");
    pill.className = `pill ${connected ? "online" : "offline"}`;
    pill.textContent = text;
  }

  function applyCapabilities(values) {
    capabilities = new Set(Array.isArray(values) ? values : []);
    capabilitiesLoaded = true;
    const missing = [];
    for (const [id, capability] of Object.entries(CAPABILITY_BINDINGS)) {
      const control = $(id);
      if (!control) continue;
      const supported = capabilities.has(capability);
      control.dataset.unsupported = supported ? "false" : "true";
      control.disabled = !supported || !licenseActive || Boolean(busySince);
      control.title = supported ? "" : `当前宿主不支持 ${capability}`;
      if (!supported && !missing.includes(capability)) missing.push(capability);
    }
    const notice = $("capabilityNotice");
    if (notice) {
      if (missing.length > 0) {
        notice.hidden = false;
        notice.textContent = `当前宿主缺少能力：${missing.join("、")}。相关入口已禁用。`;
      } else {
        notice.hidden = true;
        notice.textContent = "";
      }
    }
    appendLog("capabilities", {
      available: capabilities.size,
      missing
    });
  }

  function requireCapability(command) {
    if (!capabilitiesLoaded) return;
    if (command === "bridge.hello" || command === "host.ping" || command.startsWith("cloud.")) return;
    if (!capabilities.has(command)) {
      const error = new Error(`UNSUPPORTED_CAPABILITY: ${command}`);
      error.code = "UNSUPPORTED_CAPABILITY";
      throw error;
    }
  }

  function setBusy(value) {
    busySince = value ? Date.now() : 0;
    document.querySelectorAll("button").forEach((button) => {
      if (button.id === "unlock" || button.id === "clearLog") return;
      const unlicensed = businessIds.has(button.id) && !licenseActive;
      button.disabled = value || button.dataset.unsupported === "true" || unlicensed;
    });
  }

  function releasePending(reason) {
    for (const [requestId, item] of pending.entries()) {
      clearTimeout(item.timeout);
      item.reject(new Error(reason));
      pending.delete(requestId);
    }
  }

  function forceUnlock(reason) {
    if (busySince) appendLog("操作锁", reason, true);
    releasePending(reason);
    setBusy(false);
  }

  function checkStaleLock() {
    if (busySince && Date.now() - busySince > LOCK_STALE_MS) {
      forceUnlock("操作超过 120 秒，已自动解锁；请先关闭 CorelDRAW 的对话框。");
    }
  }

  function nextRequestId() {
    requestCounter += 1;
    if (globalThis.crypto && typeof globalThis.crypto.randomUUID === "function") {
      return globalThis.crypto.randomUUID();
    }
    return `poc-${Date.now()}-${requestCounter}`;
  }

  function request(command, payload = {}) {
    return new Promise((resolve, reject) => {
      try {
        requireCapability(command);
      } catch (error) {
        reject(error);
        return;
      }
      const requestId = nextRequestId();
      const timeoutMs = command.startsWith("text.") || command === "font.list"
        ? LONG_REQUEST_TIMEOUT_MS
        : REQUEST_TIMEOUT_MS;
      const timeout = setTimeout(() => {
        pending.delete(requestId);
        reject(new Error(`请求超时：${command}`));
      }, timeoutMs);
      pending.set(requestId, { resolve, reject, timeout, command });
      chrome.webview.postMessage({
        protocolVersion,
        hostSessionId: command === "bridge.hello" ? null : hostSessionId,
        requestId,
        command,
        payload
      });
    });
  }

  async function hello() {
    setConnection(false, "协商中");
    const data = await request("bridge.hello", { client: "local-poc-ui" });
    hostSessionId = data.hostSessionId;
    if (Array.isArray(data.capabilities)) {
      applyCapabilities(data.capabilities);
    } else {
      capabilitiesLoaded = false;
      appendLog("能力协商", "宿主未返回 capabilities；保持全部入口可用。", true);
    }
    setConnection(true, "Bridge 已连接");
    appendLog("helloAck", data);
    return data;
  }

  async function ensureReady() {
    if (!hostSessionId) await hello();
  }

  function applyCloudStatus(status) {
    const state = $("cloudState");
    if (!state) return;
    if (status && status.licenseActive) {
      state.className = "pill online";
      state.textContent = "在线已授权";
    } else if (status && status.loggedIn) {
      state.className = "pill offline";
      state.textContent = status.deviceRegistered ? "待激活" : "已登录 · 未注册设备";
    } else {
      state.className = "pill offline";
      state.textContent = "未登录";
    }
    const hint = $("cloudHint");
    if (hint) {
      const rows = [];
      if (status && status.email) rows.push(`账号：${status.email}`);
      if (status && status.licenseId) rows.push(`License：${status.licenseId}`);
      if (status && status.lastError) rows.push(`最近错误：${status.lastError}`);
      rows.push("必须联网校验；断网、吊销或未授权时业务命令全部拒绝。");
      hint.textContent = rows.join(" · ");
    }
    $("cloudActivate").disabled = !(status && status.loggedIn && !status.licenseActive);
    licenseActive = Boolean(status && status.licenseActive);
    cloudLoggedIn = Boolean(status && status.loggedIn);
    const feedbackState = $("feedbackState");
    if (feedbackState && !feedbackState.dataset.sticky) {
      feedbackState.textContent = licenseActive ? "已授权，可提交" : "需要在线授权";
    }
    for (const id of businessIds) {
      const control = $(id);
      if (!control) continue;
      const unsupported = control.dataset.unsupported === "true";
      control.disabled = Boolean(busySince) || unsupported || !licenseActive;
      if (!unsupported) {
        control.title = licenseActive ? "" : "需要在线授权：请先登录并激活。";
      }
    }
  }

  async function loadCloudStatus() {
    const data = await request("cloud.status");
    applyCloudStatus(data);
    return data;
  }

  async function cloudLogin() {
    await ensureReady();
    const email = $("cloudEmail").value.trim();
    const password = $("cloudPassword").value;
    if (!email || !password) throw new Error("请填写邮箱和密码。");
    const data = await request("cloud.login", { email, password });
    $("cloudPassword").value = "";
    applyCloudStatus(data);
    appendLog("cloud.login", { loggedIn: data.loggedIn, deviceRegistered: data.deviceRegistered });
    refreshAnnouncementsQuietly();
  }

  async function cloudActivate() {
    await ensureReady();
    const activationCode = $("cloudActivationCode").value.trim();
    if (!activationCode) throw new Error("请填写激活码。");
    const data = await request("cloud.activate", { activationCode });
    applyCloudStatus(data);
    appendLog("cloud.activate", {
      licenseId: data.licenseId,
      entitlements: (data.entitlements || []).map((item) => item.key)
    });
    refreshAnnouncementsQuietly();
  }

  async function cloudLogout() {
    await ensureReady();
    const data = await request("cloud.logout");
    applyCloudStatus(data);
    appendLog("cloud.logout", { loggedIn: data.loggedIn });
  }

  function renderAnnouncements(items) {
    const container = $("announcements");
    if (!container) return;
    const visible = (items || []).filter(
      (item) => item && item.announcementId && !dismissedAnnouncements.has(item.announcementId)
    );
    container.textContent = "";
    if (visible.length === 0) {
      container.hidden = true;
      return;
    }
    container.hidden = false;
    for (const item of visible) {
      const level = ["warning", "critical"].includes(item.level) ? item.level : "info";
      const row = document.createElement("div");
      row.className = `announcement ${level}`;
      const heading = document.createElement("strong");
      heading.textContent = item.title || "公告";
      const body = document.createElement("div");
      body.className = "announcement-body";
      body.textContent = item.body || "";
      row.appendChild(heading);
      row.appendChild(body);
      // 服务端标记 dismissible=false 的公告不允许关闭（例如强制升级提示）。
      if (item.dismissible !== false) {
        const close = document.createElement("button");
        close.type = "button";
        close.className = "announcement-close";
        close.setAttribute("aria-label", "关闭公告");
        close.textContent = "×";
        close.addEventListener("click", () => {
          dismissedAnnouncements.add(item.announcementId);
          renderAnnouncements(items);
        });
        row.appendChild(close);
      }
      container.appendChild(row);
    }
  }

  // 公告拉取失败不影响其他功能：只收起公告区并写一条日志。
  async function loadAnnouncements() {
    if (!cloudLoggedIn) {
      renderAnnouncements([]);
      return [];
    }
    const data = await request("cloud.announcements");
    const items = data && Array.isArray(data.announcements) ? data.announcements : [];
    renderAnnouncements(items);
    appendLog("cloud.announcements", { count: items.length });
    return items;
  }

  function refreshAnnouncementsQuietly() {
    loadAnnouncements().catch((error) => {
      appendLog("公告加载失败", error.message, true);
    });
  }

  // 发布清单只做“有没有更新”的提示，绝不自动下载或安装：
  // 安装动作必须由用户自己在浏览器下载后手动完成，避免插件静默改宿主文件。
  async function checkReleases() {
    await ensureReady();
    if (!licenseActive) throw new Error("需要在线授权后才能检查更新。");
    const state = $("releaseState");
    const list = $("releaseList");
    state.dataset.sticky = "true";
    state.textContent = "检查中…";
    const data = await request("cloud.releases");
    const releases = data && Array.isArray(data.releases) ? data.releases : [];
    const available = releases.filter((item) => item && !item.withdrawn);
    list.textContent = "";
    if (available.length === 0) {
      state.textContent = "暂无可用版本";
      return;
    }
    const latest = available[0];
    state.textContent = `最新 ${latest.version} · 宿主 ${data.hostVersion || "未知"}`;
    for (const release of available.slice(0, 3)) {
      const row = document.createElement("div");
      row.className = "text-row";
      const heading = document.createElement("strong");
      heading.textContent = `${release.version} · ${release.channel || "stable"}`;
      row.appendChild(heading);
      const detail = document.createElement("div");
      const parts = [];
      if (release.minHostVersion) parts.push(`需要宿主 ≥ ${release.minHostVersion}`);
      if (release.sizeBytes) parts.push(`${(release.sizeBytes / 1048576).toFixed(1)} MB`);
      if (release.sha256) parts.push(`sha256 ${String(release.sha256).slice(0, 12)}…`);
      detail.textContent = parts.join(" · ") || "无附加信息";
      row.appendChild(detail);
      if (release.notes) {
        const notes = document.createElement("div");
        notes.className = "muted";
        notes.textContent = release.notes;
        row.appendChild(notes);
      }
      if (release.downloadUrl) {
        const link = document.createElement("div");
        link.className = "muted";
        link.textContent = `下载：${release.downloadUrl}`;
        row.appendChild(link);
      }
      list.appendChild(row);
    }
    appendLog("cloud.releases", { count: available.length, latest: latest.version });
  }

  // 服务端只回原因类别（prohibited:fraud 等），这里翻成中文给用户看；
  // 不做内容判断、不显示命中词，避免把规则变成"猜词游戏"。
  const REJECT_REASON_LABELS = {
    "prohibited:fraud": "疑似欺诈/刷单类内容",
    "prohibited:gambling": "疑似博彩类内容",
    "prohibited:adult": "疑似色情类内容",
    "prohibited:contraband": "疑似违禁品交易内容",
    "spam:repeated-characters": "内容重复刷屏",
  };

  function rejectReasonText(error) {
    const reasons = error && error.details && Array.isArray(error.details.reasons)
      ? error.details.reasons
      : [];
    if (reasons.length === 0) return "";
    const labels = reasons.map((reason) => {
      const value = String(reason || "");
      if (value.indexOf("link-flood") === 0) return "链接过多";
      return REJECT_REASON_LABELS[value] || "";
    }).filter(Boolean);
    if (labels.length === 0) return "";
    return `提交失败：${labels.join("、")}，请修改后再试`;
  }

  async function submitFeedback() {
    await ensureReady();
    if (!licenseActive) throw new Error("需要在线授权（登录并激活设备）后才能提交反馈。");
    const category = $("feedbackCategory").value;
    const message = $("feedbackMessage").value.trim();
    if (message.length < 10) throw new Error("反馈内容至少 10 个字。");
    const button = $("submitFeedback");
    const state = $("feedbackState");
    button.disabled = true;
    state.dataset.sticky = "true";
    state.textContent = "提交中…";
    try {
      const data = await request("cloud.feedbackSubmit", { category, message });
      $("feedbackMessage").value = "";
      state.textContent = `已收到 · ${data.feedbackId}`;
      appendLog("cloud.feedbackSubmit", { feedbackId: data.feedbackId, receivedAt: data.receivedAt });
    } catch (error) {
      // 失败后允许再提交：服务端按内容幂等，重复点不会写两条。
      state.textContent = rejectReasonText(error) || "提交失败，可修正后重试";
      throw error;
    } finally {
      button.disabled = false;
    }
  }

  function updateSnapshot(snapshot) {
    $("hostVersion").textContent = snapshot.HostVersion || "—";
    $("documentName").textContent = snapshot.HasDocument ? (snapshot.DocumentName || "未命名文档") : "无活动文档";
    $("pageLayer").textContent = snapshot.HasDocument ? `${snapshot.ActivePage || "—"} / ${snapshot.ActiveLayer || "—"}` : "—";
    $("selection").textContent = snapshot.HasDocument ? `${snapshot.SelectionCount} 个对象${snapshot.SelectedShape ? ` · #${snapshot.SelectedShape.StaticId}` : ""}` : "—";
    $("documentUnit").textContent = snapshot.HasDocument ? (snapshot.DocumentUnit || "—") : "—";
    if (snapshot.ReadError) appendLog("快照读取警告", snapshot.ReadError, true);
  }

  async function refreshSnapshot() {
    await ensureReady();
    const snapshot = await request("host.getSnapshot");
    updateSnapshot(snapshot);
    appendLog("host.getSnapshot", snapshot);
  }

  function numberPayload(ids) {
    const payload = {};
    for (const [name, id] of Object.entries(ids)) {
      const raw = $(id).value.trim();
      if (raw === "") continue;
      const value = Number(raw);
      if (!Number.isFinite(value)) throw new Error(`无效数值：${name}`);
      payload[name] = value;
    }
    return payload;
  }

  function optionalNumber(id, label) {
    const raw = $(id).value.trim();
    if (raw === "") return null;
    const value = Number(raw);
    if (!Number.isFinite(value)) throw new Error(`无效数值：${label}`);
    return value;
  }

  function requiredNumber(id, label) {
    const value = optionalNumber(id, label);
    if (value === null) throw new Error(`缺少数值：${label}`);
    return value;
  }

  function integerOrNull(id, label) {
    const value = optionalNumber(id, label);
    if (value === null) return null;
    if (!Number.isInteger(value) || value <= 0) throw new Error(`必须是正整数：${label}`);
    return value;
  }

  function normalizeHex(value) {
    const text = String(value || "").trim().toUpperCase();
    if (!/^#[0-9A-F]{6}$/.test(text)) throw new Error("颜色必须是 #RRGGBB");
    return text;
  }

  function kindLabel(kind) {
    return { artistic: "美术字", paragraph: "段落文本", unknown: "非文本" }[kind] || kind;
  }

  function renderTextList(data) {
    const list = $("textList");
    const items = data.items || [];
    lastTextItems = items;
    list.textContent = "";
    $("textCount").textContent = `${data.total} 个候选 · 显示 ${data.returned}${data.truncated ? " · 已截断" : ""}`;

    if (items.length === 0) {
      list.textContent = "没有文本对象。";
      return;
    }

    for (const item of items) {
      const row = document.createElement("div");
      row.className = "text-row";
      const heading = document.createElement("strong");
      heading.textContent = `#${item.staticId} · ${kindLabel(item.kind)}${item.locked ? " · 锁定" : ""}`;
      row.appendChild(heading);

      const detail = document.createElement("div");
      const parts = [];
      if (item.fontFamily) parts.push(item.fontFamily);
      if (item.fontSize !== null && item.fontSize !== undefined) parts.push(`${item.fontSize} pt`);
      if (item.fill && item.fill.hex) parts.push(item.fill.hex);
      if (item.charCount) parts.push(`${item.charCount} 字符`);
      if (item.skipReason) parts.push(`跳过：${item.skipReason}`);
      detail.textContent = parts.join(" · ") || "无可用元数据";
      row.appendChild(detail);

      if (item.textPreview) {
        const preview = document.createElement("div");
        preview.className = "muted";
        preview.textContent = item.textPreview;
        row.appendChild(preview);
      }
      list.appendChild(row);
    }
  }

  async function readTexts() {
    const data = await request("text.list", {
      scope: $("textScope").value,
      includeGeometry: true,
      includeTextPreview: true,
      maxItems: 200
    });
    renderTextList(data);
    appendLog("text.list", {
      scope: data.scope,
      total: data.total,
      returned: data.returned,
      truncated: data.truncated
    });
    return data;
  }

  function populateFontSelect(select, items, includeAll) {
    const previous = select.value;
    select.textContent = "";
    if (includeAll) {
      const option = document.createElement("option");
      option.value = "";
      option.textContent = "全部字体";
      select.appendChild(option);
    }
    if (items.length === 0) {
      const option = document.createElement("option");
      option.value = "";
      option.textContent = "无可用字体";
      select.appendChild(option);
      return;
    }
    for (const item of items) {
      const option = document.createElement("option");
      option.value = item.family;
      option.textContent = item.style && item.style !== "Regular"
        ? `${item.family} · ${item.style}`
        : item.family;
      select.appendChild(option);
    }
    if (previous) {
      for (const option of select.options) {
        if (option.value === previous) {
          select.value = previous;
          return;
        }
      }
    }
    if (!includeAll && select.options.length === 0) {
      select.value = "";
    }
  }

  async function loadFonts() {
    const data = await request("font.list", { limit: 500, includeStyles: true });
    fontsLoaded = true;
    populateFontSelect($("sourceFont"), data.items || [], true);
    populateFontSelect($("targetFont"), data.items || [], false);
    appendLog("font.list", {
      total: data.total,
      returned: data.returned,
      truncated: data.truncated
    });
    return data;
  }

  async function runReadTexts() {
    await ensureReady();
    return readTexts();
  }

  async function runLoadFonts() {
    await ensureReady();
    return loadFonts();
  }

  async function runReplaceFont() {
    if (!fontsLoaded) await loadFonts();
    const targetFont = $("targetFont").value;
    if (!targetFont) throw new Error("请选择目标字体。");
    const payload = {
      scope: $("textScope").value,
      targetFont,
      includeArtistic: true,
      includeParagraph: true,
      expandGroups: true,
      maxItems: 200
    };
    const sourceFont = $("sourceFont").value;
    if (sourceFont) payload.sourceFont = sourceFont;
    const targetStyle = $("targetStyle").value;
    if (targetStyle) payload.targetStyle = targetStyle;

    const result = await request("text.replaceFont", payload);
    appendLog("text.replaceFont", result);
    await readTexts();
    await refreshSnapshot();
  }

  async function runFitText() {
    const containerShapeId = integerOrNull("fitContainerId", "容器静态 ID");
    const width = optionalNumber("fitWidth", "可用宽");
    const height = optionalNumber("fitHeight", "可用高");
    if (containerShapeId === null && (width === null || height === null)) {
      throw new Error("请填写容器静态 ID，或同时填写可用宽/高。");
    }
    const padding = requiredNumber("fitPadding", "内边距");
    const payload = {
      scope: $("textScope").value,
      unit: "mm",
      padding: { left: padding, right: padding, top: padding, bottom: padding },
      minFontSize: requiredNumber("fitMin", "字号下限"),
      maxFontSize: requiredNumber("fitMax", "字号上限"),
      includeArtistic: true,
      includeParagraph: true,
      expandGroups: true,
      maxItems: 100
    };
    if (containerShapeId !== null) payload.containerShapeId = containerShapeId;
    if (width !== null) payload.width = width;
    if (height !== null) payload.height = height;

    const result = await request("text.fitSize", payload);
    appendLog("text.fitSize", result);
    await readTexts();
    await refreshSnapshot();
  }

  async function runSetFillColor() {
    const payload = {
      scope: $("textScope").value,
      color: normalizeHex($("textFillColor").value),
      includeArtistic: true,
      includeParagraph: true,
      expandGroups: true,
      maxItems: 200
    };
    const result = await request("text.setFillColor", payload);
    appendLog("text.setFillColor", result);
    await readTexts();
    await refreshSnapshot();
  }

  async function run(action) {
    checkStaleLock();
    if (busySince) {
      appendLog("操作锁", "已有操作正在进行；如长时间无响应，请点击“强制解锁”。", true);
      return;
    }
    setBusy(true);
    try {
      await action();
    } catch (error) {
      appendLog("请求失败", error.message, true);
      const code = String(error.message || "").split(":")[0];
      if (code === "ONLINE_REQUIRED" || code === "ENTITLEMENT_REQUIRED") {
        // Gate denial: converge the license pill and button state with the server.
        loadCloudStatus().catch(() => {});
      }
    } finally {
      setBusy(false);
    }
  }

  // 注入式自测：只在宿主以 ?selftest=1 加载时运行；正常面板行为完全不变。
  async function runSelfTest() {
    const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
    const results = [];
    const step = async (name, fn) => {
      try {
        const data = await fn();
        results.push({ name, ok: true });
        appendLog(`SELFTEST · ${name}`, data === undefined ? "ok" : data);
        return data;
      } catch (error) {
        const message = String((error && error.message) || error);
        results.push({ name, ok: false, error: message });
        appendLog(`SELFTEST · ${name}`, message, true);
        return null;
      }
    };

    appendLog("SELFTEST", "注入式冒烟开始：不点击任何界面按钮。");

    const status = await step("S1 cloud.status", () => request("cloud.status"));
    if (status) applyCloudStatus(status);

    let snapshot = await step("S2 host.getSnapshot", () => request("host.getSnapshot"));
    if (snapshot) updateSnapshot(snapshot);

    // 冒烟时宿主可能刚启动、还没有文档。这里先走 host.devCreateDocument 让脚本自己建空白文档，
    // 不再靠“点新文档卡片”或等外部人工建文档，省掉截图找坐标与长轮询。
    if (!snapshot || !snapshot.HasDocument) {
      await step("S2b host.devCreateDocument", () => request("host.devCreateDocument"));
      await sleep(800);
      snapshot = await step("S2c host.getSnapshot", () => request("host.getSnapshot"));
      if (snapshot) updateSnapshot(snapshot);
    }

    if (!snapshot || !snapshot.HasDocument) {
      appendLog("SELFTEST", "无活动文档：写入类用例跳过。", true);
    } else {
      await step("S3 host.createRectangle", () => request("host.createRectangle", { x: 1, y: 1, width: 2, height: 1 }));

      // 外层脚本在面板刚出现时还在点菜单项，菜单处于模态状态时宿主不派发选区事件。
      // 先静置 3 秒让外部操作收尾，再订阅，避免把“菜单没关”误判成“事件不工作”。
      await sleep(3000);
      const sub = await step("S4 events.subscribe", () => request("events.subscribe"));
      if (sub && sub.subscriptionId) {
        subscriptionId = sub.subscriptionId;
        $("subscription").textContent = `subscriptionId: ${subscriptionId}`;
      }

      await step("S5 host.createRectangle(trigger)", () => request("host.createRectangle", { x: 2, y: 2, width: 2, height: 1 }));
      await sleep(4000);

      const eventCount = lines.filter((line) => line.indexOf("host.selectionChanged") >= 0).length;
      results.push({ name: "S6 host.selectionChanged", ok: eventCount > 0, error: eventCount > 0 ? undefined : "未收到选区事件" });
      appendLog("SELFTEST · S6", `收到 host.selectionChanged ${eventCount} 次`);

      await step("S7 events.unsubscribe", () => request("events.unsubscribe"));

      let texts = await step("S8 text.list", () => request("text.list", { scope: "page", includeGeometry: true, includeTextPreview: true, maxItems: 200 }));
      if (texts) renderTextList(texts);

      // 文档里没有文本时，直接走 dev 造字命令，替代 F8 文本工具 + 点击画布 + 键入 + Esc 的手工流程。
      const itemCount = texts && Array.isArray(texts.items) ? texts.items.length : 0;
      if (itemCount === 0) {
        await step("S8b host.devCreateText", () => request("host.devCreateText", { text: "SELFTEST" }));
        await sleep(800);
        texts = await step("S8c text.list", () => request("text.list", { scope: "page", includeGeometry: true, includeTextPreview: true, maxItems: 200 }));
        if (texts) renderTextList(texts);
      }

      const writable = texts && Array.isArray(texts.items) ? texts.items.filter((item) => !item.locked) : [];
      if (writable.length > 0) {
        // 用替换字体做一次可肉眼核对的写入（改色在深色画布上不易辨识），随后由外部按一次 Ctrl+Z 验证可恢复。
        const fontData = await step("S9a font.list", () => request("font.list", { limit: 20, includeStyles: true }));
        const targetFont = fontData && Array.isArray(fontData.items) && fontData.items.length > 0
          ? fontData.items[0].family
          : "";
        if (targetFont) {
          await step("S9 text.replaceFont", () => request("text.replaceFont", {
            scope: "page", targetFont, includeArtistic: true, includeParagraph: true, expandGroups: true, maxItems: 10
          }));
        } else {
          appendLog("SELFTEST · S9", "宿主未返回可用字体，文本写入用例跳过。");
        }
      } else {
        appendLog("SELFTEST · S9", "文档中没有可写文本对象，文本写入用例跳过。");
      }

      snapshot = await step("S10 host.getSnapshot(final)", () => request("host.getSnapshot"));
      if (snapshot) updateSnapshot(snapshot);
    }

    const failed = results.filter((item) => !item.ok);
    appendLog("SELFTEST 摘要", { total: results.length, failed: failed.length, failedNames: failed.map((item) => item.name) });
    document.title = `SELFTEST ${failed.length === 0 ? "PASS" : "FAIL"} ${results.length - failed.length}/${results.length}`;

    // 把摘要写进 Addons 目录的 selftest-result.json，外部脚本读文件即可判定，不再需要截图识别。
    let hostBuild = "";
    try {
      const finalSnapshot = await request("host.getSnapshot");
      hostBuild = String(finalSnapshot && finalSnapshot.Host && finalSnapshot.Host.Build || "");
    } catch (error) {
      hostBuild = "";
    }
    const summary = {
      finishedAt: new Date().toISOString(),
      hostBuild,
      total: results.length,
      failed: failed.length,
      failedNames: failed.map((item) => item.name),
      results
    };
    try {
      await request("host.devWriteSelftestResult", { json: JSON.stringify(summary) });
      appendLog("SELFTEST · 结果已落盘", "selftest-result.json");
    } catch (error) {
      appendLog("SELFTEST · 结果落盘失败", String((error && error.message) || error), true);
    }
    return { results, failed };
  }

  chrome.webview.addEventListener("message", (event) => {
    const message = event.data;
    if (!message || typeof message !== "object") return;

    if (message.type === "response") {
      const item = pending.get(message.requestId);
      if (!item) return;
      pending.delete(message.requestId);
      clearTimeout(item.timeout);
      if (message.ok) item.resolve(message.data);
      else {
        const error = new Error(`${message.error?.code || "ERROR"}: ${message.error?.message || "未知错误"}`);
        // 保留服务端的原因类别（只有 code=INVALID_ARGUMENT 时才可能有），供 UI 翻成中文。
        error.details = message.error?.details || null;
        item.reject(error);
      }
      return;
    }

    if (message.type === "event") {
      if (message.hostSessionId !== hostSessionId) return;
      appendLog(`${message.event} · seq=${message.seq}`, message.data);
      if (message.data) updateSnapshot(message.data);
      if (message.event === "host.documentClosed") {
        subscriptionId = null;
        $("subscription").textContent = "文档已关闭，订阅已释放";
      }
    }
  });

  $("refresh").addEventListener("click", () => run(refreshSnapshot));
  $("cloudLogin").addEventListener("click", () => run(cloudLogin));
  $("cloudActivate").addEventListener("click", () => run(cloudActivate));
  $("cloudLogout").addEventListener("click", () => run(cloudLogout));
  $("create").addEventListener("click", () => run(async () => {
    await ensureReady();
    const payload = numberPayload({ x: "createX", y: "createY", width: "createWidth", height: "createHeight" });
    const result = await request("host.createRectangle", payload);
    appendLog("host.createRectangle", result);
    await refreshSnapshot();
  }));
  $("modify").addEventListener("click", () => run(async () => {
    await ensureReady();
    const payload = numberPayload({ width: "modifyWidth", height: "modifyHeight", deltaX: "deltaX", deltaY: "deltaY" });
    const result = await request("host.modifySelection", payload);
    appendLog("host.modifySelection", result);
    await refreshSnapshot();
  }));
  $("subscribe").addEventListener("click", () => run(async () => {
    await ensureReady();
    const result = await request("events.subscribe");
    subscriptionId = result.subscriptionId;
    $("subscription").textContent = `subscriptionId: ${subscriptionId}`;
    appendLog("events.subscribe", result);
  }));
  $("unsubscribe").addEventListener("click", () => run(async () => {
    await ensureReady();
    const result = await request("events.unsubscribe");
    subscriptionId = null;
    $("subscription").textContent = "未订阅";
    appendLog("events.unsubscribe", result);
  }));
  $("clearLog").addEventListener("click", () => {
    lines.length = 0;
    logElement.textContent = "日志已清空。";
  });
  $("readTexts").addEventListener("click", () => run(runReadTexts));
  $("refreshFonts").addEventListener("click", () => run(runLoadFonts));
  $("replaceFont").addEventListener("click", () => run(runReplaceFont));
  $("setFillColor").addEventListener("click", () => run(runSetFillColor));
  $("fitText").addEventListener("click", () => run(runFitText));
  $("submitFeedback").addEventListener("click", () => run(submitFeedback));
  $("checkReleases").addEventListener("click", () => run(checkReleases));
  $("unlock").addEventListener("click", () => {
    forceUnlock("用户点击“强制解锁”。");
  });
  setInterval(checkStaleLock, 1000);

  if (!globalThis.chrome?.webview) {
    setConnection(false, "WebView Bridge 不可用");
    appendLog("初始化失败", "当前页面未运行在 WebView2 中。", true);
  } else {
    setBusy(false);
    const boot = hello().then(() => loadCloudStatus());
    boot.then(() => {
      // 公告失败只影响公告区，不能把连接状态打成离线。
      loadAnnouncements().catch((error) => appendLog("公告加载失败", error.message, true));
    }).catch((error) => {
      setConnection(false, "Bridge 连接失败");
      appendLog("初始化失败", error.message, true);
    });
    // 只有宿主导航带 ?selftest=1 时才跑注入式自测；普通启动完全不受影响。
    // 用 try 包住：静态契约测试在 vm 里跑，没有 location 对象，不能因此报错。
    let selftestRequested = false;
    try {
      selftestRequested = new URLSearchParams((globalThis.location && globalThis.location.search) || "").has("selftest");
    } catch (error) {
      selftestRequested = false;
    }
    if (selftestRequested) {
      // 先静置 15 秒：宿主启动早期会弹“发现多个自动备份文件”询问框，
      // 外部脚本要在这段时间把它关掉；自测提前跑会因为 ActiveDocument 为 null 全盘失败。
      boot
        .then(() => sleep(15000))
        .then(() => runSelfTest())
        .catch((error) => {
          appendLog("SELFTEST", `自测异常：${error.message}`, true);
        });
    }
  }
})();
