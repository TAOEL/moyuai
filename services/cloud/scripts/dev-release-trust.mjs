#!/usr/bin/env node
/*
 * 本地开发用：生成 /releases/keyring 需要的测试发布信任材料。
 *
 * 为什么放仓库外：release-keygen.ts 明确禁止把发布私钥写进仓库；
 * 默认目录 %LOCALAPPDATA%\MoyuTest\release-trust 与默认服务配置一致，
 * 生成一次即可让 GET /releases/keyring 在 NODE_ENV=development 下返回 200。
 */
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const serverRoot = path.resolve(here, "..");

function defaultOutputDirectory() {
  const explicit = process.env.RELEASE_TRUST_LOCAL_DIR?.trim();
  if (explicit) return path.resolve(explicit);
  if (process.env.LOCALAPPDATA) {
    return path.join(process.env.LOCALAPPDATA, "MoyuTest", "release-trust");
  }
  return path.join(os.homedir(), ".moyu", "release-trust");
}

const outDir = defaultOutputDirectory();
const parentDir = path.dirname(outDir);
const keyringPath = path.join(outDir, "release-keyring.json");
const rootTrustPath = path.join(outDir, "root-trust.json");

if (fs.existsSync(keyringPath) && fs.existsSync(rootTrustPath)) {
  console.log(`Release trust already exists: ${outDir}`);
  console.log("Set RELEASE_TRUST_MODE=test only for local development; production must use prod.");
  process.exit(0);
}

// release-keygen.ts 要求目标目录不存在、父目录 ACL 已由当前身份独占。
// 这里先创建并加固父目录；目标目录留给 keygen 自己创建，避免误复用旧密钥。
fs.mkdirSync(parentDir, { recursive: true });
const harden = spawnSync(
  process.execPath,
  [
    "-r",
    "ts-node/register",
    "-e",
    "require('./scripts/windows-key-acl.ts').hardenWindowsPrivateDirectory(process.env.MOYU_RELEASE_TRUST_PARENT)",
  ],
  {
    cwd: serverRoot,
    stdio: "inherit",
    env: { ...process.env, MOYU_RELEASE_TRUST_PARENT: parentDir },
  },
);
if (harden.status !== 0) {
  console.error("FAIL parent directory ACL hardening failed");
  process.exit(harden.status ?? 1);
}

if (fs.existsSync(outDir)) {
  try {
    // 只允许清理空目录；有内容说明可能已有密钥，不能擅自删除。
    fs.rmdirSync(outDir);
  } catch {
    console.error(`FAIL release trust directory already exists and is not empty: ${outDir}`);
    process.exit(1);
  }
}

const result = spawnSync(
  process.execPath,
  [
    "-r",
    "ts-node/register",
    path.join(serverRoot, "scripts", "release-keygen.ts"),
    "--environment",
    "test",
    "--out",
    outDir,
  ],
  { cwd: serverRoot, stdio: "inherit", env: process.env },
);
if (result.status !== 0) {
  console.error("FAIL local release trust generation failed");
  process.exit(result.status ?? 1);
}
if (!fs.existsSync(keyringPath) || !fs.existsSync(rootTrustPath)) {
  console.error(`FAIL generated trust files are incomplete under ${outDir}`);
  process.exit(1);
}
console.log(`Release trust ready: ${outDir}`);
console.log("Local defaults will use these paths when RELEASE_TRUST_MODE is unset.");
