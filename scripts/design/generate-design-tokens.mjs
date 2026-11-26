import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

/*
 * T4-05：Admin 端设计令牌生成器。
 * 为什么需要生成：Admin 的 Ant Design 主题不能手写一套与契约无关的色值；
 * 这里把 brand + admin 需要的机器令牌生成 TS，validator 再用 --check 防止漂移。
 */
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const contractPath = path.join(root, "contracts", "design-tokens.v1.json");
const outputPath = path.join(root, "admin-web", "src", "generated", "design-tokens.ts");
const contract = JSON.parse(fs.readFileSync(contractPath, "utf8"));

const brand = contract.brand;
const admin = {
  colorPrimary: brand.accentPrimary,
  colorPrimaryHover: brand.accentPrimaryHover,
  colorPrimaryActive: brand.accentPrimaryActive,
  colorInfo: brand.accentPrimary,
  colorSuccess: brand.accentPrimary,
  shellBg: contract.colors.bg,
};

const content = `// 由 scripts/design/generate-design-tokens.mjs 自动生成，请勿手改。
// 信息源：contracts/design-tokens.v1.json（T4-05）。
export const designTokens = ${JSON.stringify({ brand, admin }, null, 2)} as const;
`;

const check = process.argv.includes("--check");
if (check) {
  const current = fs.existsSync(outputPath) ? fs.readFileSync(outputPath, "utf8") : "";
  if (current !== content) {
    console.error(`DESIGN TOKENS DRIFT: ${path.relative(root, outputPath)} is stale.`);
    process.exit(1);
  }
  console.log(`PASS Admin design tokens generated file is current: ${path.relative(root, outputPath)}`);
} else {
  fs.mkdirSync(path.dirname(outputPath), { recursive: true });
  fs.writeFileSync(outputPath, content, "utf8");
  console.log(`WROTE ${path.relative(root, outputPath)}`);
}
