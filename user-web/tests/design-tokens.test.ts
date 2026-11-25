import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

/*
 * AC-02-04：design tokens 三方一致性（契约 ↔ globals.css ↔ DESIGN.md）。
 * 为什么用测试而不是目测：数值漂移必须机器可查；改 DESIGN.md 或契约后这里会立刻 FAIL。
 * 运行方式：在 user-web 目录 npm test（cwd 即工程根）。
 */
const root = process.cwd();
const repoRoot = path.resolve(root, "..");
const tokens = JSON.parse(
  readFileSync(path.join(repoRoot, "contracts", "design-tokens.v1.json"), "utf8"),
);
const css = readFileSync(path.join(root, "src", "app", "globals.css"), "utf8");
const design = readFileSync(path.join(repoRoot, "DESIGN.md"), "utf8");

describe("design tokens v1 一致性", () => {
  it("色彩 tokens：契约 ↔ globals.css ↔ DESIGN.md 三方一致", () => {
    for (const [name, value] of Object.entries(tokens.colors as Record<string, string>)) {
      expect(css, `globals.css 缺少 --${name}`).toContain(`--${name}: ${value};`);
      expect(design, `DESIGN.md 缺少 ${value}`).toContain(value);
    }
  });

  it("圆角与间距档位与 DESIGN.md §2.3 一致", () => {
    expect(css).toContain("--radius-control: 7px");
    expect(css).toContain("--radius-card: 12px");
    expect(css).toContain("--radius-badge: 999px");
    expect(tokens.spacing).toEqual([4, 8, 12, 16, 24, 32]);
    expect(design).toContain("`4 / 8 / 12 / 16 / 24 / 32`");
  });

  it("深色主题与正文字体族一致", () => {
    expect(css).toContain("color-scheme: dark");
    expect(css).toContain(tokens.typography.body.family);
    expect(design).toContain(tokens.typography.body.family);
  });
});