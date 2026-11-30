import { createReleaseTrustFixture, makePackageManifest, makeReleaseMetadata } from "../release-test-fixture";
import {
  assertExternalDownloadHost,
  normalizeReleaseMetadata,
} from "../../src/releases/release-metadata";

// T4-09 外链发布（网盘）：包不落在我们的存储里，下载路径就是一条 https 网盘地址。
// 这里只验证“契约允许什么、拒绝什么”，签名本身由 release-metadata.spec.ts 覆盖。
describe("T4-09 external (netdisk) release download path", () => {
  const fixture = createReleaseTrustFixture();
  const manifest = makePackageManifest(fixture);
  const metadata = makeReleaseMetadata(fixture, Buffer.from("external-package", "utf8"), manifest);

  it("accepts an allowlisted https netdisk url as packageDownloadPath", () => {
    const normalized = normalizeReleaseMetadata({
      ...metadata,
      packageDownloadPath: "https://pan.baidu.com/s/1MoyuDemoLink",
    });
    expect(normalized.packageDownloadPath).toBe("https://pan.baidu.com/s/1MoyuDemoLink");
  });

  it("rejects non-allowlisted hosts and plain http", () => {
    expect(() =>
      normalizeReleaseMetadata({
        ...metadata,
        packageDownloadPath: "https://evil.example.com/Moyu.Cdr-0.1.5.zip",
      }),
    ).toThrow(/not allowlisted/i);

    expect(() =>
      normalizeReleaseMetadata({
        ...metadata,
        packageDownloadPath: "http://pan.baidu.com/s/1MoyuDemoLink",
      }),
    ).toThrow(/v1 format|not allowlisted|https/i);
  });

  it("rejects lookalike hosts that merely contain the allowlisted domain", () => {
    expect(() => assertExternalDownloadHost("https://pan.baidu.com.evil.com/s/1MoyuDemoLink")).toThrow(
      /not allowlisted/i,
    );
  });

  it("keeps the content-addressed path working for internally hosted packages", () => {
    expect(normalizeReleaseMetadata(metadata).packageDownloadPath).toBe(metadata.packageDownloadPath);
  });
});
