import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  assertControlledPrivateDirectory,
  hardenWindowsPrivateDirectory,
} from "./windows-key-acl";
import { findRepositoryRoot } from "./release-key-path";

/*
 * Authenticode 验签和 evidence 哈希必须看同一份字节。这里先把安装包
 * 复制到仓库外、当前用户目录内的受控目录，后续只对这个副本做 Windows
 * 验签和哈希；原始 --package 在复制完成后不再参与信任判断。
 * 目录不能落在共享 %TEMP% 根下：那里父目录的 ACL 不受本工具控制，
 * 必须在复制前后都用和私钥目录相同的 owner-only 检查 fail-closed。
 */
export interface AuthenticodePackageSnapshot {
  path: string;
  read(): Buffer;
  dispose(): void;
}

export function createAuthenticodePackageSnapshot(packagePath: string): AuthenticodePackageSnapshot {
  const source = path.resolve(packagePath);
  if (!fs.statSync(source).isFile()) throw new Error("package path is not a file");
  const repositoryRoot = findRepositoryRoot(__dirname);
  const baseDirectory = resolveSnapshotBaseDirectory();
  const tempDir = fs.mkdtempSync(path.join(baseDirectory, "moyu-authenticode-"));
  try {
    const realTemp = fs.realpathSync(tempDir);
    // 目录必须在仓库外，否则仍然可能被 Git/Docker 扫到。
    if (!samePath(realTemp, tempDir)) {
      throw new Error("authenticode snapshot directory resolves through a link");
    }
    if (isInsideRepository(realTemp, repositoryRoot)) {
      throw new Error("authenticode snapshot directory must be outside the repository");
    }
    // 复制前先收紧并复核目录 ACL；复制后再收紧文件 ACL 并复核，
    // 避免副本在验证窗口被替换。这里复用私钥目录的 owner-only 检查。
    hardenAndAssertPrivateDirectory(tempDir);
    const snapshotPath = path.join(tempDir, `package${path.extname(source) || ".bin"}`);
    fs.copyFileSync(source, snapshotPath, fs.constants.COPYFILE_EXCL);
    hardenAndAssertPrivateDirectory(tempDir);
    return {
      path: snapshotPath,
      read: () => fs.readFileSync(snapshotPath),
      dispose: () => fs.rmSync(tempDir, { recursive: true, force: true }),
    };
  } catch (error) {
    try {
      fs.rmSync(tempDir, { recursive: true, force: true });
    } catch {
      // 清理失败不能掩盖真正的快照/ACL 错误。
    }
    throw error;
  }
}

function resolveSnapshotBaseDirectory(): string {
  if (process.platform === "win32") {
    // 共享 %TEMP% 的父目录 ACL 不在本工具控制范围内；Windows 上固定使用
    // 当前用户的 LOCALAPPDATA，使受控目录位于用户配置内。
    const localAppData = (process.env.LOCALAPPDATA ?? "").trim();
    if (localAppData.length === 0) {
      throw new Error("LOCALAPPDATA is required for authenticode snapshot containment");
    }
    return path.resolve(localAppData);
  }
  return path.resolve(os.tmpdir());
}

function hardenAndAssertPrivateDirectory(directory: string): void {
  if (process.platform !== "win32") return;
  hardenWindowsPrivateDirectory(directory);
  assertControlledPrivateDirectory(directory);
}

function isInsideRepository(directory: string, repositoryRoot: string): boolean {
  const relative = path.relative(path.resolve(repositoryRoot), path.resolve(directory));
  const firstSegment = relative.split(path.sep)[0];
  return relative === "" || (firstSegment !== ".." && !path.isAbsolute(relative));
}

function samePath(left: string, right: string): boolean {
  const a = path.resolve(left);
  const b = path.resolve(right);
  return process.platform === "win32" ? a.toLowerCase() === b.toLowerCase() : a === b;
}
