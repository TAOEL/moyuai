import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, resolve } from "node:path";

// 2026-12-02 目录迁移后指向新路径（M-005：src/Moyu.AdobeCep → clients/adobe-cep）
const root = resolve("clients/adobe-cep");
const read = (path) => readFileSync(join(root, path), "utf8");
const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};

const manifest = read("CSXS/manifest.xml");
const app = read("js/app.js");
const cloud = read("js/cloud.js");
const runtimeConfig = read("js/runtime-config.js");
const jsx = read("jsx/MoyuBridge.jsx");
const html = read("index.html");

assert(manifest.includes('ExtensionBundleId="com.moyu.cep"'), "manifest bundle id");
assert(manifest.includes('Name="PHSP"'), "manifest PHSP host");
assert(manifest.includes('Name="PHXS"'), "manifest PHXS host");
assert(manifest.includes('Name="ILST"'), "manifest ILST host");
assert(manifest.includes('Name="CSXS" Version="12.0"'), "manifest CSXS 12 runtime");
assert(manifest.includes("<ScriptPath>./jsx/MoyuBridge.jsx</ScriptPath>"), "manifest script path");
assert(manifest.includes("<MainPath>./index.html</MainPath>"), "manifest main path");

assert(app.includes('"host.getSnapshot"'), "panel declares host.getSnapshot capability");
assert(app.includes("CAPABILITY_BINDINGS"), "panel has capability bindings");
assert(app.includes("UNSUPPORTED_CAPABILITY"), "panel has preflight rejection");
assert(app.includes("MoyuBridge.handle("), "panel calls controlled JSX entry");
// 面板不得引用外部资源；但 C3 起的在线授权必须访问本地服务端（127.0.0.1/localhost），
// 这属于本机回环而非远程资源，因此按“只允许回环地址”判定，避免把业务必需地址误报为违规。
const panelUrls = app.match(/https?:\/\/[^"'\\ ]+/g) || [];
const localOnly = panelUrls.every((url) => /^http:\/\/(127\.0\.0\.1|localhost)(:\d+)?(\/|$)/.test(url));
assert(localOnly, "panel must not contain remote URLs");
assert(!app.includes("require("), "panel must not use Node require");

assert(jsx.includes("getHostInfo"), "JSX host info entry");
assert(jsx.includes("handle: function"), "JSX controlled handle entry");
assert(jsx.includes("host.getSnapshot"), "JSX snapshot command");
assert(jsx.includes("UNSUPPORTED_CAPABILITY"), "JSX known-but-unsupported error");
assert(jsx.includes("COMMAND_NOT_ALLOWED"), "JSX unknown command error");
assert(jsx.includes("readStringField"), "JSX has controlled request field parsing");
assert(jsx.includes("snapshotJson"), "JSX assembles HostSnapshot JSON explicitly");
assert(!jsx.includes("JSON.parse") && !jsx.includes("JSON.stringify"), "JSX must not depend on native JSON");
assert(!jsx.includes("eval("), "JSX must not eval arbitrary code");
// JSX 分两段判：核心桥必须无文件/套接字；取证段（DEV-TOOLS）只允许读写用户数据目录。
// 正式包会把取证段整段剥离，由 contracts/test-adobe-cep-release.mjs 对产物再断言一次。
const devBegin = jsx.indexOf("// DEV-TOOLS-BEGIN");
const devEnd = jsx.indexOf("// DEV-TOOLS-END");
const jsxCore = devBegin >= 0 && devEnd > devBegin
  ? jsx.slice(0, devBegin) + jsx.slice(devEnd + "// DEV-TOOLS-END".length)
  : jsx;
const jsxDev = devBegin >= 0 && devEnd > devBegin
  ? jsx.slice(devBegin, devEnd)
  : "";
assert(!jsxCore.includes("File(") && !jsxCore.includes("Socket"), "JSX core must not open files or sockets");
assert(jsxDev.length > 0, "JSX dev-tools region must be marked");
assert(!jsxDev.includes("Socket"), "JSX dev tools must not open sockets");
const devFileCalls = jsxDev.match(/new File\([^)]*/g) || [];
const devFileOk = devFileCalls.every((call) => /new File\((Folder\.userData|DS_DIAG_file\()/.test(call));
assert(devFileOk, "JSX dev tools may only open files under Folder.userData");
assert(!jsx.includes('"https://"') && !jsx.includes("http://"), "JSX must not contain remote URLs");

assert(html.includes("js/CSInterface.js"), "HTML references CSInterface");
assert(html.includes("js/app.js"), "HTML references panel app");
assert(html.includes("js/runtime-config.js"), "HTML loads runtime-config");
assert(html.includes("capabilityNotice"), "HTML has capability notice");
assert(!html.match(/https?:\/\//), "HTML must not reference remote resources");

// 服务端地址必须来自 runtime-config，不能在 cloud.js 里写死，否则换环境要改源码重新打包。
assert(runtimeConfig.includes("__DS_CLOUD_BASE_URL") && runtimeConfig.includes("__DS_APP_VERSION"), "runtime-config declares base url and app version");
assert(cloud.includes("window.__DS_CLOUD_BASE_URL"), "cloud.js reads runtime base url");
assert(!/var\s+BASE_URL\s*=\s*"http/.test(cloud), "cloud.js must not hardcode base url");
assert(cloud.includes("window.__DS_APP_VERSION"), "cloud.js reads runtime app version");

let fileCount = 0;
const walk = (dir) => {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) walk(path);
    else fileCount += 1;
  }
};
walk(root);
assert(fileCount >= 7, "expected at least 7 source files");

console.log(`Adobe CEP M2 static checks PASS: ${fileCount} files, manifest hosts PHSP/PHXS/ILST, capability host.getSnapshot`);
