import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

/*
 * 设计系统 v2 漂移校验。
 * 为什么单独一支：v1 的校验脚本还负责 CDR 的 XAML/CSS 白名单，动它风险大；
 * v2 只约束 Web/Admin 的双主题，两个契约可以并存，互不覆盖。
 *
 * 校验三件事：
 * 1. contracts/web-tokens.v2.json 里 dark/light 的键集合必须完全一致；
 * 2. user-web 的 globals.css 与 admin 生成文件里的值必须与契约逐项一致；
 * 3. Web/Admin 业务源码里除 tokens 文件外不允许出现十六进制色值（防页面各写各的）。
 */
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const contractPath = path.join(root, "contracts", "web-tokens.v2.json");
const webCssPath = path.join(root, "apps", "user-web", "src", "app", "globals.css");
const adminGeneratedPath = path.join(root, "apps", "admin-web", "src", "generated", "design-tokens.ts");

const failures = [];
const checks = [];

function read(file) {
  return fs.readFileSync(file, "utf8");
}

function check(name, ok, detail = "") {
  checks.push({ name, ok, detail });
  if (!ok) failures.push(`${name}${detail ? ` — ${detail}` : ""}`);
}

const contract = JSON.parse(read(contractPath));
const { dark, light } = contract.themes;

check("双主题键集合一致", JSON.stringify(Object.keys(dark).sort()) === JSON.stringify(Object.keys(light).sort()));

const webCss = read(webCssPath);
const cssBlockOf = (selector) => {
  const start = webCss.indexOf(selector);
  if (start < 0) return "";
  const open = webCss.indexOf("{", start);
  const close = webCss.indexOf("}", open);
  return webCss.slice(open, close);
};

const darkBlock = cssBlockOf(":root {");
const lightBlock = cssBlockOf(':root[data-theme="light"]');

for (const [key, value] of Object.entries(dark)) {
  check(`globals.css 深色 ${key}=${value}`, darkBlock.includes(`--${key}: ${value};`));
}
for (const [key, value] of Object.entries(light)) {
  check(`globals.css 浅色 ${key}=${value}`, lightBlock.includes(`--${key}: ${value};`));
}

const adminGenerated = read(adminGeneratedPath);
for (const [themeName, theme] of Object.entries({ dark, light })) {
  for (const [key, value] of Object.entries(theme)) {
    check(
      `admin 生成文件 ${themeName}.${key}=${value}`,
      adminGenerated.includes(`"${key}": "${value}"`),
    );
  }
}

/* 业务源码扫描：只查页面与组件，tokens 文件本身放行 */
const scanRoots = [
  path.join(root, "apps", "user-web", "src", "app"),
  path.join(root, "apps", "user-web", "src", "components"),
  path.join(root, "apps", "admin-web", "src"),
];
const allow = new Set([
  /* globals.css 就是 token 的落地文件，它必须写十六进制；页面文件才禁止。 */
  path.join(root, "apps", "user-web", "src", "app", "globals.css"),
  path.join(root, "apps", "admin-web", "src", "generated", "design-tokens.ts"),
  path.join(root, "apps", "admin-web", "src", "styles.css"),
  path.join(root, "apps", "admin-web", "src", "styles-v2.css"),
]);
const hexPattern = /#[0-9a-fA-F]{3,8}\b/;
const offenders = [];
function walk(dir) {
  if (!fs.existsSync(dir)) return;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (entry.name === "node_modules" || entry.name.startsWith(".")) continue;
      walk(full);
      continue;
    }
    if (!/\.(tsx?|css)$/.test(entry.name)) continue;
    if (allow.has(full)) continue;
    const text = read(full);
    text.split("\n").forEach((line, index) => {
      if (hexPattern.test(line) && !line.trim().startsWith("//") && !line.trim().startsWith("*")) {
        offenders.push(`${path.relative(root, full)}:${index + 1}`);
      }
    });
  }
}
scanRoots.forEach(walk);
check("业务源码无硬编码十六进制色值", offenders.length === 0, offenders.slice(0, 8).join(", "));

const passed = checks.filter((item) => item.ok).length;
console.log(`web tokens: ${passed}/${checks.length} 项通过`);
if (failures.length > 0) {
  for (const failure of failures) console.error(`FAIL ${failure}`);
  process.exit(1);
}
console.log("PASS 设计系统 v2 双主题未漂移");
