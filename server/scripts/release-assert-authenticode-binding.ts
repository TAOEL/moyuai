import fs from "node:fs";
import path from "node:path";
import {
  assertAuthenticodeEvidenceBindsPackage,
  parseAuthenticodeEvidenceJson,
} from "../src/releases/release-authenticode";
import { sha256Hex } from "../src/releases/release-contract";

/*
 * 只复核 evidence 是否绑定当前文件快照，不验证签名和信任链；
 * 用于在生成 evidence 后替换文件做真实的绑定负向测试。
 */
function arg(name: string): string {
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0 || !process.argv[index + 1]) throw new Error(`missing --${name}`);
  return process.argv[index + 1];
}

function main(): void {
  const evidence = parseAuthenticodeEvidenceJson(fs.readFileSync(path.resolve(arg("evidence")), "utf8"));
  const bytes = fs.readFileSync(path.resolve(arg("package")));
  assertAuthenticodeEvidenceBindsPackage(evidence, sha256Hex(bytes), bytes.length);
  process.stdout.write(`BINDING_OK sha256=${evidence.packageSha256.slice(0, 12)} size=${evidence.packageSize}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}
