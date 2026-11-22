/* DESIGN STUDIO M2 CEP Bridge. ExtendScript ES3 only.
 * No JSON dependency: ExtendScript does not guarantee a native JSON object.
 * The panel sends one controlled request shape; responses are assembled here.
 */
var DesignStudioBridge = (function () {
  var KNOWN_COMMANDS = {
    "host.getSnapshot": true,
    "host.createRectangle": true,
    "host.modifySelection": true,
    "events.subscribe": true,
    "events.unsubscribe": true,
    "font.list": true,
    "text.list": true,
    "text.replaceFont": true,
    "text.fitSize": true,
    "text.setFillColor": true
  };
  // 能力清单必须与实际实现的命令一致：面板按此决定按钮是否可用，
  // 声明了却没实现会让上层以为能写，实际返回 UNSUPPORTED_CAPABILITY。
  var CAPABILITIES = ["host.getSnapshot", "host.createRectangle", "host.modifySelection"];

  function hostName() {
    var name = String(app.name || "");
    if (name.indexOf("Photoshop") >= 0) return "Adobe Photoshop 2026";
    if (name.indexOf("Illustrator") >= 0) return "Adobe Illustrator 2026";
    return name || "Adobe Unknown";
  }

  function unitName(doc) {
    var raw = "";
    try {
      raw = String(app.preferences.rulerUnits || "");
    } catch (e) {
      raw = "";
    }
    if (!raw || raw === "undefined" || raw === "null" || raw === "[object Object]") {
      try {
        raw = String(doc.rulerUnits || "");
      } catch (e) {
        raw = "";
      }
    }
    raw = raw.toLowerCase();
    if (raw.indexOf("millimeter") >= 0 || raw === "mm") return "mm";
    if (raw.indexOf("centimeter") >= 0 || raw === "cm") return "cm";
    if (raw.indexOf("inch") >= 0 || raw === "in") return "in";
    if (raw.indexOf("point") >= 0 || raw === "pt") return "pt";
    if (raw.indexOf("pica") >= 0 || raw === "pc") return "pc";
    if (raw.indexOf("pixel") >= 0 || raw === "px") return "px";
    return raw || null;
  }

  function quote(value) {
    var text = String(value);
    var out = "\"";
    for (var i = 0; i < text.length; i += 1) {
      var ch = text.charAt(i);
      var code = text.charCodeAt(i);
      if (ch === "\"") out += "\\\"";
      else if (ch === "\\") out += "\\\\";
      else if (ch === "\n") out += "\\n";
      else if (ch === "\r") out += "\\r";
      else if (ch === "\t") out += "\\t";
      else if (code < 32) out += "\\u" + hex4(code);
      else out += ch;
    }
    return out + "\"";
  }

  function hex4(number) {
    var text = number.toString(16);
    while (text.length < 4) text = "0" + text;
    return text;
  }

  function numberJson(value) {
    var number = Number(value);
    return isFinite(number) ? String(number) : "0";
  }

  function nullableQuote(value) {
    if (value === null || value === undefined) return "null";
    return quote(value);
  }

  function shapeJson(shape) {
    return "{" +
      "\"StaticId\":" + numberJson(shape.StaticId) + "," +
      "\"Name\":" + quote(shape.Name) + "," +
      "\"Type\":" + quote(shape.Type) + "," +
      "\"PositionX\":" + numberJson(shape.PositionX) + "," +
      "\"PositionY\":" + numberJson(shape.PositionY) + "," +
      "\"Width\":" + numberJson(shape.Width) + "," +
      "\"Height\":" + numberJson(shape.Height) +
      "}";
  }

  function snapshotJson(snapshot) {
    return "{" +
      "\"Host\":" + quote(snapshot.Host) + "," +
      "\"HostVersion\":" + quote(snapshot.HostVersion) + "," +
      "\"ProcessId\":" + numberJson(snapshot.ProcessId) + "," +
      "\"HasDocument\":" + (snapshot.HasDocument ? "true" : "false") + "," +
      "\"DocumentName\":" + nullableQuote(snapshot.DocumentName) + "," +
      "\"FileName\":" + nullableQuote(snapshot.FileName) + "," +
      "\"PageCount\":" + numberJson(snapshot.PageCount) + "," +
      "\"ActivePage\":" + nullableQuote(snapshot.ActivePage) + "," +
      "\"ActivePageIndex\":" + numberJson(snapshot.ActivePageIndex) + "," +
      "\"ActiveLayer\":" + nullableQuote(snapshot.ActiveLayer) + "," +
      "\"DocumentUnit\":" + nullableQuote(snapshot.DocumentUnit) + "," +
      "\"SelectionCount\":" + numberJson(snapshot.SelectionCount) + "," +
      "\"SelectedShape\":" + (snapshot.SelectedShape ? shapeJson(snapshot.SelectedShape) : "null") + "," +
      "\"ReadError\":" + nullableQuote(snapshot.ReadError) +
      "}";
  }

  function emptySnapshot() {
    return {
      Host: hostName(),
      HostVersion: String(app.version),
      ProcessId: 0,
      HasDocument: false,
      DocumentName: null,
      FileName: null,
      PageCount: 0,
      ActivePage: null,
      ActivePageIndex: 0,
      ActiveLayer: null,
      DocumentUnit: null,
      SelectionCount: 0,
      SelectedShape: null,
      ReadError: null
    };
  }

  function isPhotoshop() {
    return String(app.name || "").indexOf("Photoshop") >= 0;
  }

  // C4-14 方案 A：快照对外报“中心点 + 文档标尺单位”。
  // AI 脚本坐标固定为点，需要乘回标尺单位；PS 的 bounds 与 doc.height
  // 同为标尺单位，不需要换算。未知单位按点处理并向上层保持 ReadError 为空，
  // 因为标尺单位通常可信，强行报错会让只读快照整块失效。
  function rulerUnitFactor(doc) {
    var unit = unitName(doc);
    if (unit === "mm") return 72.0 / 25.4;
    if (unit === "cm") return 72.0 / 2.54;
    if (unit === "in") return 72.0;
    if (unit === "pc") return 12.0;
    if (unit === "pt" || unit === "px") return 1.0;
    return 1.0;
  }

  function readSelectedShape(doc) {
    try {
      if (isPhotoshop()) {
        var bounds = null;
        try {
          bounds = doc.selection.bounds;
        } catch (e) {
          /* No active selection is normal; do not surface it as ReadError. */
          return { shape: null, error: null };
        }
        if (!bounds || bounds.length < 4) return { shape: null, error: null };
        var left = Number(bounds[0]);
        var top = Number(bounds[1]);
        var right = Number(bounds[2]);
        var bottom = Number(bounds[3]);
        if (right <= left || bottom <= top) return { shape: null, error: null };
        // PS 原点在画布左上、y 向下；契约 y 向上，故用画布高反算中心 Y。
        // doc.height 与 bounds 同为当前标尺单位，数值可直接混用。
        var canvasHeight = Number(doc.height);
        return {
          shape: {
            StaticId: 0,
            Name: "Selection",
            Type: "selection",
            PositionX: (left + right) / 2,
            PositionY: canvasHeight - (top + bottom) / 2,
            Width: right - left,
            Height: bottom - top
          },
          error: null
        };
      }
      var selection = doc.selection;
      if (!selection || selection.length < 1) return { shape: null, error: null };
      // AI 的 geometricBounds 顺序是 [left, top, right, bottom] 且 y 向上
      // （2026-11-21 探测：矩形 [20,50,60,30]）。visibleBounds 含描边外扩，
      // 快照必须用 geometricBounds 才能与尺寸一致。
      var aiBounds = selection[0].geometricBounds;
      if (!aiBounds || aiBounds.length < 4) return { shape: null, error: null };
      var aiLeft = Number(aiBounds[0]);
      var aiTop = Number(aiBounds[1]);
      var aiRight = Number(aiBounds[2]);
      var aiBottom = Number(aiBounds[3]);
      if (aiRight <= aiLeft || aiTop <= aiBottom) return { shape: null, error: null };
      var factor = rulerUnitFactor(doc);
      return {
        shape: {
          StaticId: 0,
          Name: "Selection",
          Type: "selection",
          PositionX: ((aiLeft + aiRight) / 2) * factor,
          PositionY: ((aiTop + aiBottom) / 2) * factor,
          Width: (aiRight - aiLeft) * factor,
          Height: (aiTop - aiBottom) * factor
        },
        error: null
      };
    } catch (e) {
      return { shape: null, error: String(e) };
    }
  }

  function snapshot() {
    var result = emptySnapshot();
    var readError = null;
    var doc = null;

    function read(fn, fallback) {
      try {
        return fn();
      } catch (e) {
        if (!readError) readError = String(e);
        return fallback;
      }
    }

    function readQuiet(fn, fallback) {
      try {
        return fn();
      } catch (e) {
        return fallback;
      }
    }

    try {
      if (app.documents && app.documents.length > 0) doc = app.activeDocument;
    } catch (e) {
      if (!readError) readError = String(e);
    }
    if (!doc) {
      result.ReadError = readError;
      return result;
    }

    result.HasDocument = true;
    result.DocumentName = read(function () { return String(doc.name); }, null);
    result.FileName = readQuiet(function () {
      var file = doc.fullName;
      if (!file || file.exists !== true) return null;
      return String(file.fsName);
    }, null);
    result.ActiveLayer = read(function () { return String(doc.activeLayer.name); }, null);
    result.DocumentUnit = unitName(doc);

    if (isPhotoshop()) {
      result.PageCount = 1;
      result.ActivePage = "Canvas";
      result.ActivePageIndex = 1;
    } else {
      result.PageCount = read(function () { return doc.artboards.length; }, 0);
      result.ActivePage = read(function () { return String(doc.artboards[0].name); }, null);
      result.ActivePageIndex = read(function () {
        return doc.artboards.getActiveArtboardIndex() + 1;
      }, 1);
    }

    var selected = readSelectedShape(doc);
    result.SelectedShape = selected.shape;
    result.SelectionCount = selected.shape ? 1 : 0;
    if (!readError && selected.error) readError = selected.error;
    result.ReadError = readError;
    return result;
  }

  function readStringField(text, name) {
    var pattern = new RegExp("\"" + name + "\"\\s*:\\s*\"([^\"\\\\]*)\"");
    var match = pattern.exec(text);
    return match ? match[1] : "";
  }

  // 写命令的数值参数：只接受纯数字（不接受字符串或表达式），避免把外部 JSON 当脚本执行。
  function readNumberField(text, name) {
    var pattern = new RegExp("\"" + name + "\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?)");
    var match = pattern.exec(text);
    return match ? Number(match[1]) : null;
  }

  // 文档单位 → 像素。C4 探测已证实 PS 的 selection.select() 纯数字按“像素”解释，
  // 而快照 bounds 的数值随标尺单位，所以写入前必须按文档分辨率换算一次。
  function pxPerUnit(doc) {
    var unit = unitName(doc);
    var dpi = Number(doc.resolution);
    if (!isFinite(dpi) || dpi <= 0) dpi = 72;
    if (unit === "mm") return dpi / 25.4;
    if (unit === "cm") return dpi / 2.54;
    if (unit === "in") return dpi;
    if (unit === "pt") return dpi / 72;
    if (unit === "pc") return dpi / 6;
    return 1;
  }

  function activeDocumentOrFail() {
    if (!app.documents || app.documents.length < 1) {
      throw new Error("NO_DOCUMENT: 当前宿主没有打开的文档");
    }
    return app.activeDocument;
  }

  // 按“中心点 + 宽高”（单位=文档单位，y 向上）写入矩形选区，写完立刻读回校验。
  function selectRectCentered(x, y, width, height) {
    var doc = activeDocumentOrFail();
    var factor = pxPerUnit(doc);
    var canvasHeight = Number(doc.height);
    var left = (x - width / 2) * factor;
    var right = (x + width / 2) * factor;
    // PS 画布原点在左上、y 向下，故用画布高反算上下边。
    var top = (canvasHeight - y - height / 2) * factor;
    var bottom = (canvasHeight - y + height / 2) * factor;
    if (!(right > left) || !(bottom > top)) {
      throw new Error("INVALID_ARGUMENT: 矩形尺寸无效或落在画布外");
    }
    // PS 的 select() 需要围成多边形的点序列，两点"矩形"在部分版本会被当成空选区，
    // 因此显式给出四个角点，顺序保持顺时针。
    var points = [[left, top], [right, top], [right, bottom], [left, bottom]];
    try {
      doc.selection.select(points, SelectionType.REPLACE);
    } catch (e) {
      // 少数版本不接受 SelectionType 参数，退回单参数调用。
      doc.selection.select(points);
    }
    var selected = readSelectedShape(doc);
    if (selected.error) throw new Error("HOST_DISPATCH_FAILED: " + selected.error);
    if (!selected.shape) {
      // 失败时把实际坐标与单位带出来，否则只能看到一句“读回为空”，无法判断是单位还是坐标问题。
      throw new Error(
        "EMPTY_SELECTION: 选区写入后读回为空 left=" + left + " top=" + top +
        " right=" + right + " bottom=" + bottom +
        " unit=" + String(unitName(doc) || "-") +
        " dpi=" + String(doc.resolution)
      );
    }
    return selected.shape;
  }

  function modifySelectionShape(params) {
    var doc = activeDocumentOrFail();
    var current = readSelectedShape(doc).shape;
    if (!current) throw new Error("NO_SELECTION: 当前没有可修改的选区");
    var width = params.width === null ? current.Width : params.width;
    var height = params.height === null ? current.Height : params.height;
    var x = current.PositionX + (params.deltaX === null ? 0 : params.deltaX);
    var y = current.PositionY + (params.deltaY === null ? 0 : params.deltaY);
    if (!(width > 0) || !(height > 0)) {
      throw new Error("INVALID_ARGUMENT: 修改后宽高必须大于 0");
    }
    return selectRectCentered(x, y, width, height);
  }

  // 把内部异常里的“CODE: 说明”拆成契约错误码；拆不出来就按调度失败上报。
  function errorCodeOf(error) {
    var text = String(error && error.message ? error.message : error);
    var idx = text.indexOf(":");
    if (idx > 0 && idx <= 40) return text.slice(0, idx);
    return "HOST_DISPATCH_FAILED";
  }

  function capabilitiesJson() {
    var parts = [];
    for (var i = 0; i < CAPABILITIES.length; i += 1) parts.push(quote(CAPABILITIES[i]));
    return parts.join(",");
  }

  function readProtocol(text) {
    var match = text.match(/"protocolVersion"\s*:\s*"([^"]+)"/);
    if (!match) match = text.match(/"protocolVersion"\s*:\s*([0-9]+)/);
    return match ? match[1] : "";
  }

  function success(requestId, hostSessionId, dataJson) {
    return "{" +
      "\"type\":\"response\"," +
      "\"requestId\":" + quote(requestId) + "," +
      "\"ok\":true," +
      "\"hostSessionId\":" + quote(hostSessionId) + "," +
      "\"data\":" + dataJson +
      "}";
  }

  function failure(requestId, hostSessionId, code, message) {
    return "{" +
      "\"type\":\"response\"," +
      "\"requestId\":" + quote(requestId) + "," +
      "\"ok\":false," +
      "\"hostSessionId\":" + quote(hostSessionId) + "," +
      "\"error\":{" +
      "\"code\":" + quote(code) + "," +
      "\"message\":" + quote(message) +
      "}" +
      "}";
  }

  return {
    getHostInfo: function () {
      return "{" +
        "\"host\":" + quote(hostName()) + "," +
        "\"version\":" + quote(String(app.version)) + "," +
        "\"capabilities\":[" + capabilitiesJson() + "]" +
        "}";
    },

    handle: function (json) {
      var text = String(json || "");
      var requestId = readStringField(text, "requestId");
      var hostSessionId = readStringField(text, "hostSessionId");
      var command = readStringField(text, "command");
      var protocolVersion = readProtocol(text);

      if (text.indexOf("{") < 0 || text.lastIndexOf("}") < 0) {
        return failure(requestId, hostSessionId, "INVALID_MESSAGE", "Bridge request is not a JSON object.");
      }
      if (requestId.length < 1 || requestId.length > 80) {
        return failure(requestId, hostSessionId, "INVALID_MESSAGE", "requestId missing or too long.");
      }
      if (protocolVersion !== "1") {
        return failure(requestId, hostSessionId, "PROTOCOL_MISMATCH", "Only protocolVersion=1 is supported.");
      }
      if (command === "host.getSnapshot") {
        return success(requestId, hostSessionId, snapshotJson(snapshot()));
      }
      if (command === "host.createRectangle") {
        try {
          var created = selectRectCentered(
            readNumberField(text, "x"),
            readNumberField(text, "y"),
            readNumberField(text, "width"),
            readNumberField(text, "height")
          );
          return success(requestId, hostSessionId, shapeJson(created));
        } catch (e) {
          return failure(requestId, hostSessionId, errorCodeOf(e), String(e));
        }
      }
      if (command === "host.modifySelection") {
        try {
          var argWidth = readNumberField(text, "width");
          var argHeight = readNumberField(text, "height");
          var argDeltaX = readNumberField(text, "deltaX");
          var argDeltaY = readNumberField(text, "deltaY");
          if (argWidth === null && argHeight === null && argDeltaX === null && argDeltaY === null) {
            return failure(requestId, hostSessionId, "INVALID_ARGUMENT", "至少提供 width / height / deltaX / deltaY 之一");
          }
          var changed = modifySelectionShape({
            width: argWidth,
            height: argHeight,
            deltaX: argDeltaX,
            deltaY: argDeltaY
          });
          return success(requestId, hostSessionId, shapeJson(changed));
        } catch (e) {
          return failure(requestId, hostSessionId, errorCodeOf(e), String(e));
        }
      }
      if (KNOWN_COMMANDS[command]) {
        return failure(
          requestId,
          hostSessionId,
          "UNSUPPORTED_CAPABILITY",
          "Current Adobe host does not provide: " + command
        );
      }
      return failure(requestId, hostSessionId, "COMMAND_NOT_ALLOWED", "Command not allowed: " + command);
    }
  };
})();

// ---- 面板诊断日志（PoC 用）----
// 为什么要写在 JSX：当前 CEP 未启用 Node，面板无法直接写文件；
// 借助 ExtendScript 落到 AppData 的独立目录，验收时可直接读文件而不依赖截图。
function DS_DIAG_file() {
  var dir = new Folder(Folder.userData.fsName + "/DesignStudioCep");
  if (!dir.exists) {
    dir.create();
  }
  return dir.fsName + "/panel-diag.log";
}

function DS_DIAG_APPEND(line) {
  var file = new File(DS_DIAG_file());
  file.encoding = "UTF-8";
  if (file.open("a")) {
    file.write(String(line) + "\n");
    file.close();
    return "ok";
  }
  return "fail";
}

function DS_DIAG_RESET(line) {
  var file = new File(DS_DIAG_file());
  file.encoding = "UTF-8";
  if (file.open("w")) {
    file.write(String(line) + "\n");
    file.close();
    return "ok";
  }
  return "fail";
}
function DS_READ_TEXT(name) {
  var file = new File(Folder.userData.fsName + "/DesignStudioCep/" + name);
  if (!file.exists) {
    return "";
  }
  file.encoding = "UTF-8";
  if (!file.open("r")) {
    return "";
  }
  var text = file.read();
  file.close();
  return text;
}