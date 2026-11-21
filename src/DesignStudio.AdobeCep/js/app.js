(function () {
  "use strict";

  var cep = new CSInterface();
  var hostSessionId = "";
  var capabilities = [];
  var CAPABILITY_BINDINGS = {
    refresh: "host.getSnapshot"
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
    var log = byId("log");
    if (!log) return;
    var line = "[" + new Date().toLocaleTimeString() + "] " + text;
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
    if (command !== "host.getSnapshot") {
      return Promise.reject(makeError("COMMAND_NOT_ALLOWED", "M2 Adobe 面板只实现 host.getSnapshot。"));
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

  function refreshSnapshot() {
    var button = byId("refresh");
    setBusy(button, true);
    return request("host.getSnapshot", {}).then(function (snapshot) {
      updateSnapshot(snapshot);
      setBusy(button, false);
      setConnection(true, "CEP 已连接");
    }).catch(function (error) {
      appendLog("refresh failed: " + errorText(error));
      setBusy(button, false);
      setConnection(false, "未连接");
    });
  }

  function init() {
    var button = byId("refresh");
    if (button) {
      button.addEventListener("click", function () {
        refreshSnapshot();
      });
    }
    if (!window.__adobe_cep__) {
      appendLog("CEP host bridge is unavailable. Open this panel inside Photoshop or Illustrator.");
      setConnection(false, "未连接");
      return;
    }
    hello().then(function () {
      return refreshSnapshot();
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
