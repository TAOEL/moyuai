(function () {
  "use strict";

  var cep = new CSInterface();
  var hostSessionId = "";
  var capabilities = [];
  var CAPABILITY_BINDINGS = {
    refresh: "host.getSnapshot"
  };
  // 面板允许发给宿主的命令白名单：写命令必须逐条登记，避免把任意字符串当命令转发。
  var ALLOWED_COMMANDS = {
    "host.getSnapshot": true,
    "host.createRectangle": true,
    "host.modifySelection": true
  };

  function byId(id) {
    return document.getElementById(id);
  }

  function makeError(code, message) {
    var error = new Error(message);
    error.code = code;
    return error;
  }

  function errorText(error) {
    if (!error) return "UNKNOWN";
    return (error.code ? error.code + ": " : "") + (error.message || String(error));
  }

  function newRequestId(prefix) {
    return prefix + "-" + Date.now() + "-" + Math.random().toString(16).slice(2, 10);
  }

  function newSessionId() {
    return "adobe-" + Date.now() + "-" + Math.random().toString(16).slice(2, 10);
  }

  function appendLog(text) {
    var line = "[" + new Date().toLocaleTimeString() + "] " + text;
    // 同步落盘：面板窗口取证不稳定，日志必须能从本地文件读到。
    if (window.DesignStudioDiag) window.DesignStudioDiag.append(text);
    var log = byId("log");
    if (!log) return;
    log.value = log.value ? log.value + "\n" + line : line;
    log.scrollTop = log.scrollHeight;
  }

  function setConnection(online, text) {
    var pill = byId("connection");
    if (!pill) return;
    pill.className = "pill " + (online ? "online" : "error");
    pill.textContent = text;
  }

  function applyCapabilities(values) {
    var supported = {};
    var list = Array.isArray(values) ? values : [];
    list.forEach(function (value) {
      supported[String(value)] = true;
    });

    var missing = [];
    Object.keys(CAPABILITY_BINDINGS).forEach(function (id) {
      var capability = CAPABILITY_BINDINGS[id];
      var element = byId(id);
      if (!element) return;
      var enabled = Boolean(supported[capability]);
      element.disabled = !enabled;
      element.setAttribute("aria-disabled", String(!enabled));
      if (enabled) {
        delete element.dataset.unsupported;
      } else {
        element.dataset.unsupported = capability;
        missing.push(capability);
      }
    });

    var notice = byId("capabilityNotice");
    if (!notice) return;
    if (missing.length > 0) {
      notice.hidden = false;
      notice.textContent = "当前宿主缺少能力：" + missing.join("、") + "。相关入口已禁用";
      appendLog("capabilities missing: " + missing.join(", "));
    } else {
      notice.hidden = true;
      notice.textContent = "";
    }
  }

  function setBusy(button, busy) {
    if (!button) return;
    button.disabled = busy || Boolean(button.dataset.unsupported);
    button.textContent = busy ? "读取中…" : "刷新快照";
  }

  function evalScriptJson(script) {
    return new Promise(function (resolve, reject) {
      try {
        cep.evalScript(String(script), function (result) {
          if (result === null || result === undefined) {
            reject(makeError("EVAL_SCRIPT_EMPTY", "JSX returned no value."));
            return;
          }
          var text = String(result);
          if (text.indexOf("EvalScript error") === 0) {
            reject(makeError("EVAL_SCRIPT_ERROR", text));
            return;
          }
          try {
            resolve(JSON.parse(text));
          } catch (error) {
            reject(makeError("INVALID_HOST_RESPONSE", "JSX returned invalid JSON: " + text.slice(0, 160)));
          }
        });
      } catch (error) {
        reject(makeError("EVAL_SCRIPT_EXCEPTION", errorText(error)));
      }
    });
  }

  function hello() {
    return evalScriptJson("DesignStudioBridge.getHostInfo()").then(function (info) {
      if (!info || !info.host) {
        throw makeError("INVALID_HOST_INFO", "JSX host info is incomplete.");
      }
      hostSessionId = newSessionId();
      window.__dsHostName = String(info.host);
      // 发布清单要按宿主版本过滤，先把真实版本存到全局供 cloud.js 读取。
      window.__dsHostVersion = String(info.version || "");
      capabilities = Array.isArray(info.capabilities) ? info.capabilities.map(String) : [];
      applyCapabilities(capabilities);
      setConnection(true, "CEP 已连接");
      appendLog("bridge.hello host=" + info.host + " version=" + info.version);
      appendLog("capabilities=" + capabilities.join(", "));
      return {
        host: String(info.host),
        hostVersion: String(info.version),
        hostSessionId: hostSessionId,
        protocolVersion: "1",
        capabilities: capabilities
      };
    });
  }

  function request(command, payload) {
    if (command === "bridge.hello") return hello();
    if (command === "host.ping") {
      return Promise.resolve({ timestamp: Date.now() });
    }
    if (capabilities.indexOf(command) < 0) {
      return Promise.reject(makeError("UNSUPPORTED_CAPABILITY", "当前宿主未声明能力：" + command));
    }
    if (!ALLOWED_COMMANDS[command]) {
      return Promise.reject(makeError("COMMAND_NOT_ALLOWED", "当前面板未开放命令：" + command));
    }
    if (!hostSessionId) {
      return hello().then(function () {
        return request(command, payload);
      });
    }

    var requestId = newRequestId("req-adobe");
    var envelope = {
      protocolVersion: "1",
      hostSessionId: hostSessionId,
      requestId: requestId,
      command: command,
      payload: payload || {}
    };
    var script = "DesignStudioBridge.handle(" + JSON.stringify(JSON.stringify(envelope)) + ")";

    return evalScriptJson(script).then(function (response) {
      if (!response || response.type !== "response") {
        throw makeError("INVALID_RESPONSE", "Host response envelope is invalid.");
      }
      if (!response.ok) {
        var info = response.error || {};
        throw makeError(String(info.code || "HOST_ERROR"), String(info.message || "Host request failed."));
      }
      return response.data;
    });
  }

  function updateSnapshot(snapshot) {
    if (!snapshot) {
      appendLog("host.getSnapshot returned empty data.");
      return;
    }
    byId("hostName").textContent = snapshot.Host || "—";
    byId("hostVersion").textContent = snapshot.HostVersion || "—";
    byId("documentName").textContent = snapshot.HasDocument
      ? (snapshot.DocumentName || "未命名文档")
      : "无活动文档";
    byId("pageLayer").textContent = snapshot.HasDocument
      ? ((snapshot.ActivePage || "—") + " / " + (snapshot.ActiveLayer || "—"))
      : "—";
    byId("selection").textContent = snapshot.HasDocument
      ? (String(snapshot.SelectionCount || 0) + " 个对象")
      : "—";
    byId("unit").textContent = snapshot.DocumentUnit || "—";

    appendLog(
      "host.getSnapshot doc=" + (snapshot.DocumentName || "-") +
      " page=" + (snapshot.ActivePage || "-") +
      " layer=" + (snapshot.ActiveLayer || "-") +
      " selection=" + (snapshot.SelectionCount || 0)
    );
    if (snapshot.FileName) appendLog("file=" + snapshot.FileName);
    if (snapshot.ReadError) appendLog("ReadError=" + snapshot.ReadError);
  }

  function renderAuth() {
    var cloud = window.DesignStudioCloud;
    if (!cloud) return;
    var view = cloud.view();
    var email = byId("cloudEmail");
    var license = byId("cloudLicense");
    var entitlements = byId("cloudEntitlements");
    if (email) email.textContent = view.loggedIn ? (view.email || "已登录") : "未登录";
    if (license) {
      license.textContent = view.licenseActive
        ? ("已授权 · " + (view.licenseId || "-"))
        : (view.loggedIn ? "待激活" : "—");
    }
    if (entitlements) {
      entitlements.textContent = view.licenseActive
        ? view.entitlements.map(function (item) { return item.key; }).join(", ")
        : "—";
    }
    // C3-A2 入口与授权态联动：未授权时按钮禁用，避免点了才收到 403。
    ["checkReleases", "submitFeedback"].forEach(function (id) {
      var button = byId(id);
      if (!button) return;
      button.disabled = !view.licenseActive;
      button.setAttribute("aria-disabled", String(!view.licenseActive));
    });
    var state = byId("feedbackState");
    if (state && !state.dataset.sticky) {
      state.textContent = view.licenseActive ? "已授权，可提交" : "需要在线授权";
    }
  }

  var dismissedAnnouncements = {};

  function renderAnnouncements(items) {
    var container = byId("announcements");
    if (!container) return;
    var visible = (items || []).filter(function (item) {
      return item && item.announcementId && !dismissedAnnouncements[item.announcementId];
    });
    container.textContent = "";
    if (visible.length === 0) {
      container.hidden = true;
      return;
    }
    container.hidden = false;
    visible.forEach(function (item) {
      var level = (item.level === "warning" || item.level === "critical") ? item.level : "info";
      var row = document.createElement("div");
      row.className = "announcement " + level;
      var heading = document.createElement("strong");
      heading.textContent = item.title || "公告";
      var body = document.createElement("div");
      body.className = "announcement-body";
      body.textContent = item.body || "";
      row.appendChild(heading);
      row.appendChild(body);
      // dismissible=false 的公告不允许关闭（例如强制升级提示）。
      if (item.dismissible !== false) {
        var close = document.createElement("button");
        close.type = "button";
        close.className = "announcement-close";
        close.setAttribute("aria-label", "关闭公告");
        close.textContent = "×";
        close.addEventListener("click", function () {
          dismissedAnnouncements[item.announcementId] = true;
          renderAnnouncements(items);
        });
        row.appendChild(close);
      }
      container.appendChild(row);
    });
  }

  // 公告失败只影响公告区，不影响连接状态与其他卡片。
  function loadAnnouncements() {
    var cloud = window.DesignStudioCloud;
    if (!cloud || !cloud.view().licenseActive) {
      renderAnnouncements([]);
      return Promise.resolve([]);
    }
    return cloud.announcements().then(function (items) {
      renderAnnouncements(items);
      appendLog("cloud.announcements count=" + items.length);
      return items;
    }).catch(function (error) {
      renderAnnouncements([]);
      appendLog("cloud.announcements failed: " + errorText(error));
      return [];
    });
  }

  // 只读清单，不自动下载/安装：安装必须由用户自己下载后手动完成。
  function checkReleases() {
    var cloud = window.DesignStudioCloud;
    if (!cloud || !cloud.view().licenseActive) {
      appendLog("检查更新需要在线授权");
      return;
    }
    var button = byId("checkReleases");
    var state = byId("releaseState");
    var list = byId("releaseList");
    if (button) button.disabled = true;
    if (state) state.textContent = "检查中…";
    cloud.releases().then(function (data) {
      var available = (data.releases || []).filter(function (item) {
        return item && !item.withdrawn;
      });
      list.textContent = "";
      if (available.length === 0) {
        if (state) state.textContent = "暂无可用版本";
        return;
      }
      var latest = available[0];
      if (state) state.textContent = "最新 " + latest.version;
      available.slice(0, 3).forEach(function (release) {
        var row = document.createElement("div");
        row.className = "notice-row";
        var heading = document.createElement("strong");
        heading.textContent = release.version + " · " + (release.channel || "stable");
        row.appendChild(heading);
        var detail = document.createElement("div");
        var parts = [];
        if (release.minHostVersion) parts.push("需要宿主 ≥ " + release.minHostVersion);
        if (release.sizeBytes) parts.push((Number(release.sizeBytes) / 1048576).toFixed(1) + " MB");
        if (release.sha256) parts.push("sha256 " + String(release.sha256).slice(0, 12) + "…");
        detail.textContent = parts.join(" · ") || "无附加信息";
        row.appendChild(detail);
        if (release.downloadUrl) {
          var link = document.createElement("div");
          link.textContent = "下载：" + release.downloadUrl;
          row.appendChild(link);
        }
        list.appendChild(row);
      });
      appendLog("cloud.releases count=" + available.length + " latest=" + latest.version);
    }).catch(function (error) {
      if (state) state.textContent = "检查失败";
      appendLog("cloud.releases failed: " + errorText(error));
    }).then(function () {
      if (button) button.disabled = false;
    });
  }

  // 服务端只回原因类别（prohibited:fraud 等），这里翻成中文给用户看；
  // 不做内容判断、不显示命中词，避免把规则变成"猜词游戏"。
  var REJECT_REASON_LABELS = {
    "prohibited:fraud": "疑似欺诈/刷单类内容",
    "prohibited:gambling": "疑似博彩类内容",
    "prohibited:adult": "疑似色情类内容",
    "prohibited:contraband": "疑似违禁品交易内容",
    "spam:repeated-characters": "内容重复刷屏"
  };

  function rejectReasonText(error) {
    var details = error && error.details;
    var reasons = details && details.reasons;
    if (!reasons || !reasons.length) return "";
    var labels = [];
    for (var i = 0; i < reasons.length; i++) {
      var value = String(reasons[i] || "");
      if (value.indexOf("link-flood") === 0) {
        labels.push("链接过多");
      } else if (REJECT_REASON_LABELS[value]) {
        labels.push(REJECT_REASON_LABELS[value]);
      }
    }
    if (!labels.length) return "";
    return "提交失败：" + labels.join("、") + "，请修改后再试";
  }

  function submitFeedback() {
    var cloud = window.DesignStudioCloud;
    if (!cloud || !cloud.view().licenseActive) {
      appendLog("提交反馈需要在线授权");
      return;
    }
    var category = byId("feedbackCategory").value;
    var message = byId("feedbackMessage").value;
    var button = byId("submitFeedback");
    var state = byId("feedbackState");
    if (button) button.disabled = true;
    if (state) {
      state.dataset.sticky = "true";
      state.textContent = "提交中…";
    }
    cloud.feedback(category, message).then(function (data) {
      byId("feedbackMessage").value = "";
      if (state) state.textContent = "已收到 · " + data.feedbackId;
      appendLog("cloud.feedback ok id=" + data.feedbackId);
    }).catch(function (error) {
      // 服务端按内容幂等，失败后重试不会写两条。
      if (state) state.textContent = rejectReasonText(error) || "提交失败，可修正后重试";
      appendLog("cloud.feedback failed: " + errorText(error));
    }).then(function () {
      if (button) button.disabled = false;
    });
  }

  function runCloudAction(name, action, button) {
    if (button) button.disabled = true;
    appendLog(name + " start");
    return action().then(function (result) {
      appendLog(name + " ok");
      renderAuth();
      // 登录或激活成功后授权态可能变了，公告可能才开始可见。
      loadAnnouncements();
      if (button) button.disabled = false;
      return result;
    }).catch(function (error) {
      appendLog(name + " failed: " + errorText(error));
      renderAuth();
      if (button) button.disabled = false;
      throw error;
    });
  }

  function refreshSnapshot() {
    var button = byId("refresh");
    setBusy(button, true);
    // C4 步骤 4 门禁：只读快照同样先过在线授权与权益校验。
    appendLog("refresh: gate check start");
    return window.DesignStudioCloud.ensureAccess("core.app").then(function () {
      appendLog("refresh: gate ok, request snapshot");
      return request("host.getSnapshot", {});
    }).then(function (snapshot) {
      updateSnapshot(snapshot);
      setBusy(button, false);
      setConnection(true, "CEP 已连接");
      renderAuth();
    }).catch(function (error) {
      appendLog("refresh failed at " + (error && error.stage ? error.stage : "unknown") + ": " + errorText(error));
      appendLog("refresh detail: name=" + (error && error.name) + " stack=" + String((error && error.stack) || "-").split("\n")[0]);
      setBusy(button, false);
      setConnection(false, error && error.code === "LOGIN_REQUIRED" ? "待登录" : "未授权");
      renderAuth();
    });
  }

  // C4 步骤 5 取证：%APPDATA%\DesignStudioCep\selftest.json 存在且 auto=true 时，
  // 面板启动后自动跑一遍“建矩形 → 改宽 → 读回”并落盘。本机面板 GUI 无法脚本驱动，
  // 只能靠这条本地流程拿到真实宿主证据，正式包不会带这段。
  function readLocalText(name) {
    // 直接拿原始字符串：DS_READ_TEXT 返回的是纯文本，套一层 JSON.stringify 再解析
    // 会在 ExtendScript 里抛 EvalScript error，所以这里绕开 evalScriptJson。
    return new Promise(function (resolve) {
      try {
        var bridge = new CSInterface();
        bridge.evalScript("DS_READ_TEXT(" + JSON.stringify(name) + ")", function (result) {
          if (!result || result === "EvalScript error.") {
            appendLog("read local text failed: " + name);
            resolve("");
            return;
          }
          resolve(String(result));
        });
      } catch (error) {
        appendLog("read local text exception: " + name + " " + errorText(error));
        resolve("");
      }
    });
  }

  function formatValue(value) {
    var number = Number(value);
    if (!isFinite(number)) return "-";
    return String(Math.round(number * 1000) / 1000);
  }

  function describeShape(shape) {
    if (!shape) return "null";
    return "x=" + formatValue(shape.PositionX) +
      " y=" + formatValue(shape.PositionY) +
      " w=" + formatValue(shape.Width) +
      " h=" + formatValue(shape.Height) +
      " type=" + String(shape.Type || "-");
  }

  // 取证专用：selftest 前按名字切到目标文档。AI 启动时崩溃恢复文档会抢活动窗口，
  // 不切的话三步写入会落进用户的恢复文档而不是测试画布。找不到目标就中止，宁可不跑也不写错文档。
  function activateDocument(name) {
    return new Promise(function (resolve, reject) {
      var script = "(function(){var n=" + JSON.stringify(name) +
        ";for(var i=0;i<app.documents.length;i++){if(app.documents[i].name===n){app.activeDocument=app.documents[i];return app.activeDocument.name;}}return '';})()";
      try {
        new CSInterface().evalScript(script, function (result) {
          var text = String(result || "");
          if (text === name) {
            appendLog("selftest activate ok: " + text);
            resolve();
          } else {
            reject(makeError("HOST_STATE_CONFLICT", "selftest 目标文档未打开 want=" + name + " got=" + text));
          }
        });
      } catch (error) {
        reject(makeError("EVAL_SCRIPT_ERROR", errorText(error)));
      }
    });
  }

  function runSelftest() {
    // 正式包由 product-mode.js 置 true 后整段跳过：取证免登录路径绝不能进对外包。
    if (window.__DS_PRODUCT_MODE) return Promise.resolve(null);
    return readLocalText("selftest.json").then(function (raw) {
      if (!raw) return null;
      var plan = null;
      try {
        plan = JSON.parse(raw);
      } catch (error) {
        appendLog("selftest skipped: invalid json");
        return null;
      }
      if (!plan || plan.auto !== true) return null;
      appendLog("selftest start");
      return window.DesignStudioCloud.ensureAccess("core.app").then(function () {
        appendLog("selftest: gate ok");
        var chain = Promise.resolve();
        if (plan.activate) {
          chain = chain.then(function () {
            return activateDocument(plan.activate);
          });
        }
        if (plan.create) {
          chain = chain.then(function () {
            return request("host.createRectangle", plan.create).then(function (shape) {
              appendLog("selftest create ok: " + describeShape(shape));
            });
          });
        }
        if (plan.modify) {
          chain = chain.then(function () {
            return request("host.modifySelection", plan.modify).then(function (shape) {
              appendLog("selftest modify ok: " + describeShape(shape));
            });
          });
        }
        if (plan.modify2) {
          chain = chain.then(function () {
            return request("host.modifySelection", plan.modify2).then(function (shape) {
              appendLog("selftest translate ok: " + describeShape(shape));
            });
          });
        }
        // 取证专用：本机 CEP 面板收不到鼠标点击事件，反馈提交只能靠启动时的自动流程补跑。
        // 只在 selftest.json 显式给出 feedback.message 时执行；正式包被 product-mode 整段跳过。
        if (plan.feedback && plan.feedback.message) {
          chain = chain.then(function () {
            return window.DesignStudioCloud.feedback(
              plan.feedback.category || "bug",
              plan.feedback.message
            ).then(function (data) {
              appendLog("selftest feedback ok id=" + data.feedbackId);
            });
          });
        }
        return chain.then(function () {
          return request("host.getSnapshot", {});
        }).then(function (snapshot) {
          updateSnapshot(snapshot);
        });
      }).then(function () {
        appendLog("selftest done");
      }).catch(function (error) {
        appendLog("selftest failed: " + errorText(error));
      });
    });
  }

  function refreshNow() {
    return refreshSnapshot().then(function () {
      return runSelftest();
    });
  }

  // C4 步骤 4 探针：确认 CEP 运行时是否具备门禁所需的三项能力。
  // 只做本地只读探测，不发送任何真实凭据，也不写业务数据。
  function probeStorage() {
    var previous = "none";
    try {
      previous = window.localStorage.getItem("ds-c4-probe") || "none";
      window.localStorage.setItem("ds-c4-probe", new Date().toISOString());
    } catch (error) {
      return "storage=failed " + errorText(error);
    }
    return "storage=ok previous=" + previous;
  }

  function probeRsa() {
    if (!window.crypto || !window.crypto.subtle) return Promise.resolve("subtle=absent");
    return window.crypto.subtle.generateKey(
      { name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" },
      true,
      ["sign", "verify"]
    ).then(function (pair) {
      var data = new TextEncoder().encode("designstudio-c4-probe");
      return window.crypto.subtle.sign("RSASSA-PKCS1-v1_5", pair.privateKey, data).then(function (signature) {
        return window.crypto.subtle.verify("RSASSA-PKCS1-v1_5", pair.publicKey, signature, data);
      });
    }).then(function (verified) {
      return "subtle=present rsa2048-pkcs1-sign-verify=" + verified;
    }).catch(function (error) {
      return "subtle=present rsa-failed=" + errorText(error);
    });
  }

  function probeFetch() {
    // 自定义请求头会触发 CORS 预检：既能证明请求到达服务端，也能看出跨源是否放行。
    return fetch("http://127.0.0.1:3000/health", {
      method: "GET",
      headers: { "X-DesignStudio-Probe": "c4" },
      cache: "no-store"
    }).then(function (response) {
      var acao = response.headers.get("access-control-allow-origin") || "none";
      return "fetch=ok status=" + response.status + " acao=" + acao;
    }).catch(function (error) {
      return "fetch=blocked " + errorText(error);
    });
  }

  function runEnvProbe() {
    var button = byId("envProbe");
    if (button) {
      button.disabled = true;
      button.textContent = "探测中…";
    }
    appendLog("env probe start origin=" + location.origin);
    appendLog(probeStorage());
    return Promise.all([probeRsa(), probeFetch()]).then(function (results) {
      results.forEach(function (line) {
        appendLog(line);
      });
      appendLog("env probe done");
      if (button) {
        button.disabled = false;
        button.textContent = "环境探针";
      }
    });
  }

  function init() {
    var button = byId("refresh");
    if (button) {
      button.addEventListener("click", function () {
        refreshSnapshot();
      });
    }
    var probeButton = byId("envProbe");
    if (probeButton) {
      // 环境探针只用于开发取证（会打回环 health、写 localStorage），正式包直接藏掉，
      // 避免交付物里留一个能被误点的诊断入口。
      if (window.__DS_PRODUCT_MODE) {
        probeButton.style.display = "none";
      } else {
        probeButton.addEventListener("click", function () {
          runEnvProbe();
        });
      }
    }
    var loginButton = byId("cloudLogin");
    if (loginButton) {
      loginButton.addEventListener("click", function () {
        var email = byId("cloudEmailInput").value.trim();
        var password = byId("cloudPasswordInput").value;
        runCloudAction("cloud.login", function () {
          return window.DesignStudioCloud.login(email, password);
        }, loginButton).catch(function () {});
      });
    }
    var activateButton = byId("cloudActivate");
    if (activateButton) {
      activateButton.addEventListener("click", function () {
        var code = byId("cloudCodeInput").value;
        runCloudAction("cloud.activate", function () {
          return window.DesignStudioCloud.activate(code);
        }, activateButton).catch(function () {});
      });
    }
    var releaseButton = byId("checkReleases");
    if (releaseButton) releaseButton.addEventListener("click", checkReleases);
    var feedbackButton = byId("submitFeedback");
    if (feedbackButton) feedbackButton.addEventListener("click", submitFeedback);
    renderAuth();
    // 落盘通道自检：仅开发形态输出；正式包没有 diag.js，输出这一行只会显示 undefined。
    if (!window.__DS_PRODUCT_MODE) {
      appendLog("diag node=" + (window.DesignStudioDiag && window.DesignStudioDiag.node) + " path=" + (window.DesignStudioDiag && window.DesignStudioDiag.path));
    }
    if (!window.__adobe_cep__) {
      appendLog("CEP host bridge is unavailable. Open this panel inside Photoshop or Illustrator.");
      setConnection(false, "未连接");
      return;
    }
    hello().then(function () {
      renderAuth();
      loadAnnouncements();
      var view = window.DesignStudioCloud.view();
      if (view.licenseActive) return refreshNow();
      appendLog("未授权：请先登录并激活，再刷新快照");
      // PoC：若本机放了开发会话文件，就自动登录并继续跑一次快照，免去人工点击。
      // 正式包（__DS_PRODUCT_MODE=true）必须走登录/激活界面，不能自动登录。
      if (window.__DS_PRODUCT_MODE) return null;
      if (!window.DesignStudioCloud.devBootstrap) return null;
      return window.DesignStudioCloud.devBootstrap().then(function (state) {
        if (!state) return null;
        appendLog("dev bootstrap ok");
        renderAuth();
        return refreshNow();
      }, function (error) {
        // 自动登录失败也要继续跑快照，让门禁给出明确的拒绝原因，便于取证。
        appendLog("dev bootstrap failed: " + errorText(error));
        return refreshNow();
      });
    }).catch(function (error) {
      appendLog("hello failed: " + errorText(error));
      setConnection(false, "未连接");
    });
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", init);
  } else {
    init();
  }
})();
