#!/usr/bin/env node
/**
 * 秘密扫描器
 *
 * 为什么需要它：交接文档和「经验收件箱」最容易被顺手贴上一句口令、一个 Token，
 * 一旦进了 Git，删都删不干净。这个脚本只做一件事：在文档类文件里找密钥样式，
 * 命中时只报「哪个文件第几行、什么类型、多长」，**绝不回显原文**。
 *
 * 刻意不读的东西：.env、证书/私钥文件、旧 T4-08 证据目录（现 local/evidence/t4-08-legacy）里的原始敏感证据。
 * 不读它们不是漏检，而是这些文件本来就不该出现在扫描面里。
 *
 * 用法：
 *   node scripts/governance/check-memory-secrets.mjs
 *   node scripts/governance/check-memory-secrets.mjs --root <目录>
 *
 * 退出码：0 = 干净；1 = 有命中。
 */
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const DEFAULT_TARGETS = [
  "AGENTS.md",
  "README.md",
  "PROJECT_MAP.md",
  "HANDOFF.md",
  "docs/README.md",
  "docs/memory",
  "clients/cdr/AGENTS.md",
];

// 这些扩展名一律不进扫描面：它们本身就是放密钥的地方。
const SKIP_EXT = new Set([".env", ".pem", ".key", ".pfx", ".p12", ".crt", ".cer", ".jks", ".keystore"]);

const RULES = [
  { name: "AWS Access Key", re: /AKIA[0-9A-Z]{16}/g },
  { name: "私钥块", re: /-----BEGIN [A-Z ]*PRIVATE KEY-----/g },
  { name: "JWT", re: /eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}/g },
  {
    name: "键值型凭据",
    re: /(password|passwd|pwd|secret|token|api[_-]?key|access[_-]?key|client[_-]?secret)\s*[:=]\s*["']?([A-Za-z0-9_\-\.]{12,})["']?/gi,
  },
  { name: "中文口令", re: /(口令|密码)\s*[:：=]\s*[^\s，。；]{6,}/g },
];

function shouldSkip(filePath) {
  const ext = path.extname(filePath).toLowerCase();
  if (SKIP_EXT.has(ext)) return true;
  const normalized = filePath.replace(/\\/g, "/");
  // node_modules 与历史敏感证据目录不扫
  if (normalized.includes("/node_modules/")) return true;
  if (normalized.includes("docs/evidence/t4-08") || normalized.includes("刀-t4-08-verify") || normalized.includes("local/evidence/t4-08-legacy")) return true;
  return false;
}

function collectFiles(target, acc = []) {
  if (!fs.existsSync(target)) return acc;
  const stat = fs.statSync(target);
  if (stat.isDirectory()) {
    for (const entry of fs.readdirSync(target)) {
      collectFiles(path.join(target, entry), acc);
    }
  } else if (shouldSkip(target)) {
    return acc;
  } else if (/\.(md|txt|json|mjs|js|ts|ps1|yml|yaml)$/i.test(target)) {
    acc.push(target);
  }
  return acc;
}

/**
 * 扫描一段文本，返回命中列表。
 * 返回值里只有行号、规则名和长度，没有原文——避免「报错反而泄露」。
 */
export function scanText(content) {
  const hits = [];
  const lines = content.split(/\r?\n/);
  lines.forEach((line, index) => {
    for (const rule of RULES) {
      rule.re.lastIndex = 0;
      const match = rule.re.exec(line);
      if (!match) continue;
      hits.push({
        line: index + 1,
        rule: rule.name,
        length: match[0].length,
      });
    }
  });
  return hits;
}

export function runScan({ root, targets = DEFAULT_TARGETS } = {}) {
  const repoRoot = path.resolve(root ?? path.join(path.dirname(fileURLToPath(import.meta.url)), "..", ".."));
  const findings = [];
  let scanned = 0;

  for (const target of targets) {
    const files = collectFiles(path.join(repoRoot, target));
    for (const file of files) {
      // 单个文件读失败不应该让整次扫描假装通过
      let content;
      try {
        content = fs.readFileSync(file, "utf8");
      } catch (error) {
        findings.push({ file: path.relative(repoRoot, file), line: 0, rule: `读取失败：${error.code ?? "未知"}`, length: 0 });
        continue;
      }
      scanned += 1;
      for (const hit of scanText(content)) {
        findings.push({ file: path.relative(repoRoot, file), ...hit });
      }
    }
  }

  return { repoRoot, scanned, findings };
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  const rootArgIndex = process.argv.indexOf("--root");
  const root = rootArgIndex > -1 ? process.argv[rootArgIndex + 1] : undefined;
  const result = runScan({ root });

  for (const finding of result.findings) {
    // 只报位置与类型，不打印任何原文片段
    console.log(`FAIL ${finding.file}:${finding.line} 命中「${finding.rule}」（长度 ${finding.length}，内容已隐去）`);
  }

  if (result.findings.length > 0) {
    console.log(`结果：扫描 ${result.scanned} 个文件，${result.findings.length} 处疑似秘密，请人工替换为占位符`);
    process.exit(1);
  }
  console.log(`结果：扫描 ${result.scanned} 个文件，未发现秘密样式`);
}
