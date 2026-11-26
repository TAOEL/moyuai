/*
 * T4-05 三端设计令牌漂移校验。
 *
 * 这个脚本只负责 T4-05 已登记的品牌层消费，不把全站所有页面颜色都当成品牌令牌：
 * 1. 契约值 ↔ 已登记消费端的实际值逐项比较；
 * 2. 同名 CSS/XAML 声明出现两次（即使值相同）即失败；
 * 3. 发现未登记但引用了品牌令牌/品牌变量的消费文件即失败；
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
  userCssMap,
} from "./design-token-map.mjs";
import {
  assertSingleCssValue,
  assertSingleXamlValue,
  deepEqual,
  parseCssDeclarations,
  parseGeneratedTokens,
  parseXamlResources,
} from "./design-token-parsers.mjs";

function parseRoot() {
  const rootIndex = process.argv.indexOf("--root");
  if (rootIndex >= 0 && process.argv[rootIndex + 1]) {
    return path.resolve(process.argv[rootIndex + 1]);
  }
  return path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
}

const root = parseRoot();

function read(relativePath, label) {
  const absolute = path.join(root, relativePath);
  if (!fs.existsSync(absolute)) throw new Error(`${label}: registered file does not exist: ${relativePath}`);
  return fs.readFileSync(absolute, "utf8");
}

function readJson(relativePath, label) {
  try {
    return JSON.parse(read(relativePath, label));
  } catch (error) {
    throw new Error(`${label}: invalid JSON (${relativePath}): ${error.message}`);
  }
}

function assert(condition, message) {
  if (!condition) throw new Error(message);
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
  assert(
    source.includes('import { designTokens } from "./generated/design-tokens";'),
    `${label}: must import generated designTokens`,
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

function escapeRegExp(value) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

function globToRegExp(glob) {
  const normalized = glob.replace(/\\/g, "/").replace(/^\.\//, "");
  const pattern = normalized
    .split("/")
    .map((part) => {
      if (part === "**") return ".*";
      return part
        .replace(/[.+^${}()|[\]\\]/g, "\\$&")
        .replace(/\*/g, "[^/]*");
    })
    .join("/");
  return new RegExp(`^${pattern}$`);
}

function isWhitelisted(relativePath, globs) {
  return globs.some((glob) => globToRegExp(glob).test(relativePath));
}

function walkFiles(directory, extensions) {
  const absolute = path.join(root, directory);
  if (!fs.existsSync(absolute)) return [];
  const accepted = new Set(extensions);
  const files = [];
  for (const entry of fs.readdirSync(absolute, { withFileTypes: true })) {
    if (entry.name === "node_modules" || entry.name.startsWith(".")) continue;
    const full = path.join(absolute, entry.name);
    if (entry.isDirectory()) {
      files.push(...walkFiles(path.relative(root, full), extensions));
    } else if (accepted.has(path.extname(entry.name).toLowerCase())) {
      files.push(path.relative(root, full).replace(/\\/g, "/"));
    }
  }
  return files;
}

function scanUnregisteredConsumers(tokens, registeredPaths) {
  const brandHex = [
    tokens.brand.accentPrimary,
    tokens.brand.accentPrimaryHover,
    tokens.brand.accentPrimaryActive,
  ].map(normalizeHex);
  const cdrKeys = Object.keys(cdrThemeMap(tokens, "light"));
  const webTokens = [
    ...Object.keys(userCssMap(tokens)),
    ...Object.keys(adminCssMap(tokens)),
  ];
  const scans = [
    {
      name: "CDR",
      directory: "clients/cdr/src/Host/NativePanels",
      extensions: [".xaml", ".cs"],
      patterns: [...cdrKeys, ...brandHex],
      whitelist: tokens.consumers.cdr.referenceOnlyGlobs ?? [],
    },
    {
      name: "user-web",
      directory: "user-web/src",
      extensions: [".css", ".ts", ".tsx", ".js", ".jsx"],
      patterns: [...webTokens, ...brandHex, "designTokens"],
      whitelist: [],
    },
    {
      name: "admin-web",
      directory: "admin-web/src",
      extensions: [".css", ".ts", ".tsx", ".js", ".jsx"],
      patterns: [...webTokens, ...brandHex, "designTokens"],
      whitelist: [],
    },
  ];

  const unregistered = [];
  for (const scan of scans) {
    const files = walkFiles(scan.directory, scan.extensions);
    for (const file of files) {
      if (registeredPaths.has(file)) continue;
      if (isWhitelisted(file, scan.whitelist)) continue;
      const source = read(file, `${scan.name} consumer scan`);
      const hit = scan.patterns.some((pattern) =>
        new RegExp(escapeRegExp(String(pattern)), "i").test(source),
      );
      if (hit) unregistered.push(`${scan.name}: ${file}`);
    }
  }
  if (unregistered.length > 0) {
    throw new Error(`unregistered brand consumer file(s): ${unregistered.join("; ")}`);
  }
}

function main() {
  const tokens = readJson("contracts/design-tokens.v1.json", "contract");
  assert(tokens.version === "1.1.0", "contract: version must remain 1.1.0");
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

  const cdrLightPath = tokens.consumers.cdr.themeLight;
  const cdrDarkPath = tokens.consumers.cdr.themeDark;
  const userCssPath = tokens.consumers["user-web"].css;
  const adminGeneratedPath = tokens.consumers["admin-web"].generatedTs;
  const adminCssPath = tokens.consumers["admin-web"].css;
  const adminAppPath = tokens.consumers["admin-web"].themeConfig;
  const designDoc = read("DESIGN.md", "DESIGN.md");

  // 1) CDR：Light/Dark 分别校验所有登记的品牌/中性色、间距和圆角。
  const cdrTokenCount = validateCdrTheme(
    cdrLightPath,
    cdrThemeMap(tokens, "light"),
    "CDR light XAML",
  );
  validateCdrTheme(cdrDarkPath, cdrThemeMap(tokens, "dark"), "CDR dark XAML");

  // 2) user-web：逐项比较全部 colors 和字体族，并检查同名重复声明。
  const userTokenCount = validateCssFile(userCssPath, userCssMap(tokens), "user-web CSS");

  // 3) Admin CSS：逐项比较品牌变量，包括 --brand-green-active / --teal-600。
  const adminCssTokenCount = validateCssFile(adminCssPath, adminCssMap(tokens), "Admin CSS");

  // 4) Admin 生成文件：完整 brand + admin 对象必须与契约一致。
  validateGeneratedTs(adminGeneratedPath, adminGeneratedExpected(tokens), "Admin generated TS");

  // 5) Admin App：必须从生成令牌读取，不能绕过写死品牌色。
  validateAdminTheme(adminAppPath, "Admin App theme");

  // 6) 已登记但可扩展的 Admin 品牌消费文件（由测试验证登记机制）。
  const additionalBrandFiles = tokens.consumers["admin-web"].additionalBrandFiles ?? [];
  for (const item of additionalBrandFiles) {
    assert(item && typeof item.path === "string", "contract: additionalBrandFiles entry must have path");
    assert(item.map === "admin-css", `contract: unsupported additional brand file map: ${item.map}`);
    validateCssFile(item.path, adminCssMap(tokens), `additional Admin CSS (${item.path})`);
  }

  // 7) DESIGN.md 说明文档的登记值。
  assert(designDoc.includes(tokens.brand.accentPrimary), "DESIGN.md: missing accentPrimary");
  assert(designDoc.includes(tokens.brand.accentPrimaryHover), "DESIGN.md: missing accentPrimaryHover");
  assert(designDoc.includes(tokens.brand.accentPrimaryActive), "DESIGN.md: missing accentPrimaryActive");
  assert(designDoc.includes("4px"), "DESIGN.md: missing CDR density");
  assert(designDoc.includes("clients/cdr/docs/UI_DESIGN_SYSTEM.md"), "DESIGN.md: missing CDR source");

  // 8) 未登记消费文件发现：已登记文件必须存在；未登记但引用品牌令牌/品牌值必须失败。
  const registeredPaths = new Set(
    [
      cdrLightPath,
      cdrDarkPath,
      userCssPath,
      adminGeneratedPath,
      adminCssPath,
      adminAppPath,
      ...additionalBrandFiles.map((item) => item.path),
    ].map((item) => item.replace(/\\/g, "/")),
  );
  scanUnregisteredConsumers(tokens, registeredPaths);

  console.log(
    `PASS T4-05 design tokens: contract ↔ CDR XAML ↔ user-web CSS ↔ Admin generated TS/CSS ` +
      `(${2 * cdrTokenCount + userTokenCount + adminCssTokenCount} mapped values checked; duplicate/conflict/unregistered scan enabled)`,
  );
}

try {
  main();
} catch (error) {
  console.error(`FAIL T4-05 design tokens: ${error.message}`);
  process.exit(1);
}
