/* C4-14 探测脚本（Photoshop）：只在新建临时文档里验证坐标/单位语义，不碰任何现有文件。
 * 目的：证实 selection.bounds 的边顺序、y 方向、以及数值是否跟随标尺单位。
 * 运行方式：PS 菜单 文件 > 脚本 > 浏览，选择本文件。结果写入 evidence 文本。
 */
(function () {
  var report = [];
  var oldUnits = null;
  var doc = null;
  function log(s) { report.push(String(s)); }
  try {
    oldUnits = app.preferences.rulerUnits;
    // 固定为毫米，让期望值可手算：选区 left=20 top=30 right=60 bottom=50（y 向下）
    app.preferences.rulerUnits = Units.MM;
    doc = app.documents.add(200, 100, 72, "c4-probe-ps", NewDocumentMode.RGB);
    doc.selection.select([[20, 30], [60, 30], [60, 50], [20, 50]]);
    var b = doc.selection.bounds;
    log("host=Photoshop version=" + app.version);
    log("rulerUnits(mm)=" + app.preferences.rulerUnits);
    log("doc.width=" + doc.width + " doc.height=" + doc.height);
    log("bounds.mm=[" + b[0] + ", " + b[1] + ", " + b[2] + ", " + b[3] + "]");
    log("bounds.mm.number=[" + Number(b[0]) + ", " + Number(b[1]) + ", " + Number(b[2]) + ", " + Number(b[3]) + "]");
    log("expected.mm=[20, 30, 60, 50] (left, top, right, bottom; y down)");
    // 换标尺单位再读同一次选区：若数值变化，证明 bounds 跟随标尺单位
    app.preferences.rulerUnits = Units.PIXELS;
    var b2 = doc.selection.bounds;
    log("rulerUnits(px)=" + app.preferences.rulerUnits);
    log("bounds.px=[" + b2[0] + ", " + b2[1] + ", " + b2[2] + ", " + b2[3] + "]");
    log("expected.px≈[56.69, 85.04, 170.08, 141.73] (72ppi: mm*72/25.4)");
  } catch (e) {
    log("PROBE_ERROR=" + e);
  } finally {
    try { if (doc) doc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) { log("CLOSE_ERROR=" + e2); }
    try { if (oldUnits !== null) app.preferences.rulerUnits = oldUnits; } catch (e3) { log("RESTORE_ERROR=" + e3); }
  }
  var out = new File("C:/Users/Administrator/Desktop/DEo/doubao/刀/docs/m3/evidence/c4-probe-ps-20261121.txt");
  out.encoding = "UTF-8";
  out.open("w");
  out.write(report.join("\n") + "\n");
  out.close();
})();