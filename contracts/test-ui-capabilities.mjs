import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
// 旧 CDR 供体 UI 已退役到 legacy，仅保留为历史契约快照校验。
const appPath = path.join(root, "legacy", "src", "DesignStudio.Cdr2024", "UI", "app.js");
const htmlPath = path.join(root, "legacy", "src", "DesignStudio.Cdr2024", "UI", "index.html");
const contractPath = path.join(root, "contracts", "bridge.v1.json");

const failures = [];
const fail = (message) => failures.push(message);

const [app, html, contract] = await Promise.all([
  readFile(appPath, "utf8"),
  readFile(htmlPath, "utf8"),
  readFile(contractPath, "utf8").then(JSON.parse),
]);

const block = app.match(/const CAPABILITY_BINDINGS = \{([\s\S]*?)\};/);
if (!block) fail("CAPABILITY_BINDINGS block not found");
const bindings = block ? [...block[1].matchAll(/(\w+):\s*"([^"]+)"/g)].map((m) => ({ id: m[1], capability: m[2] })) : [];

for (const capability of contract.capabilities) {
  if (!bindings.some((binding) => binding.capability === capability)) {
    fail(`no UI binding for capability ${capability}`);
  }
}
for (const binding of bindings) {
  if (!html.includes(`id="${binding.id}"`)) fail(`UI control #${binding.id} not found`);
}

if (!app.includes("function applyCapabilities")) fail("applyCapabilities missing");
if (!app.includes("function requireCapability")) fail("requireCapability missing");
if (!app.includes("UNSUPPORTED_CAPABILITY")) fail("UNSUPPORTED_CAPABILITY preflight missing");
if (!app.includes("dataset.unsupported")) fail("setBusy does not preserve unsupported buttons");
if (!html.includes('id="capabilityNotice"')) fail("capabilityNotice missing");

if (failures.length > 0) {
  console.error(`UI capability contract FAILED (${failures.length})`);
  for (const message of failures) console.error(`- ${message}`);
  process.exit(1);
}
console.log(`UI capability contract PASS: ${bindings.length} bindings, ${contract.capabilities.length} capabilities.`);
