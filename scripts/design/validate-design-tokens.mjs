import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

/*
 * T4-05 三端设计令牌漂移校验。
 * 为什么用机器校验：CDR、user-web、Admin 的运行时不同，但品牌层数值必须
 * 来自同一份 contracts/design-tokens.v1.json；任何一端手改色值/间距都必须 FAIL。
 */
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const tokens = JSON.parse(fs.readFileSync(path.join(root, "contracts", "design-tokens.v1.json"), "utf8"));

function read(relativePath) {
  return fs.readFileSync(path.join(root, relativePath), "utf8");
}

function assertIncludes(source, expected, label) {
  if (!source.includes(expected)) {
    throw new Error(`${label}: missing ${expected}`);
  }
}

function assertCdrColor(source, key, value, label) {
  const pattern = new RegExp(`x:Key="${key}"[^>]*Color="${value}"`);
  if (!pattern.test(source)) throw new Error(`${label}: ${key} must be ${value}`);
}

function assertCdrNumber(source, key, value, closeTag, label) {
  const pattern = new RegExp(`x:Key="${key}"\\s*>\\s*${value}\\s*</${closeTag}>`);
  if (!pattern.test(source)) throw new Error(`${label}: ${key} must be ${value}`);
}

const cdrLight = read(tokens.consumers.cdr.themeLight);
const cdrDark = read(tokens.consumers.cdr.themeDark);
const userCss = read(tokens.consumers["user-web"].css);
const adminGenerated = read(tokens.consumers["admin-web"].generatedTs);
const adminCss = read(tokens.consumers["admin-web"].css);
const adminApp = read(tokens.consumers["admin-web"].themeConfig);
const designDoc = read("DESIGN.md");

if (tokens.colors.accent !== tokens.brand.accentPrimary) {
  throw new Error("contract: colors.accent must equal brand.accentPrimary");
}
if (tokens.colors["accent-dark"] !== tokens.brand.accentPrimaryActive) {
  throw new Error("contract: colors.accent-dark must equal brand.accentPrimaryActive");
}

for (const [file, source] of [
  [tokens.consumers.cdr.themeLight, cdrLight],
  [tokens.consumers.cdr.themeDark, cdrDark],
]) {
  assertCdrColor(source, "MoyuAccentPrimary", tokens.brand.accentPrimary, file);
  assertCdrColor(source, "MoyuAccentPrimaryHover", tokens.brand.accentPrimaryHover, file);
  assertCdrColor(source, "MoyuAccentPrimaryActive", tokens.brand.accentPrimaryActive, file);
  assertCdrColor(source, "MoyuBorderFocus", tokens.brand.accentPrimary, file);
}

assertCdrColor(cdrLight, "MoyuBgBase", tokens.brand.neutral.light.bgBase, "CDR light");
assertCdrColor(cdrDark, "MoyuBgBase", tokens.brand.neutral.dark.bgBase, "CDR dark");
assertCdrColor(cdrLight, "MoyuBgSurface", tokens.brand.neutral.light.bgSurface, "CDR light");
assertCdrColor(cdrDark, "MoyuBgSurface", tokens.brand.neutral.dark.bgSurface, "CDR dark");

tokens.brand.spacingCdr.forEach((value, index) => {
  assertCdrNumber(cdrLight, `MoyuSpace${index + 1}`, value, "System:Double", "CDR light spacing");
  assertCdrNumber(cdrDark, `MoyuSpace${index + 1}`, value, "System:Double", "CDR dark spacing");
});

for (const [key, value] of Object.entries(tokens.brand.radiiCdr)) {
  const numeric = value.replace(/px$/, "");
  const cdrKey = `MoyuRadius${key[0].toUpperCase()}${key.slice(1)}`;
  assertCdrNumber(cdrLight, cdrKey, numeric, "CornerRadius", "CDR light radii");
  assertCdrNumber(cdrDark, cdrKey, numeric, "CornerRadius", "CDR dark radii");
}

for (const [name, value] of Object.entries(tokens.colors)) {
  assertIncludes(userCss, `--${name}: ${value};`, "user-web CSS");
}
assertIncludes(userCss, tokens.typography.body.family, "user-web font family");

for (const [key, value] of Object.entries(tokens.brand)) {
  if (["accentPrimary", "accentPrimaryHover", "accentPrimaryActive"].includes(key)) {
    assertIncludes(adminGenerated, `"${key}": "${value}"`, "Admin generated tokens");
  }
}
assertIncludes(adminGenerated, `"colorPrimary": "${tokens.brand.accentPrimary}"`, "Admin generated primary");
assertIncludes(adminGenerated, `"shellBg": "${tokens.colors.bg}"`, "Admin generated shell");
assertIncludes(adminCss, `--brand-green: ${tokens.brand.accentPrimary};`, "Admin CSS brand");
assertIncludes(adminCss, `--brand-green-hover: ${tokens.brand.accentPrimaryHover};`, "Admin CSS brand hover");
assertIncludes(adminCss, `--teal-700: var(--brand-green);`, "Admin CSS primary mapping");
assertIncludes(adminApp, 'import { designTokens } from "./generated/design-tokens";', "Admin App import");
assertIncludes(adminApp, "colorPrimary: designTokens.admin.colorPrimary", "Admin App primary");
assertIncludes(adminApp, "siderBg: designTokens.admin.shellBg", "Admin App shell");

assertIncludes(designDoc, tokens.brand.accentPrimary, "DESIGN.md brand accent");
assertIncludes(designDoc, tokens.brand.accentPrimaryActive, "DESIGN.md brand active");
assertIncludes(designDoc, "4px", "DESIGN.md CDR density");
assertIncludes(designDoc, "clients/cdr/docs/UI_DESIGN_SYSTEM.md", "DESIGN.md CDR source");

for (const consumer of ["cdr", "user-web", "admin-web"]) {
  if (!tokens.consumers[consumer]) throw new Error(`contract: missing consumer ${consumer}`);
}

console.log("PASS T4-05 design tokens: contract ↔ CDR XAML ↔ user-web CSS ↔ Admin generated TS/CSS");
