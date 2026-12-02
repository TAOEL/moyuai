// 用途：把 user-web/src/page-registry.ts（代码唯一事实源）导出为 contracts/page-registry.v1.json，
// 供 services/cloud/scripts/sync-page-registry.ts 读取。构建/提交前跑：npm run export:registry。
// 为什么用 .ts 直接 import：Node 22.18+ 默认支持类型剥离，清单保持纯数据无运行时依赖。
import { writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { PAGE_REGISTRY } from "../src/page-registry.ts";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const out = path.resolve(root, "../contracts/page-registry.v1.json");

writeFileSync(
  out,
  `${JSON.stringify({ version: 1, source: "user-web/src/page-registry.ts", pages: PAGE_REGISTRY }, null, 2)}\n`,
  "utf8",
);
console.log(`exported ${PAGE_REGISTRY.length} pages -> ${out}`);