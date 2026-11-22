/*
 * 面板诊断落盘（仅 PoC/开发期）。
 * 背景：这台机器上 PS 的 CEP 面板窗口截图与滚动不稳定，验收需要一份可读的日志文件。
 * 通道优先级：CEP Node（若 manifest 开启了 --enable-nodejs）→ ExtendScript（DS_DIAG_*）。
 * 生产包移除诊断开关后，本模块自动降级为无操作，不影响面板主流程。
 */
(function () {
  var nodeFs = null;
  var nodePath = null;
  var nodeFilePath = null;
  var MAX_LINES = 600;

  try {
    var nodeRequire = null;
    if (typeof require === "function") {
      nodeRequire = require;
    } else if (window.cep_node && typeof window.cep_node.require === "function") {
      nodeRequire = window.cep_node.require;
    }
    if (nodeRequire) {
      nodeFs = nodeRequire("fs");
      nodePath = nodeRequire("path");
      var base = (typeof process !== "undefined" && process.env)
        ? (process.env.LOCALAPPDATA || process.env.APPDATA || "")
        : "";
      if (base) {
        var dir = nodePath.join(base, "DesignStudioCep");
        if (!nodeFs.existsSync(dir)) {
          nodeFs.mkdirSync(dir, { recursive: true });
        }
        nodeFilePath = nodePath.join(dir, "panel-diag.log");
      }
    }
  } catch (error) {
    nodeFs = null;
    nodePath = null;
    nodeFilePath = null;
  }

  var csInterface = null;
  try {
    if (window.CSInterface) {
      csInterface = new window.CSInterface();
    }
  } catch (error) {
    csInterface = null;
  }

  function stamp() {
    var now = new Date();
    function pad(value) { return value < 10 ? "0" + value : String(value); }
    return now.getFullYear() + "-" + pad(now.getMonth() + 1) + "-" + pad(now.getDate())
      + " " + pad(now.getHours()) + ":" + pad(now.getMinutes()) + ":" + pad(now.getSeconds());
  }

  function trimIfTooLong() {
    if (!nodeFs || !nodeFilePath) return;
    try {
      var lines = nodeFs.readFileSync(nodeFilePath, "utf8").split(/\r?\n/);
      if (lines.length > MAX_LINES) {
        nodeFs.writeFileSync(nodeFilePath, lines.slice(lines.length - MAX_LINES).join("\n"), "utf8");
      }
    } catch (error) {
      // 读失败就保留原文件，下次追加继续。
    }
  }

  // ExtendScript 回退：JSX 里的 DS_DIAG_APPEND 直接写同一份文件。
  function viaExtendScript(script) {
    if (!csInterface || typeof csInterface.evalScript !== "function") return false;
    try {
      csInterface.evalScript(script, function () {});
      return true;
    } catch (error) {
      return false;
    }
  }

  window.DesignStudioDiag = {
    enabled: !!(nodeFilePath || csInterface),
    node: !!nodeFilePath,
    path: nodeFilePath || "SCRIPT:DS_DIAG_file",
    append: function (text) {
      var line = "[" + stamp() + "] " + String(text);
      if (nodeFs && nodeFilePath) {
        try {
          nodeFs.appendFileSync(nodeFilePath, line + "\n", "utf8");
          trimIfTooLong();
          return;
        } catch (error) {
          // Node 写失败时继续尝试 ExtendScript 通道。
        }
      }
      viaExtendScript("DS_DIAG_APPEND(" + JSON.stringify(line) + ")");
    },
    reset: function (header) {
      var line = "[" + stamp() + "] " + String(header || "panel start");
      if (nodeFs && nodeFilePath) {
        try {
          nodeFs.writeFileSync(nodeFilePath, line + "\n", "utf8");
          return;
        } catch (error) {
          // 同上，退到 ExtendScript。
        }
      }
      viaExtendScript("DS_DIAG_RESET(" + JSON.stringify(line) + ")");
    }
  };

  window.DesignStudioDiag.reset("panel boot node=" + (nodeFilePath ? "on" : "off") + " href=" + window.location.href);
})();
