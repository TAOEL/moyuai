// 用途：检查仓库内 Markdown 的相对链接/图片是否真实存在，列出断链。
// 为什么需要：文档搬迁后最容易坏的就是相对链接，而这些链接不会让任何代码测试变红。
// 用法：node scripts/governance/check-doc-links.mjs [仓库根]
// 退出码：0 = 无断链；1 = 有断链（阻断用）；外部链接（http/mailto/file/锚点）不参与检查。

import { execSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const defaultRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const root = path.resolve(process.argv[2] ?? defaultRoot);

// 只查受 Git 跟踪的文件：临时产物、依赖目录天然不在范围内。
const files = execSync('git ls-files', { cwd: root, maxBuffer: 64 * 1024 * 1024 })
  .toString('utf8')
  .split('\n')
  .filter(Boolean)
  .filter((f) => f.toLowerCase().endsWith('.md'));

const linkRe = /\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g;
const broken = [];
let checked = 0;

for (const f of files) {
  const abs = path.join(root, f);
  let text;
  try {
    text = readFileSync(abs, 'utf8');
  } catch {
    continue;
  }
  // 代码块里的括号不是链接，先剔除，避免把示例文本误判成断链。
  text = text.replace(/```[\s\S]*?```/g, '');

  for (const m of text.matchAll(linkRe)) {
    const raw = m[1];
    if (/^(https?:|mailto:|tel:|data:|file:|#)/i.test(raw)) continue;
    const target = raw.split('#')[0];
    if (!target) continue;
    checked += 1;

    let decoded = target;
    try {
      decoded = decodeURI(target);
    } catch {
      // 编码不合法就按原样查
    }
    if (existsSync(path.resolve(path.dirname(abs), decoded))) continue;
    // 也接受"仓库根相对"的写法（/docs/xxx.md）
    if (existsSync(path.join(root, decoded.replace(/^\/+/, '')))) continue;
    broken.push(`${f}  ->  ${raw}`);
  }
}

console.log(`检查 ${files.length} 个 Markdown、${checked} 个相对链接，断链 ${broken.length} 处`);
for (const row of broken) console.log(`  ${row}`);
process.exitCode = broken.length > 0 ? 1 : 0;
