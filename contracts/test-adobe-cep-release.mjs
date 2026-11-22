import { readFileSync, existsSync } from "node:fs";
import { join, resolve } from "node:path";

// 目的：对“正式包产物”做一次硬校验，而不是对开发源码。
// 开发源码允许带取证工具（DEV-TOOLS 段），但产物里必须一个都不剩。
const target = process.argv[2];
if (!target) {
  console.error("usage: node contracts/test-adobe-cep-release.mjs <unzipped-bundle-dir>");
  process.exit(2);
}
const root = resolve(target);
const read = (path) => readFileSync(join(root, path), "utf8");
const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};

const manifest = read("CSXS/manifest.xml");
const app = read("js/app.js");
const jsx = read("jsx/DesignStudioBridge.jsx");
const html = read("index.html");
const productMode = read("js/product-mode.js");

assert(!manifest.includes("CEFCommandLine"), "release manifest must not declare CEFCommandLine");
assert(!manifest.includes("--enable-nodejs") && !manifest.includes("--mixed-context"), "release manifest must not enable node/mixed context");
assert(manifest.includes('Name="PHSP"') && manifest.includes('Name="PHXS"') && manifest.includes('Name="ILST"'), "release manifest hosts");
assert(productMode.includes("__DS_PRODUCT_MODE = true"), "release package must run in product mode");
assert(!existsSync(join(root, "js/diag.js")), "release package must not ship js/diag.js");
assert(!html.includes("js/diag.js"), "release index.html must not reference diag.js");
assert(!jsx.includes("DEV-TOOLS-BEGIN") && !jsx.includes("DEV-TOOLS-END"), "release JSX must not contain dev-tools marker");
assert(!jsx.includes("File(") && !jsx.includes("Socket"), "release JSX must not open files or sockets");
assert(!jsx.includes("http://") && !jsx.includes("https://"), "release JSX must not contain URLs");

// 面板仍需访问本地授权服务；只允许回环地址，杜绝外部域名混入。
const urls = app.match(/https?:\/\/[^"'\\ ]+/g) || [];
assert(urls.every((url) => /^http:\/\/(127\.0\.0\.1|localhost)(:\d+)?(\/|$)/.test(url)), "release panel may only call loopback URLs");

console.log("Adobe CEP release package checks PASS: no CEFCommandLine, no diag/selftest entry, loopback-only URLs");
