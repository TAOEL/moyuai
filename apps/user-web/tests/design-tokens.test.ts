import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

/*
 * 设计令牌三方一致性（契约 ↔ globals.css ↔ DESIGN.md）。
 * 为什么用测试而不是目测：数值漂移必须机器可查。
 * v2 起网页端以 contracts/web-tokens.v2.json 为准（双主题）；v1 契约仍供 CDR 校验使用。
 */
const root = process.cwd();
/*
 * 2026-12-02 迁移到 apps/user-web 后，本工程距仓库根从 1 层变成 2 层；
 * 这里少写一层 ".." 就会把 apps/ 当成仓库根，契约路径直接 ENOENT。
 */
const repoRoot = path.resolve(root, "..", "..");
const tokens = JSON.parse(
  readFileSync(path.join(repoRoot, "contracts", "web-tokens.v2.json"), "utf8"),
);
const css = readFileSync(path.join(root, "src", "app", "globals.css"), "utf8");
const design = readFileSync(path.join(repoRoot, "DESIGN.md"), "utf8");

function cssBlockOf(selector: string): string {
  const start = css.indexOf(selector);
  expect(start, `globals.css 缺少选择器 ${selector}`).toBeGreaterThanOrEqual(0);
  const open = css.indexOf("{", start);
  const close = css.indexOf("}", open);
  return css.slice(open, close);
}

const darkBlock = cssBlockOf(":root {");
const lightBlock = cssBlockOf(':root[data-theme="light"]');

describe("design tokens v2 一致性", () => {
  it("深色 tokens：契约 ↔ globals.css ↔ DESIGN.md 三方一致", () => {
    for (const [name, value] of Object.entries(tokens.themes.dark as Record<string, string>)) {
      expect(darkBlock, `globals.css 深色缺少 --${name}`).toContain(`--${name}: ${value};`);
      expect(design, `DESIGN.md 缺少 ${value}`).toContain(value);
    }
  });

  it("浅色 tokens：契约 ↔ globals.css ↔ DESIGN.md 三方一致", () => {
    for (const [name, value] of Object.entries(tokens.themes.light as Record<string, string>)) {
      expect(lightBlock, `globals.css 浅色缺少 --${name}`).toContain(`--${name}: ${value};`);
      expect(design, `DESIGN.md 缺少 ${value}`).toContain(value);
    }
  });

  it("圆角与间距档位与 DESIGN.md §9.3 一致", () => {
    expect(css).toContain(`--radius-control: ${tokens.radii.control}`);
    expect(css).toContain(`--radius-card: ${tokens.radii.card}`);
    expect(css).toContain(`--radius-badge: ${tokens.radii.badge}`);
    expect(tokens.spacing).toEqual([4, 8, 12, 16, 24, 32, 48, 64]);
    expect(design).toContain("8px、卡片 12px、标签 999px");
  });

  it("默认深色与浅色切换选择器存在", () => {
    expect(css).toContain("color-scheme: dark");
    expect(css).toContain(':root[data-theme="light"]');
    expect(design).toContain("默认深色");
  });
});
