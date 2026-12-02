import { readFile } from "node:fs/promises";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
// T4-02 历史校验：只核对 legacy/DesignStudio.Cdr2024 的旧 React UI 降级行为，
// 不属于 clients/cdr 现役 WPF 工程的活动验收；现役云端路径见 validate-cdr-cloud.mjs。
const appPath = path.join(root, "legacy", "src", "DesignStudio.Cdr2024", "UI", "app.js");
const htmlPath = path.join(root, "legacy", "src", "DesignStudio.Cdr2024", "UI", "index.html");

const [app, html] = await Promise.all([
  readFile(appPath, "utf8"),
  readFile(htmlPath, "utf8"),
]);

const failures = [];
const fail = (message) => failures.push(message);
const assert = (condition, message) => {
  if (!condition) fail(message);
};

const elements = new Map();
for (const id of new Set([...html.matchAll(/id="([^"]+)"/g)].map((match) => match[1]))) {
  elements.set(id, {
    id,
    value: "",
    textContent: "",
    className: "",
    hidden: false,
    disabled: false,
    title: "",
    dataset: {},
    scrollTop: 0,
    scrollHeight: 0,
    listeners: {},
    addEventListener(type, handler) {
      this.listeners[type] = handler;
    },
  });
}

const buttons = [...html.matchAll(/<button[^>]*id="([^"]+)"[^>]*>/g)].map((match) => elements.get(match[1]));
for (const button of buttons) {
  if (!button) fail("button id missing from element map");
}

const messageListeners = [];
let posted = [];

const webview = {
  addEventListener(type, handler) {
    if (type === "message") messageListeners.push(handler);
  },
  postMessage(message) {
    posted.push(message);
    // 仅在线授权后业务按钮才可用，所以这里必须模拟“已授权”状态，
    // 否则 refresh 会因为未授权而被禁用，断言就测不到能力门禁本身。
    if (message.command === "cloud.status") {
      setTimeout(() => {
        const response = {
          type: "response",
          requestId: message.requestId,
          ok: true,
          data: { loggedIn: true, licenseActive: true, email: "test@example.com", licenseId: "lic_test" },
        };
        for (const listener of messageListeners) listener({ data: response });
      }, 0);
      return;
    }
    if (message.command === "bridge.hello") {
      setTimeout(() => {
        const response = {
          type: "response",
          requestId: message.requestId,
          ok: true,
          hostSessionId: "test-session",
          data: {
            host: "test-host",
            hostVersion: "test",
            hostSessionId: "test-session",
            protocolVersion: "1",
            capabilities: ["host.getSnapshot", "events.subscribe", "events.unsubscribe"],
          },
        };
        for (const listener of messageListeners) listener({ data: response });
      }, 0);
    }
  },
};

const context = vm.createContext({
  console,
  setTimeout,
  clearTimeout,
  setInterval: () => 0,
  chrome: { webview },
  document: {
    getElementById: (id) => elements.get(id) ?? null,
    querySelectorAll: (selector) => (selector === "button" ? buttons.filter(Boolean) : []),
  },
});

try {
  vm.runInContext(app, context, { filename: appPath });
} catch (error) {
  fail(`app.js threw on load: ${error.stack || error.message}`);
}

await new Promise((resolve) => setTimeout(resolve, 80));

assert(posted.some((message) => message.command === "bridge.hello"), "hello was not posted");
assert(elements.get("refresh").disabled === false, "supported refresh should stay enabled");
assert(elements.get("create").disabled === true, "unsupported create should be disabled");
assert(elements.get("create").dataset.unsupported === "true", "create should be marked unsupported");
assert(String(elements.get("create").title).includes("host.createRectangle"), "create title should name the missing capability");
assert(elements.get("capabilityNotice").hidden === false, "capability notice should be visible");
assert(String(elements.get("capabilityNotice").textContent).includes("host.createRectangle"), "notice should list missing capability");

buttons.find((button) => button.id === "create")?.listeners.click?.();
await new Promise((resolve) => setTimeout(resolve, 80));

assert(elements.get("create").disabled === true, "unsupported create must stay disabled after an action");
assert(String(elements.get("log").textContent).includes("UNSUPPORTED_CAPABILITY"), "clicking create should log UNSUPPORTED_CAPABILITY");
assert(!posted.some((message) => message.command === "host.createRectangle"), "unsupported command must not reach the bridge");

if (failures.length > 0) {
  console.error(`UI capability behavior FAILED (${failures.length})`);
  for (const message of failures) console.error(`- ${message}`);
  process.exit(1);
}

console.log("UI capability behavior HISTORICAL PASS: unsupported entry disabled, notice shown, preflight blocked the request. (legacy snapshot only)");
