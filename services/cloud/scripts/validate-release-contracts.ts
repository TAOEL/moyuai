import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

// T4-07 契约 JSON 与跨端固定向量的一致性检查。不依赖额外 JSON Schema 引擎，
// 只校验结构、必填字段和关键格式；签名语义由 server 单测和 C# MSTest 共用同一份 fixture 验证。
const repoRoot = path.resolve(__dirname, "../../..");
const metadataSchema = JSON.parse(fs.readFileSync(path.join(repoRoot, "contracts/release-metadata.v1.json"), "utf8"));
const manifestSchema = JSON.parse(fs.readFileSync(path.join(repoRoot, "contracts/release-package-manifest.v1.json"), "utf8"));
const fixture = JSON.parse(fs.readFileSync(path.join(repoRoot, "tests/fixtures/release-signature-v1.json"), "utf8"));

function assertExactRequired(schema: { required?: string[]; additionalProperties?: boolean }, value: Record<string, unknown>, label: string): void {
  assert.ok(Array.isArray(schema.required) && schema.required.length > 0, `${label} schema missing required`);
  assert.equal(schema.additionalProperties, false, `${label} schema must reject unknown fields`);
  assert.deepEqual(Object.keys(value).sort(), (schema.required ?? []).slice().sort(), `${label} keys must equal schema required`);
}

function assertPattern(value: unknown, pattern: string, label: string): void {
  assert.equal(typeof value, "string", `${label} must be string`);
  assert.match(value as string, new RegExp(pattern), `${label} format mismatch`);
}

assertExactRequired(metadataSchema, fixture.metadata, "metadata");
assertExactRequired(manifestSchema, fixture.manifest, "manifest");
assertPattern(fixture.metadata.schema, "^moyu\\.release\\.metadata\\.v1$", "metadata.schema");
assertPattern(fixture.metadata.version, "^\\d+\\.\\d+\\.\\d+$", "metadata.version");
assertPattern(fixture.metadata.packageSha256, "^[a-f0-9]{64}$", "metadata.packageSha256");
assertPattern(fixture.metadata.packageManifestSha256, "^[a-f0-9]{64}$", "metadata.packageManifestSha256");
assertPattern(fixture.metadata.packageDownloadPath, "^/releases/artifacts/sha256/[a-f0-9]{64}/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\\.exe$", "metadata.packageDownloadPath");
assertPattern(fixture.manifest.schema, "^moyu\\.package\\.manifest\\.v1$", "manifest.schema");
assertPattern(fixture.manifest.version, "^\\d+\\.\\d+\\.\\d+$", "manifest.version");
assert.equal(fixture.manifest.installRoot, "program-files");
assert.equal(fixture.manifest.dataRoot, "local-app-data");
assert.equal(fixture.metadata.packageManifestSha256, fixture.manifestDigest);
assert.equal(fixture.package.sha256.length, 64);
assert.notDeepEqual(fixture.tamperedMetadata, fixture.metadata);
assert.notDeepEqual(fixture.tamperedManifest, fixture.manifest);
process.stdout.write("release contracts: metadata + package manifest + cross-end fixture OK\n");
