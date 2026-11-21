import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, resolve } from "node:path";

const root = resolve("src/DesignStudio.AdobeCep");
const read = (path) => readFileSync(join(root, path), "utf8");
const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};

const manifest = read("CSXS/manifest.xml");
const app = read("js/app.js");
const jsx = read("jsx/DesignStudioBridge.jsx");
const html = read("index.html");

assert(manifest.includes('ExtensionBundleId="com.designstudio.cep"'), "manifest bundle id");
assert(manifest.includes('Name="PHSP"'), "manifest PHSP host");
assert(manifest.includes('Name="PHXS"'), "manifest PHXS host");
assert(manifest.includes('Name="ILST"'), "manifest ILST host");
assert(manifest.includes('Name="CSXS" Version="12.0"'), "manifest CSXS 12 runtime");
assert(manifest.includes("<ScriptPath>./jsx/DesignStudioBridge.jsx</ScriptPath>"), "manifest script path");
assert(manifest.includes("<MainPath>./index.html</MainPath>"), "manifest main path");

assert(app.includes('"host.getSnapshot"'), "panel declares host.getSnapshot capability");
assert(app.includes("CAPABILITY_BINDINGS"), "panel has capability bindings");
assert(app.includes("UNSUPPORTED_CAPABILITY"), "panel has preflight rejection");
assert(app.includes("DesignStudioBridge.handle("), "panel calls controlled JSX entry");
assert(!app.includes("http://") && !app.includes("https://"), "panel must not contain remote URLs");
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
assert(!jsx.includes("File(") && !jsx.includes("Socket"), "JSX must not open files or sockets");

assert(html.includes("js/CSInterface.js"), "HTML references CSInterface");
assert(html.includes("js/app.js"), "HTML references panel app");
assert(html.includes("capabilityNotice"), "HTML has capability notice");
assert(!html.match(/https?:\/\//), "HTML must not reference remote resources");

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
