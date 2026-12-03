/*
 * T4-05 三端设计令牌漂移校验。
 *
 * 这个脚本只负责 T4-05 已登记的品牌层消费，不把全站所有页面颜色都当成品牌令牌：
 * 1. 契约值 ↔ 已登记消费端的实际值逐项比较；
 * 2. 同名 CSS/XAML 声明出现两次（即使值相同）即失败；
 * 3. 发现未登记但引用了品牌令牌/品牌颜色/等价 RGB 的消费文件即失败；
 * 4. CDR 仍是手写 WPF XAML 直接消费，不是运行时读取 JSON。
 *
 * 它不声称“三端所有视觉属性已统一”：页面背景、卡片、文字排版等未登记样式
 * 不在本脚本范围；Admin 生成文件由 generate-design-tokens.mjs --check 负责逐字检查。
 */

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  ADMIN_THEME_REFS,
  adminCssMap,
  adminGeneratedExpected,
  cdrThemeMap,
  cdrWebCssMap,
  userCssMap,
} from "./design-token-map.mjs";
import {
  assertCssThemeValue,
  assertSingleCssValue,
  assertSingleXamlValue,
  deepEqual,
  parseCssDeclarations,
  parseCssThemeDeclarations,
  parseGeneratedTokens,
  parseXamlResources,
} from "./design-token-parsers.mjs";

// CDR 只扫描现役源码；这些目录是构建产物、依赖或测试临时目录，不包含手写消费文件。
const CDR_SOURCE_EXCLUDED_DIRS = new Set([
  ".git",
  "bin",
  "obj",
  "node_modules",
  "dist",
  "build",
  "coverage",
  "TestResults",
]);

function parseRoot() {
  const rootIndex = process.argv.indexOf("--root");
  if (rootIndex >= 0 && process.argv[rootIndex + 1]) {
    return path.resolve(process.argv[rootIndex + 1]);
  }
  return path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
}

const root = parseRoot();

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

/**
 * 把契约里的相对路径规范化，并拒绝绝对路径和任何 ../ 越界。
 * 这样白名单文件和新增登记文件都不能把扫描范围带出仓库。
 */
function normalizeRelativePath(relativePath, label) {
  assert(typeof relativePath === "string" && relativePath.trim(), `${label}: path must be a non-empty string`);
  const raw = relativePath.trim().replace(/\\/g, "/");
  assert(!path.isAbsolute(raw) && !/^[A-Za-z]:/.test(raw), `${label}: path must be relative: ${relativePath}`);
  const segments = raw.split("/");
  assert(!segments.includes(".."), `${label}: path escapes repository root: ${relativePath}`);
  assert(!raw.startsWith("~"), `${label}: path escapes repository root: ${relativePath}`);

  const resolved = path.resolve(root, raw);
  const normalized = path.relative(root, resolved).replace(/\\/g, "/");
  assert(
    normalized && normalized !== ".." && !normalized.startsWith("../") && !path.isAbsolute(normalized),
    `${label}: path escapes repository root: ${relativePath}`,
  );
  return normalized;
}

function read(relativePath, label) {
  const normalized = normalizeRelativePath(relativePath, label);
  const absolute = path.join(root, normalized);
  if (!fs.existsSync(absolute)) throw new Error(`${label}: registered file does not exist: ${normalized}`);
  return fs.readFileSync(absolute, "utf8");
}

function readJson(relativePath, label) {
  try {
    return JSON.parse(read(relativePath, label));
  } catch (error) {
    throw new Error(`${label}: invalid JSON (${relativePath}): ${error.message}`);
  }
}

function normalize(value) {
  return String(value).trim().replace(/\s+/g, " ").toLowerCase();
}

function normalizeHex(value) {
  return normalize(value).toUpperCase();
}

function validateCssFile(relativePath, tokenMap, label) {
  const source = read(relativePath, label);
  for (const [name, expected] of Object.entries(tokenMap)) {
    assertSingleCssValue(source, name, expected, `${label} (${relativePath})`);
  }
  return Object.keys(tokenMap).length;
}

function validateCdrTheme(relativePath, tokenMap, label) {
  const source = read(relativePath, label);
  for (const [key, expected] of Object.entries(tokenMap)) {
    assertSingleXamlValue(source, key, expected.value, expected.kind, `${label} (${relativePath})`);
  }
  return Object.keys(tokenMap).length;
}

function validateGeneratedTs(relativePath, expected, label) {
  const source = read(relativePath, label);
  const actual = parseGeneratedTokens(source);
  assert(deepEqual(actual, expected), `${label}: generated designTokens values do not match contract`);
  return 1;
}

function validateAdminTheme(relativePath, label) {
  const source = read(relativePath, label);
  /* 主色已改从 webTokens（v2）读取，只强制 import webTokens；
   * designTokens（v1 存档）可留可去，避免为了兼容校验而保留未使用的 import。 */
  assert(
    /import\s*\{[^}]*\bwebTokens\b[^}]*\}\s*from\s*"\.\/generated\/design-tokens";/.test(
      source,
    ),
    `${label}: must import webTokens from generated tokens`,
  );
  for (const [name, reference] of Object.entries(ADMIN_THEME_REFS)) {
    assert(source.includes(`${name}: ${reference}`), `${label}: ${name} must use ${reference}`);
  }
  // App 里出现品牌十六进制值说明绕过了生成令牌；页面历史色不在品牌层范围。
  assert(
    !/#07C160|#38CD7F|#059A4C/i.test(source),
    `${label}: hard-coded brand hex is not allowed; use designTokens`,
  );
}

/**
 * referenceOnly 是精确文件路径，不是 glob。这里拒绝通配符，并要求路径在 CDR 源码内。
 * 文件缺失时必须在扫描前失败，而不是被 walkFiles 静默跳过。
 */
function assertExactCdrReferencePath(relativePath) {
  const normalized = normalizeRelativePath(relativePath, "CDR referenceOnlyGlobs");
  assert(
    normalized.startsWith("clients/cdr/src/"),
    `CDR referenceOnlyGlobs: path must be under clients/cdr/src/: ${relativePath}`,
  );
  assert(
    !/[?*\[\]{}]/.test(normalized),
    `CDR referenceOnlyGlobs: path must be exact, no glob wildcard: ${relativePath}`,
  );
  return normalized;
}

function validateReferenceOnlyFiles(tokens) {
  const globs = tokens.consumers.cdr.referenceOnlyGlobs ?? [];
  assert(Array.isArray(globs), "contract: cdr.referenceOnlyGlobs must be an array");
  const exactPaths = [];
  for (const glob of globs) {
    const relativePath = assertExactCdrReferencePath(glob);
    const absolute = path.join(root, relativePath);
    if (!fs.existsSync(absolute) || !fs.statSync(absolute).isFile()) {
      throw new Error(`CDR referenceOnlyGlobs: reference-only file does not exist: ${relativePath}`);
    }
    exactPaths.push(relativePath);
  }
  return exactPaths;
}

/**
 * user-web 和 Admin 的额外 CSS 文件必须显式登记，并且必须完整通过对应 map。
 * 这里不把“登记”当成跳过扫描的免检牌：先做值映射，再允许扫描器跳过。
 */
function validateAdditionalCssFiles(consumerName, entries, expectedMap, tokenMap, label) {
  assert(Array.isArray(entries), `contract: ${consumerName}.additionalBrandFiles must be an array`);
  const paths = [];
  for (const [index, item] of entries.entries()) {
    assert(item && typeof item.path === "string", `contract: ${consumerName}.additionalBrandFiles[${index}] must have path`);
    assert(
      item.map === expectedMap,
      `contract: unsupported additional brand file map for ${consumerName}: ${item.map}`,
    );
    const relativePath = normalizeRelativePath(item.path, `${label} additionalBrandFiles[${index}]`);
    validateCssFile(relativePath, tokenMap, `${label} additional CSS (${relativePath})`);
    paths.push(relativePath);
  }
  return paths;
}

function walkFiles(directory, extensions, excludedDirs = new Set()) {
  const absolute = path.join(root, directory);
  if (!fs.existsSync(absolute)) return [];
  const accepted = new Set(extensions);
  const files = [];
  for (const entry of fs.readdirSync(absolute, { withFileTypes: true })) {
    if (entry.name === "node_modules" || entry.name.startsWith(".")) continue;
    if (entry.isDirectory()) {
      if (excludedDirs.has(entry.name)) continue;
      const child = path.relative(root, path.join(absolute, entry.name)).replace(/\\/g, "/");
      files.push(...walkFiles(child, extensions, excludedDirs));
    } else if (accepted.has(path.extname(entry.name).toLowerCase())) {
      files.push(path.relative(root, path.join(absolute, entry.name)).replace(/\\/g, "/"));
    }
  }
  return files;
}

function validateCdrWebui(tokens) {
  const webui = tokens.consumers.cdr.webui;
  assert(webui && typeof webui === "object", "contract: missing cdr.webui");
  assert(webui.map === "cdr-web-css", `contract: unsupported cdr.webui.map: ${webui.map}`);
  const relativePath = normalizeRelativePath(webui.css, "contract cdr.webui.css");
  assert(
    relativePath.startsWith("clients/cdr/src/"),
    `contract cdr.webui.css: path must be under clients/cdr/src/: ${webui.css}`,
  );
  assert(
    !/[?*\[\]{}]/.test(relativePath),
    `contract cdr.webui.css: path must be exact, no glob wildcard: ${webui.css}`,
  );
  const source = read(relativePath, "CDR WebUI CSS");
  for (const theme of ["dark", "light"]) {
    const expected = cdrWebCssMap(tokens, theme);
    assert(expected && Object.keys(expected).length > 0, `contract: missing cdr.webui.themes.${theme}`);
    const selector = theme === "dark" ? ":root" : ":root[data-theme=light]";
    const declarations = parseCssThemeDeclarations(source, selector);
    for (const [name, value] of Object.entries(expected)) {
      assertCssThemeValue(source, selector, name, value, `CDR WebUI ${theme}`);
    }
    for (const [name, entries] of declarations.entries()) {
      if (Object.prototype.hasOwnProperty.call(expected, name)) continue;
      if (entries.some((entry) => isColorValue(entry.value))) {
        throw new Error(`CDR WebUI ${theme}: unregistered color variable ${selector} ${name}`);
      }
    }
  }
  return relativePath;
}

function isColorValue(value) {
  return /(?:^|\s)(?:#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(|var\()/i.test(String(value));
}

/**
 * 精确豁免只允许“某个文件某一行”的业务默认色，不允许按颜色值或目录放宽。
 * 行号、片段、值、原因、owner 全部校验；同一文件其他行和其他文件仍会被扫描。
 */
function validateScanExemptions(tokens, contractHexes) {
  const entries = tokens.consumers.cdr.scanExemptions ?? [];
  assert(Array.isArray(entries), "contract: cdr.scanExemptions must be an array");
  const result = new Map();
  for (const [index, item] of entries.entries()) {
    assert(item && typeof item === "object", `contract: cdr.scanExemptions[${index}] must be an object`);
    assert(typeof item.path === "string" && item.path.trim(), `contract: cdr.scanExemptions[${index}].path is required`);
    const relativePath = normalizeRelativePath(item.path, `cdr.scanExemptions[${index}]`);
    assert(
      relativePath.startsWith("clients/cdr/src/"),
      `cdr.scanExemptions[${index}]: path must be under clients/cdr/src/: ${item.path}`,
    );
    assert(
      !/[?*\[\]{}]/.test(relativePath),
      `cdr.scanExemptions[${index}]: path must be exact, no glob wildcard: ${item.path}`,
    );
    assert(
      Number.isInteger(item.line) && item.line > 0,
      `cdr.scanExemptions[${index}]: line must be a positive integer`,
    );
    assert(
      typeof item.snippet === "string" && item.snippet.trim(),
      `cdr.scanExemptions[${index}]: snippet must be a non-empty string`,
    );
    assert(
      typeof item.value === "string" && /^#[0-9a-f]{6}$/i.test(item.value.trim()),
      `cdr.scanExemptions[${index}]: value must be a six-digit hex color`,
    );
    assert(
      typeof item.reason === "string" && item.reason.trim(),
      `cdr.scanExemptions[${index}]: reason must be non-empty`,
    );
    assert(
      typeof item.owner === "string" && item.owner.trim(),
      `cdr.scanExemptions[${index}]: owner must be non-empty`,
    );

    const normalizedValue = normalizeHex(item.value);
    assert(
      contractHexes.includes(normalizedValue),
      `cdr.scanExemptions[${index}]: value is not a contract color: ${item.value}`,
    );
    const source = read(relativePath, `cdr.scanExemptions[${index}]`);
    const lines = source.split(/\r?\n/);
    const lineText = lines[item.line - 1];
    assert(
      lineText !== undefined,
      `cdr.scanExemptions[${index}]: line ${item.line} does not exist in ${relativePath}`,
    );
    assert(
      lineText.trim() === item.snippet.trim(),
      `cdr.scanExemptions[${index}]: snippet does not match ${relativePath}:${item.line}`,
    );
    assert(
      new RegExp(escapeRegExp(item.value), "i").test(lineText),
      `cdr.scanExemptions[${index}]: value ${item.value} is not present at ${relativePath}:${item.line}`,
    );
    const colorsOnLine = contractHexes.filter((hex) =>
      new RegExp(escapeRegExp(hex), "i").test(lineText),
    );
    assert(
      colorsOnLine.length === 1 && colorsOnLine[0] === normalizedValue,
      `cdr.scanExemptions[${index}]: line contains other contract colors: ${relativePath}:${item.line}`,
    );

    const key = `${relativePath}:${item.line}`;
    assert(!result.has(key), `cdr.scanExemptions[${index}]: duplicate exemption for ${key}`);
    result.set(key, { path: relativePath, line: item.line, value: normalizedValue });
  }
  const byPath = new Map();
  for (const entry of result.values()) {
    if (!byPath.has(entry.path)) byPath.set(entry.path, new Set());
    byPath.get(entry.path).add(entry.line);
  }
  return byPath;
}

/**
 * 从 contracts/design-tokens.v1.json 的 colors 和 brand 递归收集全部六位十六进制颜色。
 * 只收集这两个契约分支，不把 consumers.webui 的页面专用值或非颜色配置当成品牌令牌。
 */
function collectContractHexColors(tokens) {
  const colors = new Set();
  const visit = (value) => {
    if (typeof value === "string") {
      if (/^#[0-9a-f]{6}$/i.test(value.trim())) colors.add(normalizeHex(value));
      return;
    }
    if (Array.isArray(value)) {
      value.forEach(visit);
      return;
    }
    if (value && typeof value === "object") {
      Object.values(value).forEach(visit);
    }
  };
  visit(tokens.colors);
  visit(tokens.brand);
  return [...colors];
}

function hexToRgbKey(hex) {
  const match = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex);
  if (!match) return null;
  return [match[1], match[2], match[3]].map((part) => String(parseInt(part, 16))).join(",");
}

function parseRgbComponent(raw) {
  const value = raw.trim();
  if (!value) return null;
  if (/%$/.test(value)) {
    const percent = Number(value.slice(0, -1));
    if (!Number.isFinite(percent) || percent < 0 || percent > 100) return null;
    return Math.round((percent / 100) * 255);
  }
  if (!/^-?\d+(?:\.\d+)?$/.test(value)) return null;
  const number = Number(value);
  if (!Number.isFinite(number) || number < 0 || number > 255) return null;
  return Math.round(number);
}

/**
 * 只把 rgb()/rgba() 中前三个分量与契约十六进制值完全相等的表达式算作品牌色。
 * 不把裸数字、hsl()、命名色或任意相似颜色误判成品牌色。
 */
function containsEquivalentBrandRgb(source, rgbKeys) {
  const pattern = /\brgba?\(([^)]*)\)/gi;
  let match;
  while ((match = pattern.exec(source)) !== null) {
    const body = match[1].split("/")[0].trim();
    const parts = body.split(/\s*,\s*|\s+/).filter(Boolean);
    if (parts.length < 3) continue;
    const rgb = parts.slice(0, 3).map(parseRgbComponent);
    if (rgb.some((value) => value === null)) continue;
    if (rgbKeys.has(rgb.join(","))) return true;
  }
  return false;
}

function stripScanComments(file, source) {
  const extension = path.extname(file).toLowerCase();
  // 用换行替换注释内容，保持原行号；精确豁免按行号定位，不能因剥注释而漂移。
  const keepLines = (match) => "\n".repeat((match.match(/\n/g) ?? []).length);
  if (extension === ".css") return source.replace(/\/\*[\s\S]*?\*\//g, keepLines);
  if (extension === ".xaml" || extension === ".html") return source.replace(/<!--[\s\S]*?-->/g, keepLines);
  if (extension === ".js") {
    return source
      .replace(/\/\*[\s\S]*?\*\//g, keepLines)
      .replace(/(^|\n)([ \t]*)\/\/[^\n]*/g, "$1$2");
  }
  if (extension === ".cs") {
    return source
      .replace(/\/\*[\s\S]*?\*\//g, keepLines)
      .replace(/(^|\n)([ \t]*)\/\/[^\n]*/g, "$1$2");
  }
  return source;
}

function lineHasHit(line, patterns, rgbKeys) {
  return (
    patterns.some((pattern) => new RegExp(escapeRegExp(String(pattern)), "i").test(line)) ||
    containsEquivalentBrandRgb(line, rgbKeys)
  );
}

function isPureCssVariableConsumption(line, contractHexes) {
  /*
   * 组件里写 style={{ color: "var(--text)" }} 只是消费 globals.css 已定义的语义变量，
   * 没有新增品牌源；若把它判成未登记品牌消费文件，会逼着每个页面重复登记。
   * 但声明 --xxx:、直接写十六进制、或使用 designTokens 仍然必须登记/拦截。
   */
  if (/\s--[\w-]+\s*:/.test(line)) return false;
  if (/\bdesignTokens\b/.test(line)) return false;
  if (/#[0-9a-f]{3,8}\b/i.test(line)) return false;
  if (contractHexes.some((hex) => new RegExp(escapeRegExp(hex), "i").test(line))) return false;
  return /var\(\s*--[\w-]+\s*\)/i.test(line);
}

function scanUnregisteredConsumers(
  tokens,
  registeredPaths,
  referenceOnlyPaths,
  contractHexes,
  scanExemptions,
) {
  const rgbKeys = new Set(contractHexes.map(hexToRgbKey).filter(Boolean));
  const cdrKeys = Object.keys(cdrThemeMap(tokens, "light"));
  const webTokens = [
    ...Object.keys(userCssMap(tokens)),
    ...Object.keys(adminCssMap(tokens)),
  ];
  const scans = [
    {
      name: "CDR",
      directory: "clients/cdr/src",
      // WebUI 的 CSS/HTML/JS 是现役发布资源；不能只扫 WPF 的 cs/xaml。
      extensions: [".xaml", ".cs", ".css", ".html", ".js"],
      patterns: [...cdrKeys, ...contractHexes],
      whitelist: referenceOnlyPaths,
      excludedDirs: CDR_SOURCE_EXCLUDED_DIRS,
      exemptions: scanExemptions,
    },
    {
      name: "user-web",
      directory: "apps/user-web/src",
      extensions: [".css", ".ts", ".tsx", ".js", ".jsx"],
      patterns: [...webTokens, ...contractHexes, "designTokens"],
      whitelist: [],
      excludedDirs: new Set(["node_modules", "dist", "build", "coverage"]),
    },
    {
      name: "admin-web",
      directory: "apps/admin-web/src",
      extensions: [".css", ".ts", ".tsx", ".js", ".jsx"],
      patterns: [...webTokens, ...contractHexes, "designTokens"],
      whitelist: [],
      excludedDirs: new Set(["node_modules", "dist", "build", "coverage"]),
    },
  ];

  const unregistered = [];
  for (const scan of scans) {
    if (!fs.existsSync(path.join(root, scan.directory))) {
      throw new Error(`${scan.name} consumer scan: source directory does not exist: ${scan.directory}`);
    }
    const files = walkFiles(scan.directory, scan.extensions, scan.excludedDirs);
    for (const file of files) {
      if (registeredPaths.has(file)) continue;
      if (new Set(scan.whitelist).has(file)) continue;
      const source = stripScanComments(file, read(file, `${scan.name} consumer scan`));
      const lines = source.split(/\r?\n/);
      const exemptedLines = scan.exemptions?.get(file) ?? new Set();
      let hit = false;
      for (const [index, line] of lines.entries()) {
        if (!lineHasHit(line, scan.patterns, rgbKeys)) continue;
        if (exemptedLines.has(index + 1)) continue;
        if (isPureCssVariableConsumption(line, contractHexes)) continue;
        hit = true;
        break;
      }
      if (hit) unregistered.push(`${scan.name}: ${file}`);
    }
  }
  if (unregistered.length > 0) {
    throw new Error(`unregistered brand consumer file(s): ${unregistered.join("; ")}`);
  }
}

function escapeRegExp(value) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

function main() {
  const tokens = readJson("contracts/design-tokens.v1.json", "contract");
  assert(tokens.version === "1.1.0", "contract: version must remain 1.1.0");
  const contractHexes = collectContractHexColors(tokens);
  assert(contractHexes.length >= 1, "contract: no hex colors found in colors/brand");
  assert(tokens.colors.accent === tokens.brand.accentPrimary, "contract: colors.accent must equal brand.accentPrimary");
  assert(
    tokens.colors["accent-dark"] === tokens.brand.accentPrimaryActive,
    "contract: colors.accent-dark must equal brand.accentPrimaryActive",
  );
  for (const [name, value] of Object.entries(tokens.brand.neutral.light)) {
    assert(typeof value === "string" && value.length > 0, `contract: missing light neutral ${name}`);
  }
  for (const [name, value] of Object.entries(tokens.brand.neutral.dark)) {
    assert(typeof value === "string" && value.length > 0, `contract: missing dark neutral ${name}`);
  }
  for (const consumer of ["cdr", "user-web", "admin-web"]) {
    assert(tokens.consumers[consumer], `contract: missing consumer ${consumer}`);
    assert(
      Array.isArray(tokens.consumers[consumer].notApplicable),
      `contract: consumer ${consumer} must explicitly list notApplicable tokens`,
    );
  }

  const cdrLightPath = normalizeRelativePath(tokens.consumers.cdr.themeLight, "contract cdr.themeLight");
  const cdrDarkPath = normalizeRelativePath(tokens.consumers.cdr.themeDark, "contract cdr.themeDark");
  const userCssPath = normalizeRelativePath(tokens.consumers["user-web"].css, "contract user-web.css");
  const adminGeneratedPath = normalizeRelativePath(tokens.consumers["admin-web"].generatedTs, "contract admin-web.generatedTs");
  const adminCssPath = normalizeRelativePath(tokens.consumers["admin-web"].css, "contract admin-web.css");
  const adminAppPath = normalizeRelativePath(tokens.consumers["admin-web"].themeConfig, "contract admin-web.themeConfig");
  const designDoc = read("DESIGN.md", "DESIGN.md");
  const referenceOnlyPaths = validateReferenceOnlyFiles(tokens);
  const webuiCssPath = validateCdrWebui(tokens);
  const scanExemptions = validateScanExemptions(tokens, contractHexes);

  // 1) CDR：Light/Dark 分别校验所有登记的品牌/中性色、间距和圆角。
  const cdrTokenCount = validateCdrTheme(
    cdrLightPath,
    cdrThemeMap(tokens, "light"),
    "CDR light XAML",
  );
  validateCdrTheme(cdrDarkPath, cdrThemeMap(tokens, "dark"), "CDR dark XAML");

  // 2) user-web v2：双主题的语义变量由 validate-web-tokens.mjs 按 web-tokens.v2.json 校验。
  // 这里不再用 v1 单主题映射逐项比对，否则 --bg 在深/浅两个 :root 中会被误判为重复声明。
  // user-web 仍保留在 registeredPaths 中，确保它不会被当成未登记消费文件。
  const userTokenCount = 0;

  // 3) Admin CSS：逐项比较品牌变量，包括 --brand-green-active / --teal-600。
  const adminCssTokenCount = validateCssFile(adminCssPath, adminCssMap(tokens), "Admin CSS");

  // 4) Admin 生成文件：完整 brand + admin 对象必须与 v1 契约一致（CDR 共享品牌层存档）。
  validateGeneratedTs(adminGeneratedPath, adminGeneratedExpected(tokens), "Admin generated TS");

  // 5) Admin App：必须从生成令牌读取，不能绕过写死品牌色。
  validateAdminTheme(adminAppPath, "Admin App theme");

  // 6) 已登记但可扩展的 Admin/user-web 品牌消费文件。
  const adminAdditionalPaths = validateAdditionalCssFiles(
    "admin-web",
    tokens.consumers["admin-web"].additionalBrandFiles ?? [],
    "admin-css",
    adminCssMap(tokens),
    "Admin",
  );
  const userAdditionalPaths = validateAdditionalCssFiles(
    "user-web",
    tokens.consumers["user-web"].additionalBrandFiles ?? [],
    "user-css",
    userCssMap(tokens),
    "user-web",
  );

  // 7) DESIGN.md 说明文档的登记值。
  assert(designDoc.includes(tokens.brand.accentPrimary), "DESIGN.md: missing accentPrimary");
  assert(designDoc.includes(tokens.brand.accentPrimaryHover), "DESIGN.md: missing accentPrimaryHover");
  assert(designDoc.includes(tokens.brand.accentPrimaryActive), "DESIGN.md: missing accentPrimaryActive");
  assert(designDoc.includes("4px"), "DESIGN.md: missing CDR density");
  assert(designDoc.includes("clients/cdr/docs/UI_DESIGN_SYSTEM.md"), "DESIGN.md: missing CDR source");

  // 8) 未登记消费文件发现：已登记文件必须存在；未登记但引用品牌令牌/品牌颜色/RGB 必须失败。
  const registeredPaths = new Set(
    [
      cdrLightPath,
      cdrDarkPath,
      webuiCssPath,
      userCssPath,
      adminGeneratedPath,
      adminCssPath,
      adminAppPath,
      ...adminAdditionalPaths,
      ...userAdditionalPaths,
    ].map((item) => item.replace(/\\/g, "/")),
  );
  scanUnregisteredConsumers(tokens, registeredPaths, referenceOnlyPaths, contractHexes, scanExemptions);

  console.log(
    `PASS T4-05 design tokens: contract ↔ CDR XAML/WebUI ↔ Admin generated TS/CSS ` +
      `(${2 * cdrTokenCount + adminCssTokenCount} mapped values checked; user-web v2 checked separately; ` +
      `${contractHexes.length} contract colors; duplicate/conflict/unregistered scan enabled)`,
  );
}

try {
  main();
} catch (error) {
  console.error(`FAIL T4-05 design tokens: ${error.message}`);
  process.exit(1);
}
