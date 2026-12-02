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
  "clients/cdr/src/WebUI/assets/index.css",
  "apps/user-web/src/app/globals.css",
  "apps/admin-web/src/generated/design-tokens.ts",
  "apps/admin-web/src/styles.css",
  "apps/admin-web/src/App.tsx",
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
  const contract = JSON.parse(fs.readFileSync(path.join(repoRoot, "contracts/design-tokens.v1.json"), "utf8"));
  const allFixtureFiles = [
    ...fixtureFiles,
    ...(contract.consumers.cdr.referenceOnlyGlobs ?? []),
    ...(contract.consumers.cdr.scanExemptions ?? []).map((item) => item.path),
  ];
  for (const relativePath of allFixtureFiles) {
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

function readContract(root) {
  return JSON.parse(readFile(root, "contracts/design-tokens.v1.json"));
}

function writeContract(root, contract) {
  writeFile(root, "contracts/design-tokens.v1.json", `${JSON.stringify(contract, null, 2)}\n`);
}

function collectContractHexColors(tokens) {
  const colors = new Set();
  const visit = (value) => {
    if (typeof value === "string") {
      if (/^#[0-9a-f]{6}$/i.test(value.trim())) colors.add(value.trim().toUpperCase());
      return;
    }
    if (Array.isArray(value)) {
      value.forEach(visit);
      return;
    }
    if (value && typeof value === "object") Object.values(value).forEach(visit);
  };
  visit(tokens.colors);
  visit(tokens.brand);
  return [...colors];
}

test("01 删除一个已登记的品牌令牌，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "apps/admin-web/src/generated/design-tokens.ts";
    const before = readFile(root, generatedPath);
    writeFile(root, generatedPath, before.replace('    "accentPrimaryHover": "#38CD7F",\n', ""));
    expectFailure(root, /generated designTokens values do not match contract/);
  });
});

test("02 修改一个已登记令牌的值，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "apps/admin-web/src/generated/design-tokens.ts";
    const before = readFile(root, generatedPath);
    writeFile(root, generatedPath, before.replace('"accentPrimary": "#07C160"', '"accentPrimary": "#000000"'));
    expectFailure(root, /generated designTokens values do not match contract/);
  });
});

test("03 删除 --brand-green-active，校验失败", () => {
  withFixture((root) => {
    const cssPath = "apps/admin-web/src/styles.css";
    const before = readFile(root, cssPath);
    writeFile(root, cssPath, before.replace("  --brand-green-active: #059A4C;\n", ""));
    expectFailure(root, /missing --brand-green-active/);
  });
});

test("04 修改 --teal-600 为旧值，校验失败", () => {
  withFixture((root) => {
    const cssPath = "apps/admin-web/src/styles.css";
    const before = readFile(root, cssPath);
    writeFile(root, cssPath, before.replace("--teal-600: var(--brand-green-hover);", "--teal-600: #0f766e;"));
    expectFailure(root, /--teal-600 must be var\(--brand-green-hover\)/i);
  });
});

test("05 修改 Admin colorInfo，校验失败", () => {
  withFixture((root) => {
    const generatedPath = "apps/admin-web/src/generated/design-tokens.ts";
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
    const cssPath = "apps/admin-web/src/styles.css";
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
    writeFile(root, "apps/admin-web/src/brand-extra.css", ":root { --brand-green: #07C160; }\n");
    expectFailure(root, /unregistered brand consumer file.*brand-extra\.css/);
  });
});

test("10 将新增消费文件正确登记后，校验通过", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/brand-extra.css", readFile(root, "apps/admin-web/src/styles.css"));
    const contractPath = "contracts/design-tokens.v1.json";
    const contract = JSON.parse(readFile(root, contractPath));
    contract.consumers["admin-web"].additionalBrandFiles = [
      { path: "apps/admin-web/src/brand-extra.css", map: "admin-css" },
    ];
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    const result = runValidator(root);
    assert.equal(result.status, 0, `registered extra consumer should pass: ${result.stderr}`);
  });
});

test("11 删除已登记消费文件，校验失败", () => {
  withFixture((root) => {
    fs.rmSync(path.join(root, "apps/admin-web/src/styles.css"));
    expectFailure(root, /registered file does not exist.*apps\/admin-web\/src\/styles\.css/i);
  });
});

test("12 正确的当前仓库副本全部通过", () => {
  withFixture((root) => {
    const result = runValidator(root);
    assert.equal(result.status, 0, `final positive fixture should pass: ${result.stderr}`);
  });
});

test("13 referenceOnly 白名单文件被删除时，校验失败", () => {
  withFixture((root) => {
    const removedPath = "clients/cdr/src/Host/NativePanels/Components/MoyuContextMenu.cs";
    fs.rmSync(path.join(root, removedPath));
    expectFailure(root, /reference-only file does not exist.*MoyuContextMenu\.cs/i);
  });
});

test("14 referenceOnly 白名单出现通配符时，校验失败", () => {
  withFixture((root) => {
    const contractPath = "contracts/design-tokens.v1.json";
    const contract = JSON.parse(readFile(root, contractPath));
    contract.consumers.cdr.referenceOnlyGlobs[0] = "clients/cdr/src/Host/NativePanels/Components/*.cs";
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    expectFailure(root, /referenceOnlyGlobs.*exact.*wildcard/i);
  });
});

test("15 referenceOnly 白名单路径越界时，校验失败", () => {
  withFixture((root) => {
    const contractPath = "contracts/design-tokens.v1.json";
    const contract = JSON.parse(readFile(root, contractPath));
    contract.consumers.cdr.referenceOnlyGlobs[0] = "../escape.cs";
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    expectFailure(root, /path escapes repository root/i);
  });
});

test("16 CDR 非 NativePanels 新增未登记消费文件时，校验失败", () => {
  withFixture((root) => {
    writeFile(
      root,
      "clients/cdr/src/Host/Other/NativeExtra.xaml",
      '<ResourceDictionary><SolidColorBrush x:Key="MoyuAccentPrimary" Color="#07C160" /></ResourceDictionary>\n',
    );
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Host\/Other\/NativeExtra\.xaml/i);
  });
});

test("17 CDR 构建产物目录中的品牌字符串不会误报", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Host/obj/GeneratedExtra.cs", 'const string Brand = "#07C160";\n');
    const result = runValidator(root);
    assert.equal(result.status, 0, `build output should be excluded: ${result.stderr}`);
  });
});

test("18 user-web 新增品牌消费文件但未登记时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "apps/user-web/src/brand-extra.css", readFile(root, "apps/user-web/src/app/globals.css"));
    expectFailure(root, /unregistered brand consumer file.*user-web: apps\/user-web\/src\/brand-extra\.css/i);
  });
});

test("19 user-web 新增消费文件登记并映射校验后，校验通过", () => {
  withFixture((root) => {
    /*
     * v2 双主题 globals.css 由 validate-web-tokens 独立校验；这里只验证 v1
     * “登记 + user-css 映射”机制本身，因此构造一个只声明 v1 令牌的消费文件。
     */
    const contract = readContract(root);
    const declarations = Object.entries(contract.colors)
      .map(([name, value]) => `  --${name}: ${value};`)
      .join("\n");
    writeFile(
      root,
      "apps/user-web/src/brand-extra.css",
      `:root {\n${declarations}\n  --font-body: ${contract.typography.body.family};\n}\n`,
    );
    const contractPath = "contracts/design-tokens.v1.json";
    contract.consumers["user-web"].additionalBrandFiles = [
      { path: "apps/user-web/src/brand-extra.css", map: "user-css" },
    ];
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    const result = runValidator(root);
    assert.equal(result.status, 0, `registered user-web consumer should pass: ${result.stderr}`);
  });
});

test("20 已登记 user-web 消费文件缺失时，校验失败", () => {
  withFixture((root) => {
    const contractPath = "contracts/design-tokens.v1.json";
    const contract = JSON.parse(readFile(root, contractPath));
    contract.consumers["user-web"].additionalBrandFiles = [
      { path: "apps/user-web/src/brand-extra.css", map: "user-css" },
    ];
    writeFile(root, contractPath, `${JSON.stringify(contract, null, 2)}\n`);
    expectFailure(root, /registered file does not exist.*apps\/user-web\/src\/brand-extra\.css/i);
  });
});

test("21 CSS 注释中的品牌色和品牌变量不会误报", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/comment-only.css", "/* #07C160 --brand-green rgb(7, 193, 96) */\n");
    const result = runValidator(root);
    assert.equal(result.status, 0, `comment-only brand text should pass: ${result.stderr}`);
  });
});

test("22 未登记文件使用等价 RGB 品牌色时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/rgb-brand.css", ":root { --custom-brand: rgb(7, 193, 96); }\n");
    expectFailure(root, /unregistered brand consumer file.*apps\/admin-web\/src\/rgb-brand\.css/i);
  });
});

test("23 未登记文件使用无关 RGB 颜色时，不会误报", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/rgb-unrelated.css", ":root { --custom: rgb(1, 2, 3); }\n");
    const result = runValidator(root);
    assert.equal(result.status, 0, `unrelated rgb should pass: ${result.stderr}`);
  });
});

test("24 未登记变量直接引用已登记品牌变量时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/var-brand.css", ":root { --custom-brand: var(--brand-green); }\n");
    expectFailure(root, /unregistered brand consumer file.*apps\/admin-web\/src\/var-brand\.css/i);
  });
});

test("25 注释剥离后真实源码中的品牌引用仍会被发现", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/comment-plus-code.css", "/* #07C160 */\n:root { --custom-brand: #07C160; }\n");
    expectFailure(root, /unregistered brand consumer file.*apps\/admin-web\/src\/comment-plus-code\.css/i);
  });
});

test("26 未登记文件使用等价 RGBA 品牌色时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "apps/admin-web/src/rgba-brand.css", ":root { --custom-brand: rgba(7, 193, 96, 0.6); }\n");
    expectFailure(root, /unregistered brand consumer file.*apps\/admin-web\/src\/rgba-brand\.css/i);
  });
});

test("27 契约全部 21 个唯一颜色都能被未登记 CDR 文件直接触发", () => {
  const contract = readContract(repoRoot);
  const colors = collectContractHexColors(contract);
  assert.equal(colors.length, 21, `contract unique colors should be 21, got ${colors.length}`);
  for (const color of colors) {
    withFixture((root) => {
      // 目录名只用于隔离，不代表业务文件；每个颜色独立启动一次完整 validator。
      writeFile(root, `clients/cdr/src/Core/ContractColorScan/${color.slice(1)}.cs`, `const string Brand = "${color}";\n`);
      expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/ContractColorScan/i);
    });
  }
});

test("28 契约颜色以 RGB 等价形式写入未登记 CDR 文件时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/RgbBrand.cs", "const string Brand = \"rgb(237, 237, 237)\";\n");
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/RgbBrand\.cs/i);
  });
});

test("29 契约颜色以 RGBA 等价形式写入未登记 CDR 文件时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/RgbaBrand.cs", "const string Brand = \"rgba(255, 255, 255, 0.5)\";\n");
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/RgbaBrand\.cs/i);
  });
});

test("30 白色和深色中性色不能绕过未登记检查", () => {
  for (const [fileName, color] of [
    ["WhiteBrand.cs", "#FFFFFF"],
    ["DarkBrand.cs", "#191919"],
  ]) {
    withFixture((root) => {
      writeFile(root, `clients/cdr/src/Core/${fileName}`, `const string Brand = "${color}";\n`);
      expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core/i);
    });
  }
});

test("31 非契约颜色不会被错误识别为品牌色", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/UnrelatedColor.css", ":root { --custom: #ABC123; }\n");
    const result = runValidator(root);
    assert.equal(result.status, 0, `non-contract color should pass: ${result.stderr}`);
  });
});

test("32 当前六个精确豁免和 WebUI 登记可以通过", () => {
  withFixture((root) => {
    const result = runValidator(root);
    assert.equal(result.status, 0, `exact exemptions should pass: ${result.stderr}`);
  });
});

test("33 同一豁免文件的其他行使用相同颜色仍然失败", () => {
  withFixture((root) => {
    const file = "clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs";
    writeFile(root, file, `${readFile(root, file)}\npublic string OtherTextColor { get; set; } = "#FFFFFF";\n`);
    expectFailure(root, /unregistered brand consumer file.*BannerBatchMakeOptions\.cs/i);
  });
});

test("34 其他文件使用相同颜色仍然失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/Host/OtherWhite.cs", 'const string TextColor = "#FFFFFF";\n');
    expectFailure(root, /unregistered brand consumer file.*OtherWhite\.cs/i);
  });
});

test("35 豁免登记行号发生漂移时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].line = 70;
    writeContract(root, contract);
    expectFailure(root, /cdr\.scanExemptions|snippet does not match/i);
  });
});

test("36 豁免登记 snippet 发生变化时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].snippet += " // changed";
    writeContract(root, contract);
    expectFailure(root, /snippet does not match/i);
  });
});

test("37 豁免文件被删除时，校验失败", () => {
  withFixture((root) => {
    fs.rmSync(path.join(root, "clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs"));
    expectFailure(root, /registered file does not exist.*BannerBatchMakeOptions\.cs/i);
  });
});

test("38 豁免路径为绝对路径时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].path = path.join(
      root,
      "clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs",
    );
    writeContract(root, contract);
    expectFailure(root, /path must be relative/i);
  });
});

test("39 豁免路径包含通配符时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].path = "clients/cdr/src/Core/Host/*.cs";
    writeContract(root, contract);
    expectFailure(root, /path must be exact, no glob wildcard/i);
  });
});

test("40 豁免 reason 为空时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].reason = " ";
    writeContract(root, contract);
    expectFailure(root, /reason must be non-empty/i);
  });
});

test("41 豁免 owner 为空时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].owner = "";
    writeContract(root, contract);
    expectFailure(root, /owner must be non-empty/i);
  });
});

test("42 豁免 value 不在契约颜色集合时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions[0].value = "#123456";
    writeContract(root, contract);
    expectFailure(root, /value is not a contract color/i);
  });
});

test("43 重复豁免登记时，校验失败", () => {
  withFixture((root) => {
    const contract = readContract(root);
    contract.consumers.cdr.scanExemptions.push({ ...contract.consumers.cdr.scanExemptions[0] });
    writeContract(root, contract);
    expectFailure(root, /duplicate exemption/i);
  });
});

test("44 新增未登记 CDR CSS 品牌消费时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/NewBrand.css", ":root { --brand: #0b1220; }\n");
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/NewBrand\.css/i);
  });
});

test("45 新增未登记 CDR HTML 内联品牌消费时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/NewBrand.html", "<style>.brand { color: #EDEDED; }</style>\n");
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/NewBrand\.html/i);
  });
});

test("46 新增未登记 CDR JS 品牌消费时，校验失败", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/NewBrand.js", 'const brand = "#191919";\n');
    expectFailure(root, /unregistered brand consumer file.*CDR: clients\/cdr\/src\/Core\/NewBrand\.js/i);
  });
});

test("47 已登记 WebUI CSS 正常通过", () => {
  withFixture((root) => {
    const result = runValidator(root);
    assert.equal(result.status, 0, `registered WebUI CSS should pass: ${result.stderr}`);
  });
});

test("48 修改 WebUI 暗色 --accent 映射后，校验失败", () => {
  withFixture((root) => {
    const file = "clients/cdr/src/WebUI/assets/index.css";
    writeFile(root, file, readFile(root, file).replace("--accent:#07c160", "--accent:#000000"));
    expectFailure(root, /CDR WebUI dark.*--accent/i);
  });
});

test("49 修改 WebUI 亮色 --panel-elevated 映射后，校验失败", () => {
  withFixture((root) => {
    const file = "clients/cdr/src/WebUI/assets/index.css";
    writeFile(root, file, readFile(root, file).replace("--panel-elevated:#f7f7f7", "--panel-elevated:#000000"));
    expectFailure(root, /CDR WebUI light.*--panel-elevated/i);
  });
});

test("50 修改 WebUI 暗色 --panel-elevated 映射后，校验失败", () => {
  withFixture((root) => {
    const file = "clients/cdr/src/WebUI/assets/index.css";
    writeFile(root, file, readFile(root, file).replace("--panel-elevated:#252525", "--panel-elevated:#000000"));
    expectFailure(root, /CDR WebUI dark.*--panel-elevated/i);
  });
});

test("51 WebUI 新增未登记颜色变量时，校验失败", () => {
  withFixture((root) => {
    const file = "clients/cdr/src/WebUI/assets/index.css";
    writeFile(root, file, `${readFile(root, file)}\n:root { --new-brand-color: #123456; }\n`);
    expectFailure(root, /unregistered color variable.*--new-brand-color/i);
  });
});

test("52 HTML 和 JS 注释中的品牌色不会误报", () => {
  withFixture((root) => {
    writeFile(root, "clients/cdr/src/Core/CommentOnly.html", "<!-- #07C160 -->\n");
    writeFile(root, "clients/cdr/src/Core/CommentOnly.js", "// #07C160\n");
    const result = runValidator(root);
    assert.equal(result.status, 0, `comment-only CDR html/js should pass: ${result.stderr}`);
  });
});
