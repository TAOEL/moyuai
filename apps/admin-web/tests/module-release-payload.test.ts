import { describe, expect, it } from "vitest";
import { buildModuleReleasePayload } from "../src/pages/moduleReleasePayload";

describe("ModuleReleasesPage payload", () => {
  it("只提交 artifactRef + manifestJson，不回传旧台账字段", () => {
    const payload = buildModuleReleasePayload({
      moduleKey: " module.ai.ocr ",
      host: "cdr",
      channel: "stable",
      version: " 2.0.0 ",
      artifactRef: " artifact-ocr-2.0.0.zip ",
      manifestJson: '{"schema":"moyu.module.manifest.v1"}',
      notes: " 发布说明 ",
      reason: " 验签发布 ",
    });

    expect(payload).toEqual({
      moduleKey: "module.ai.ocr",
      host: "cdr",
      channel: "stable",
      version: "2.0.0",
      artifactRef: "artifact-ocr-2.0.0.zip",
      manifestJson: '{"schema":"moyu.module.manifest.v1"}',
      notes: "发布说明",
      reason: "验签发布",
    });
    expect(payload).not.toHaveProperty("sha256");
    expect(payload).not.toHaveProperty("sizeBytes");
    expect(payload).not.toHaveProperty("downloadUrl");
    expect(payload).not.toHaveProperty("signature");
    expect(payload).not.toHaveProperty("signatureKeyId");
  });
});
