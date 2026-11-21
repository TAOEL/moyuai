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
  var CAPABILITIES = ["host.getSnapshot"];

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
        "\"capabilities\":[\"host.getSnapshot\"]" +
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
