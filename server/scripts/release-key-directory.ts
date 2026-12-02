import fs from "node:fs";
import path from "node:path";
import { assertControlledPrivateDirectory, hardenWindowsReleaseKeyDirectory } from "./windows-key-acl";
import { assertReleaseKeyDirectoryOutsideRepository } from "./release-key-path";

/*
 * 测试密钥目录必须在“已存在、受控的父目录”下新建，不能复用已有目录。
 * 目录创建后先确认真实路径没有经过链接跳转，再立刻设置 ACL；只有这两步
 * 都成功，调用方才允许生成和写入私钥。任何一步失败都不能留下私钥。
 */
export function prepareProtectedReleaseKeyDirectory(
  directory: string,
  repositoryRoot: string,
  harden: (directory: string) => void = hardenWindowsReleaseKeyDirectory,
): string {
  const resolved = assertReleaseKeyDirectoryOutsideRepository(
    path.resolve(directory),
    repositoryRoot,
  );
  const parent = path.dirname(resolved);
  let parentStat: fs.Stats;
  try {
    parentStat = fs.statSync(parent);
  } catch {
    throw new Error("release key parent directory does not exist");
  }
  if (!parentStat.isDirectory()) {
    throw new Error("release key parent path is not a directory");
  }

  // 父目录本身也可能是指向仓库的 junction/symlink；先按真实路径再检查一次。
  const parentReal = fs.realpathSync(parent);
  if (!samePath(parentReal, parent)) {
    throw new Error("release key parent directory resolves through a link or junction");
  }
  assertReleaseKeyDirectoryOutsideRepository(parentReal, repositoryRoot);
  // 创建目标目录前就确认父目录已经是当前执行身份独占，且直接上级路径
  // 不能给普通账号替换它的能力；任何 ACL 读取/判断失败都在这里停止。
  assertControlledPrivateDirectory(parentReal);

  if (fs.existsSync(resolved)) {
    throw new Error("release key directory already exists; refusing to reuse it");
  }
  fs.mkdirSync(resolved);
  try {
    const createdReal = fs.realpathSync(resolved);
    if (!samePath(createdReal, resolved)) {
      throw new Error("release key directory resolves through a link or junction");
    }
    assertReleaseKeyDirectoryOutsideRepository(createdReal, repositoryRoot);
    harden(resolved);
    const hardenedReal = fs.realpathSync(resolved);
    if (!samePath(hardenedReal, createdReal)) {
      throw new Error("release key directory changed during ACL hardening");
    }
    return resolved;
  } catch (error) {
    // 失败时只清理本次刚创建的空目录；此时还没有任何私钥写入。
    try {
      fs.rmdirSync(resolved);
    } catch {
      // 目录无法清理不能掩盖真正的权限/链接错误。
    }
    throw error;
  }
}

function samePath(left: string, right: string): boolean {
  const a = path.resolve(left);
  const b = path.resolve(right);
  return process.platform === "win32" ? a.toLowerCase() === b.toLowerCase() : a === b;
}
