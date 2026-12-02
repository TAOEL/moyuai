import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { scanText, runScan } from "./check-memory-secrets.mjs";

/**
 * 这些用例只造临时假文件，不读取真实 .env、证书或原始证据。
 * 关键断言有两条：假秘密必须被抓到；输出里绝不能出现秘密原文。
 */
function tempRoot() {
  return fs.mkdtempSync(path.join(os.tmpdir(), "moyu-secret-check-"));
}

test("正常文本不误报", () => {
  const text = [
    "# 交接文档",
    "运行 npm run test:server 即可。",
    "口令字段由后台配置，不在代码里。",
    "这里的 token 一词只是普通名词，没有赋值。",
  ].join("\n");
  assert.equal(scanText(text).length, 0);
});

test("假密码被识别", () => {
  const hits = scanText('password = "abcd1234efgh5678"');
  assert.ok(hits.some((hit) => hit.rule === "键值型凭据"));
});

test("假 JWT 被识别", () => {
  const hits = scanText("Bearer eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijklmnop");
  assert.ok(hits.some((hit) => hit.rule === "JWT"));
});

test("私钥块被识别", () => {
  const hits = scanText("-----BEGIN RSA PRIVATE KEY-----");
  assert.ok(hits.some((hit) => hit.rule === "私钥块"));
});

test("中文口令被识别", () => {
  const hits = scanText("管理员口令：Moyu@Test2026");
  assert.ok(hits.some((hit) => hit.rule === "中文口令"));
});

test("命中结果不包含秘密原文", () => {
  const secret = "abcd1234efgh5678";
  const hits = scanText(`password = "${secret}"`);
  assert.ok(hits.length > 0);
  // 命中对象只有行号/规则/长度三个字段，天然无法回显原文
  assert.deepEqual(Object.keys(hits[0]).sort(), ["length", "line", "rule"]);
  assert.ok(!JSON.stringify(hits).includes(secret));
});

test("目录扫描跳过 .env 与私钥文件", () => {
  const root = tempRoot();
  fs.mkdirSync(path.join(root, "docs", "memory"), { recursive: true });
  fs.writeFileSync(path.join(root, "docs", "memory", "note.md"), "- 现象：正常记录\n", "utf8");
  fs.writeFileSync(path.join(root, ".env"), "PASSWORD=abcd1234efgh5678\n", "utf8");
  fs.writeFileSync(path.join(root, "server.key"), "-----BEGIN RSA PRIVATE KEY-----\n", "utf8");

  const result = runScan({ root, targets: [".", "docs/memory"] });
  assert.equal(result.findings.length, 0, JSON.stringify(result.findings));
});

test("收件箱里的假秘密会被拦下", () => {
  const root = tempRoot();
  fs.mkdirSync(path.join(root, "docs", "memory", "inbox"), { recursive: true });
  fs.writeFileSync(
    path.join(root, "docs", "memory", "inbox", "2026-12-02-bad.md"),
    "顺手记一下：password = \"abcd1234efgh5678\"\n",
    "utf8"
  );

  const result = runScan({ root, targets: ["docs/memory"] });
  assert.ok(result.findings.length > 0);
  assert.ok(!JSON.stringify(result.findings).includes("abcd1234efgh5678"));
});
