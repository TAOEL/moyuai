import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";

/*
 * T4-05 validator 负向测试。
 *
 * 为什么需要这份测试：只证明“当前仓库通过”不够，必须实际制造缺失令牌、
 * 错误值、重复声明和未登记消费文件，确认 validator 真的返回非 0 退出码。
 * 所有修改都发生在临时副本里，不碰正式源文件。
 */
const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..");
const validatorPath = path.join(here, "validate-design-tokens.mjs");
const fixtureFiles = [
  "contracts/design-tokens.v1.json",
  "DESIGN.md",
  "clients/cdr/src/Host/NativePanels/Themes/NativeLightTheme.xaml",
  "clients/cdr/src/Host/NativePanels/Themes/NativeDarkTheme.xaml",
  "user-web/src/app/globals.css",
  "admin-web/src/generated/design-tokens.ts",
  "admin-web/src/styles.css",
  "admin-web/src/App.tsx",
];

function writeFile(root, relativePath, content) {
  const full = path.join(root, relativePath);
  fs.mkdirSync(path.dirname(full), { recursive: true });
  fs.writeFileSync(full, content, "utf8");
}

function readFile(root, relativePath) {
  return fs.readFileSync(path.join(root, relativePath), "utf8");
}

function makeFixture() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-design-tokens-"));
  for (const relativePath of fixtureFiles) {
    writeFile(root, relativePath, fs.readFileSync(path.join(repoRoot, relativePath), "utf8"));
  }
  return root;
}

function runValidator(root) {
  return spawnSync(process.execPath, [validatorPath, "--root", root], {
    encoding: "utf8",
  });
}

function expectFailure(root, messagePattern) {
  const result = runValidator(root);
  assert.notEqual(result.status, 0, `expected validator failure, but it passed. stdout=${result.stdout}`);
  if (messagePattern) {
    assert.match(result.stderr, messagePattern);
  }
  return result;
}

function withFixture(callback) {
  const root = makeFixture();
  try {
    callback(root);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
}

test("01 删除一个已登记的品牌令牌，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "admin-web/src/generated/design-tokens.ts";
    const before = readFile(root, generatedPath);
    writeFile(root, generatedPath, before.replace('    "accentPrimaryHover": "#38CD7F",\n', ""));
    expectFailure(root, /generated designTokens values do not match contract/);
  });
});

test("02 修改一个已登记令牌的值，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "admin-web/src/generated/design-tokens.ts";
    const before = readFile(root, generatedPath);
    writeFile(root, generatedPath, before.replace('"accentPrimary": "#07C160"', '"accentPrimary": "#000000"'));
    expectFailure(root, /generated designTokens values do not match contract/);
  });
});

test("03 删除 --brand-green-active，校验失败", () => {
  withFixture((root) => {
    const cssPath = "admin-web/src/styles.css";
    const before = readFile(root, cssPath);
    writeFile(root, cssPath, before.replace("  --brand-green-active: #059A4C;\n", ""));
    expectFailure(root, /missing --brand-green-active/);
  });
});

test("04 修改 --teal-600 为旧值，校验失败", () => {
  withFixture((root) => {
    const cssPath = "admin-web/src/styles.css";
    const before = readFile(root, cssPath);
    writeFile(root, cssPath, before.replace("--teal-600: var(--brand-green-hover);", "--teal-600: #0f766e;"));
    expectFailure(root, /--teal-600 must be var\(--brand-green-hover\)/i);
  });
});

test("05 修改 Admin colorInfo，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "admin-web/src/generated/design-tokens.ts";
    const before = readFile(root, generatedPath);
    writeFile(root, generatedPath, before.replace('"colorInfo": "#07C160"', '"colorInfo": "#000000"'));
    expectFailure(root, /generated designTokens values do not match contract/);
  });
});

test("06 修改 CDR Light/Dark 的已登记 neutral token，校验失败", () => {
  for (const [themePath, oldValue, newValue, label] of [
    ["clients/cdr/src/Host/NativePanels/Themes/NativeLightTheme.xaml", '#F7F7F7', '#000000', "CDR light"],
    ["clients/cdr/src/Host/NativePanels/Themes/NativeDarkTheme.xaml", '#191919', '#000000', "CDR dark"],
  ]) {
    withFixture((root) => {
      const before = readFile(root, themePath);
      writeFile(root, themePath, before.replace(`MoyuBgElevated" Color="${oldValue}"`, `MoyuBgElevated" Color="${newValue}"`));
      expectFailure(root, new RegExp(`${label}.*MoyuBgElevated`, "i"));
    });
  }
});

test("07 CSS 追加同名冲突声明，校验失败", () => {
  withFixture((root) => {
    const cssPath = "admin-web/src/styles.css";
    writeFile(root, cssPath, `${readFile(root, cssPath)}\n:root { --brand-green: #07C160; }\n`);
    expectFailure(root, /duplicate declaration --brand-green/);
  });
});

test("08 XAML 追加重复品牌资源，校验失败", () => {
  withFixture((root) => {
    const themePath = "clients/cdr/src/Host/NativePanels/Themes/NativeLightTheme.xaml";
    writeFile(
      root,
      themePath,
      `${readFile(root, themePath)}\n<SolidColorBrush x:Key="MoyuAccentPrimary" Color="#07C160" />\n`,
    );
    expectFailure(root, /duplicate resource MoyuAccentPrimary/);
  });
});

test("09 新增未登记品牌消费文件，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "admin-web/src/brand-extra.css", ":root { --brand-green: #07C160; }\n");
    expectFailure(root, /unregistered brand consumer file.*brand-extra\.css/);
  });
});

test("10 将新增消费文件正确登记后，校验通过", () => {
  withFixture((root) => {
    writeFile(root, "admin-web/src/brand-extra.css", readFile(root, "admin-web/src/styles.css"));
    const contractPath = "contracts/design-tokens.v1.json";
    const contract = JSON.parse(readFile(root, contractPath));
    contract.consumers["admin-web"].additionalBrandFiles = [
      { path: "admin-web/src/brand-extra.css", map: "admin-css" },
    ];
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    const result = runValidator(root);
    assert.equal(result.status, 0, `registered extra consumer should pass: ${result.stderr}`);
  });
});

test("11 删除已登记消费文件，校验失败", () => {
  withFixture((root) => {
    fs.rmSync(path.join(root, "admin-web/src/styles.css"));
    expectFailure(root, /registered file does not exist.*admin-web\/src\/styles\.css/i);
  });
});

test("12 正确的当前仓库副本全部通过", () => {
  withFixture((root) => {
    const result = runValidator(root);
    assert.equal(result.status, 0, `final positive fixture should pass: ${result.stderr}`);
  });
});
