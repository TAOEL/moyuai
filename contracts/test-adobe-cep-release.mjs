import { readFileSync, existsSync } from "node:fs";
import { join, resolve } from "node:path";

// 目的：对“正式包产物”做一次硬校验，而不是对开发源码。
// 开发源码允许带取证工具（DEV-TOOLS 段），但产物里必须一个都不剩。
// 用法：node contracts/test-adobe-cep-release.mjs <解压后的包目录> [允许的服务端地址]
// 第二个参数用于正式部署包：此时只允许回环地址 + 这个显式配置的地址，避免外部域名散落在代码里。
const target = process.argv[2];
if (!target) {
  console.error("usage: node contracts/test-adobe-cep-release.mjs <unzipped-bundle-dir> [allowedBaseUrl]");
  process.exit(2);
}
const allowedBaseUrl = (process.argv[3] || "").replace(/\/+$/, "");
const root = resolve(target);
const read = (path) => readFileSync(join(root, path), "utf8");
const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};

const manifest = read("CSXS/manifest.xml");
const app = read("js/app.js");
const cloud = read("js/cloud.js");
const jsx = read("jsx/DesignStudioBridge.jsx");
const html = read("index.html");
const productMode = read("js/product-mode.js");
const runtimeConfig = read("js/runtime-config.js");

assert(!manifest.includes("CEFCommandLine"), "release manifest must not declare CEFCommandLine");
assert(!manifest.includes("--enable-nodejs") && !manifest.includes("--mixed-context"), "release manifest must not enable node/mixed context");
assert(manifest.includes('Name="PHSP"') && manifest.includes('Name="PHXS"') && manifest.includes('Name="ILST"'), "release manifest hosts");
assert(productMode.includes("__DS_PRODUCT_MODE = true"), "release package must run in product mode");
assert(!existsSync(join(root, "js/diag.js")), "release package must not ship js/diag.js");
assert(!html.includes("js/diag.js"), "release index.html must not reference diag.js");
assert(html.includes("js/runtime-config.js"), "release index.html must load runtime-config.js before cloud.js");
assert(!jsx.includes("DEV-TOOLS-BEGIN") && !jsx.includes("DEV-TOOLS-END"), "release JSX must not contain dev-tools marker");
assert(!jsx.includes("File(") && !jsx.includes("Socket"), "release JSX must not open files or sockets");
assert(!jsx.includes("http://") && !jsx.includes("https://"), "release JSX must not contain URLs");

// 运行时配置必须存在，且地址/版本有值；cloud.js 不得再自己写死业务地址。
const baseUrlMatch = runtimeConfig.match(/window\.__DS_CLOUD_BASE_URL\s*=\s*"([^"]+)"/);
const appVersionMatch = runtimeConfig.match(/window\.__DS_APP_VERSION\s*=\s*"([^"]+)"/);
assert(baseUrlMatch, "runtime-config must declare __DS_CLOUD_BASE_URL");
assert(appVersionMatch, "runtime-config must declare __DS_APP_VERSION");
const baseUrl = baseUrlMatch[1].replace(/\/+$/, "");
if (allowedBaseUrl) {
  assert(baseUrl === allowedBaseUrl, `runtime-config base url ${baseUrl} != expected ${allowedBaseUrl}`);
}

// 版本口径：manifest 的两个版本字段与面板上报版本必须一致，否则服务端统计会错乱。
const bundleVersion = (manifest.match(/ExtensionBundleVersion="([^"]+)"/) || [])[1];
const extensionVersion = (manifest.match(/<Extension[^>]*Version="([^"]+)"/) || [])[1];
assert(bundleVersion, "release manifest must declare ExtensionBundleVersion");
assert(extensionVersion, "release manifest must declare Extension Version");
assert(bundleVersion === appVersionMatch[1], `manifest bundle version ${bundleVersion} != app version ${appVersionMatch[1]}`);
assert(extensionVersion === appVersionMatch[1], `manifest extension version ${extensionVersion} != app version ${appVersionMatch[1]}`);

// 全包扫 URL：只允许回环地址，或等于构建时显式配置的服务端地址。
const files = { "js/app.js": app, "js/cloud.js": cloud, "js/runtime-config.js": runtimeConfig, "index.html": html };
const isAllowedUrl = (url) => {
  if (/^(http:\/\/)?(127\.0\.0\.1|localhost)(:\d+)?(\/|$)/.test(url)) return true;
  if (allowedBaseUrl && (url === allowedBaseUrl || url.startsWith(allowedBaseUrl))) return true;
  return false;
};
for (const [name, text] of Object.entries(files)) {
  const urls = text.match(/https?:\/\/[^"'\\ ]+/g) || [];
  assert(urls.every(isAllowedUrl), `${name} contains a URL outside loopback/explicit base url: ${urls.join(", ")}`);
}

console.log(
  `Adobe CEP release package checks PASS: no CEFCommandLine, no diag/dev-tools, baseUrl=${baseUrl}, appVersion=${appVersionMatch[1]}`,
);
