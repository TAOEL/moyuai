/* C4-14 探测脚本（Illustrator）：只在新建临时文档里验证坐标/单位语义，不碰任何现有文件。
 * 目的：证实 geometricBounds 的边顺序（疑为 [left,top,right,bottom]）、y 向上、以及数值是否固定为点。
 * 运行方式：AI 菜单 文件 > 脚本 > 浏览，选择本文件。结果写入 evidence 文本。
 */
(function () {
  var report = [];
  var oldUnits = null;
  var doc = null;
  function log(s) { report.push(String(s)); }
  try {
    oldUnits = app.preferences.rulerUnits;
    app.preferences.rulerUnits = RulerUnits.Millimeters;
    doc = app.documents.add();
    log("host=Illustrator version=" + app.version);
    log("artboardRect=[" + doc.artboards[0].artboardRect.join(", ") + "]");
    // rectangle(top, left, width, height)：top=50 left=20 w=40 h=20（点，y 向上）
    var item = doc.pathItems.rectangle(50, 20, 40, 20);
    var gb = item.geometricBounds;
    log("rulerUnits(mm)=" + app.preferences.rulerUnits);
    log("geometricBounds=[" + gb.join(", ") + "]");
    log("expected=[20, 50, 60, 30] 若顺序为 [left, top, right, bottom] 且 y 向上");
    log("item.position=[" + item.position.join(", ") + "] (应为 [left, top]=[20, 50])");
    log("item.width=" + item.width + " item.height=" + item.height + " (应为 40 / 20)");
    log("visibleBounds=[" + item.visibleBounds.join(", ") + "]");
    // 换标尺单位再读：若数值不变，证明 geometricBounds 固定为点、与标尺无关
    app.preferences.rulerUnits = RulerUnits.Points;
    var gb2 = item.geometricBounds;
    log("rulerUnits(pt)=" + app.preferences.rulerUnits);
    log("geometricBounds.again=[" + gb2.join(", ") + "] (与上面相同则固定为点)");
  } catch (e) {
    log("PROBE_ERROR=" + e);
  } finally {
    try { if (doc) doc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) { log("CLOSE_ERROR=" + e2); }
    try { if (oldUnits !== null) app.preferences.rulerUnits = oldUnits; } catch (e3) { log("RESTORE_ERROR=" + e3); }
  }
  var out = new File("C:/Users/Administrator/Desktop/DEo/doubao/刀/docs/m3/evidence/c4-probe-ai-20261121.txt");
  out.encoding = "UTF-8";
  out.open("w");
  out.write(report.join("\n") + "\n");
  out.close();
})();