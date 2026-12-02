import fs from "node:fs";
import path from "node:path";

/*
 * 从当前脚本位置向上找 .git，避免把 release-keygen 编译到 dist 后
 * 把 repo 根误判成 server 根。
 */
export function findRepositoryRoot(startDirectory: string): string {
  let current = path.resolve(startDirectory);
  for (let depth = 0; depth < 12; depth += 1) {
    if (fs.existsSync(path.join(current, ".git"))) return current;
    const parent = path.dirname(current);
    if (parent === current) break;
    current = parent;
  }
  throw new Error("cannot locate repository root; refusing to write release keys without a verified boundary");
}

/*
 * 测试密钥目录不能落在 Git 仓库或 Docker build context 内。
 * 这里只做词法路径边界检查；真正的文件访问隔离仍由 Windows ACL 负责。
 * 调用方不能通过把 --out 指向 repo/server 来让私钥进入可提交/可打包目录。
 */
export function assertReleaseKeyDirectoryOutsideRepository(
  directory: string,
  repositoryRoot: string,
): string {
  const resolvedDirectory = path.resolve(directory);
  const resolvedRepository = path.resolve(repositoryRoot);
  const relative = path.relative(resolvedRepository, resolvedDirectory);
  const firstSegment = relative.split(path.sep)[0];
  const insideRepository =
    relative === "" ||
    (firstSegment !== ".." && !path.isAbsolute(relative));
  if (insideRepository) {
    throw new Error(
      "release key output must not be inside the repository or Docker build context; use an external key directory",
    );
  }
  return resolvedDirectory;
}
