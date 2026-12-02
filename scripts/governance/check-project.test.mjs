import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { runChecks } from "./check-project.mjs";

/**
 * 这些测试只搭假目录，不碰真实仓库。
 * 每个用例都从一个干净样本开始，避免上一个用例的残留影响下一个。
 */
function makeFixture(mutate) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-project-check-"));
  fs.mkdirSync(path.join(root, "server"), { recursive: true });
  fs.mkdirSync(path.join(root, "contracts"), { recursive: true });
  fs.writeFileSync(path.join(root, "README.md"), "# 样本\n\n[契约](./contracts)\n", "utf8");
  fs.writeFileSync(
    path.join(root, "package.json"),
    JSON.stringify({ scripts: { "test:server": "npm --prefix server test" } }, null, 2),
    "utf8"
  );
  fs.writeFileSync(
    path.join(root, "migration-map.json"),
    JSON.stringify(
      {
        version: 1,
        items: [
          { id: "M-001", from: "server", to: "services/cloud", mode: "move", status: "pending" },
          { id: "M-007", from: "contracts", mode: "keep", status: "keep" },
        ],
      },
      null,
      2
    ),
    "utf8"
  );
  if (mutate) mutate(root);
  return root;
}

function addMigrationItem(root, item) {
  const mapPath = path.join(root, "migration-map.json");
  const map = JSON.parse(fs.readFileSync(mapPath, "utf8"));
  map.items.push(item);
  fs.writeFileSync(mapPath, JSON.stringify(map, null, 2), "utf8");
}

test("正常样本：源在位、目标未建、前缀有效、链接可解析", () => {
  const root = makeFixture();
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.equal(result.errors.length, 0, result.errors.join("\n"));
});

test("坏样本：目标目录提前存在 -> 报重复迁移", () => {
  const root = makeFixture((dir) => fs.mkdirSync(path.join(dir, "services", "cloud"), { recursive: true }));
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("目标路径已存在")), result.errors.join("\n"));
});

test("坏样本：源目录已消失但清单仍写未迁移", () => {
  const root = makeFixture((dir) => fs.rmSync(path.join(dir, "server"), { recursive: true, force: true }));
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("源路径不存在")), result.errors.join("\n"));
});

test("坏样本：package.json 前缀指向不存在的目录", () => {
  const root = makeFixture((dir) =>
    fs.writeFileSync(
      path.join(dir, "package.json"),
      JSON.stringify({ scripts: { bad: "npm --prefix nowhere test" } }),
      "utf8"
    )
  );
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("不存在的目录")), result.errors.join("\n"));
});

test("坏样本：命令提前指向尚未迁移的目标", () => {
  const root = makeFixture((dir) =>
    fs.writeFileSync(
      path.join(dir, "package.json"),
      JSON.stringify({ scripts: { early: "npm --prefix services/cloud test" } }),
      "utf8"
    )
  );
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("提前指向")), result.errors.join("\n"));
});

test("坏样本：README 里的相对链接断链", () => {
  const root = makeFixture((dir) =>
    fs.writeFileSync(path.join(dir, "README.md"), "# 样本\n\n[不存在](./docs/missing.md)\n", "utf8")
  );
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("链接指向不存在的目标")), result.errors.join("\n"));
});

test("正常样本：retire done 且路径已删除 -> 不报警", () => {
  const root = makeFixture((dir) =>
    addMigrationItem(dir, { id: "M-016", from: "src", mode: "retire", status: "done" })
  );
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.equal(result.errors.length, 0, result.errors.join("\n"));
  assert.equal(result.warnings.length, 0, result.warnings.join("\n"));
});

test("坏样本：retire done 但路径还在 -> 报已退役残留", () => {
  const root = makeFixture((dir) => {
    fs.mkdirSync(path.join(dir, "src"), { recursive: true });
    addMigrationItem(dir, { id: "M-016", from: "src", mode: "retire", status: "done" });
  });
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.errors.some((line) => line.includes("已退役")), result.errors.join("\n"));
});

test("坏样本：retire pending 但路径已消失 -> 提示待处理路径不存在", () => {
  const root = makeFixture((dir) =>
    addMigrationItem(dir, { id: "M-016", from: "src", mode: "retire", status: "pending" })
  );
  const result = runChecks({ root, entryDocs: ["README.md"] });
  assert.ok(result.warnings.some((line) => line.includes("退役待处理")), result.warnings.join("\n"));
});
