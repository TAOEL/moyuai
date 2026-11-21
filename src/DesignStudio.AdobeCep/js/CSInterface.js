/**
 * Minimal CEP bridge used by DESIGN STUDIO M2.
 * Only evalScript is exposed; no file, network or Node capability.
 */
function CSInterface() {}

CSInterface.prototype.evalScript = function (script, callback) {
  var cep = window.__adobe_cep__;
  if (!cep || typeof cep.evalScript !== "function") {
    if (typeof callback === "function") callback("EvalScript error: CEP bridge unavailable.");
    return;
  }
  cep.evalScript(String(script), callback);
};
