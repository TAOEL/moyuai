#!/usr/bin/env node
/**
 * 项目结构检查器
 *
 * 为什么需要它：目录迁移最容易出的错不是「搬错」，而是「只改了一半」——
 * 代码搬了新位置，命令还指着旧路径；或者文件还没搬，有人就已经按新路径写了引用。
 * 这个脚本把这三件事变成机器可判定的检查，迁移前后都能跑。
 *
 * 用法：
 *   node scripts/governance/check-project.mjs
 *   node scripts/governance/check-project.mjs --root <仓库根>
 *
 * 退出码：0 = 无错误（允许有警告）；1 = 有错误。
 */
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const ENTRY_DOCS = ["README.md", "PROJECT_MAP.md", "HANDOFF.md", "AGENTS.md", "docs/README.md"];

export function runChecks({ root, mapPath, entryDocs = ENTRY_DOCS } = {}) {
  const repoRoot = path.resolve(root ?? path.join(path.dirname(fileURLToPath(import.meta.url)), "..", ".."));
  const mapFile = mapPath ?? path.join(repoRoot, "migration-map.json");
  const errors = [];
  const warnings = [];
  const infos = [];

  const exists = (rel) => fs.existsSync(path.join(repoRoot, rel));
  const isDir = (rel) => {
    try {
      return fs.statSync(path.join(repoRoot, rel)).isDirectory();
    } catch {
      return false;
    }
  };

  // ---------- 1. 迁移清单与真实目录是否一致 ----------
  let map;
  try {
    map = JSON.parse(fs.readFileSync(mapFile, "utf8"));
  } catch (error) {
    errors.push(`迁移清单读不出来：${mapFile}（${error.message}）`);
    return { repoRoot, errors, warnings, infos };
  }

  const toTargets = new Set();
  for (const item of map.items ?? []) {
    if (item.to) {
      toTargets.add(item.to.replace(/[\\/]+$/, ""));
    }
  }

  for (const item of map.items ?? []) {
    const { id, from, to, mode, status } = item;
    if (!from) {
      errors.push(`${id}：缺少 from 字段`);
      continue;
    }

    if (mode === "move" && status === "pending") {
      // 未迁移时：源必须在，目标必须不存在。目标已存在说明有人手工建过或迁移过一半。
      if (!exists(from)) {
        errors.push(`${id}：清单写着未迁移，但源路径不存在 -> ${from}`);
      }
      if (to && exists(to)) {
        errors.push(`${id}：目标路径已存在，可能重复迁移或提前创建 -> ${to}`);
      }
    } else if (mode === "move" && status === "done") {
      // 已迁移时：目标必须在，源不应再存在。
      if (to && !exists(to)) {
        errors.push(`${id}：清单写着已迁移，但目标不存在 -> ${to}`);
      }
      if (exists(from)) {
        errors.push(`${id}：已迁移但源路径仍在，属残留，需人工确认 -> ${from}`);
      }
    } else if (mode === "retire") {
      // 退役和“保留”相反：done 表示已经删掉，路径不该再存在；pending 才要求原路径还在。
      if (status === "done") {
        if (exists(from)) {
          errors.push(`${id}：清单写着已退役，但路径仍存在 -> ${from}`);
        }
      } else if (!exists(from)) {
        warnings.push(`${id}：登记为退役待处理，但当前不存在 -> ${from}`);
      }
    } else if (mode === "keep" || mode === "manual") {
      if (!exists(from)) {
        warnings.push(`${id}：登记为保留路径，但当前不存在 -> ${from}`);
      }
    }
  }

  infos.push(`迁移清单：${map.items?.length ?? 0} 条`);

  // ---------- 2. 根 package.json 里的 --prefix 是否指向真实目录 ----------
  const pkgPath = path.join(repoRoot, "package.json");
  if (fs.existsSync(pkgPath)) {
    const pkg = JSON.parse(fs.readFileSync(pkgPath, "utf8"));
    const scripts = pkg.scripts ?? {};
    const pendingTargets = (map.items ?? [])
      .filter((item) => item.mode === "move" && item.status === "pending" && item.to)
      .map((item) => item.to.replace(/[\\/]+$/, ""));

    for (const [name, command] of Object.entries(scripts)) {
      const matches = String(command).matchAll(/--prefix\s+([^\s"']+)/g);
      for (const match of matches) {
        const target = match[1].replace(/^\.\//, "").replace(/[\\/]+$/, "");
        if (!isDir(target)) {
          errors.push(`package.json 的 ${name} 指向不存在的目录 -> ${target}`);
        }
        // 路径已经切到「尚未迁移」的目标上，等于提前切换，迁移时必然对不上。
        if (pendingTargets.includes(target)) {
          errors.push(`package.json 的 ${name} 已提前指向未迁移的目标 -> ${target}`);
        }
      }
    }
  } else {
    warnings.push("根目录没有 package.json，跳过脚本路径检查");
  }

  // ---------- 3. 入口文档里的相对链接是否可用 ----------
  for (const doc of entryDocs) {
    const docPath = path.join(repoRoot, doc);
    if (!fs.existsSync(docPath)) {
      warnings.push(`入口文档不存在 -> ${doc}`);
      continue;
    }
    const content = fs.readFileSync(docPath, "utf8");
    for (const match of content.matchAll(/\[[^\]]*\]\(([^)\s]+)\)/g)) {
      const target = match[1];
      if (/^(https?:|mailto:|#)/i.test(target)) continue;
      const clean = target.split("#")[0];
      if (!clean) continue;
      const resolved = path.resolve(path.dirname(docPath), clean);
      if (!fs.existsSync(resolved)) {
        errors.push(`${doc} 里的链接指向不存在的目标 -> ${target}`);
      }
    }
  }

  return { repoRoot, errors, warnings, infos };
}

// 作为命令行直接运行时才打印并设置退出码；被测试 import 时不产生副作用。
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  const rootArgIndex = process.argv.indexOf("--root");
  const root = rootArgIndex > -1 ? process.argv[rootArgIndex + 1] : undefined;
  const result = runChecks({ root });

  for (const line of result.infos) console.log(`INFO ${line}`);
  for (const line of result.warnings) console.log(`WARN ${line}`);
  for (const line of result.errors) console.log(`FAIL ${line}`);

  if (result.errors.length > 0) {
    console.log(`结果：${result.errors.length} 个错误，${result.warnings.length} 个警告`);
    process.exit(1);
  }
  console.log(`结果：通过（${result.warnings.length} 个警告）`);
}
