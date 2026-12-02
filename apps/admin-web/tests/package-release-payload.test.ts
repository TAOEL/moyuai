import { describe, expect, it } from "vitest";
import {
  buildExternalReleasePayload,
  isPanDownloadUrl,
  megabytesToBytes,
  validateExternalRelease,
  type ExternalReleaseFormValues,
} from "../src/pages/packageReleasePayload";

const validValues: ExternalReleaseFormValues = {
  channel: "beta",
  version: "0.1.7",
  packageFileName: "Moyu.Cdr-0.1.7.zip",
  packageFormat: "zip",
  downloadUrl: "https://pan.baidu.com/s/1AbCdEf",
  packageSha256: "a".repeat(64),
  sizeMb: 125.9,
  releaseNotes: "网盘外链冒烟",
  reason: "验证后台外链发布链路",
};

describe("packageReleasePayload", () => {
  it("合法表单不会产生校验错误", () => {
    expect(validateExternalRelease(validValues)).toEqual([]);
  });

  it("MB 按 1024 进制换算成字节并四舍五入", () => {
    expect(megabytesToBytes(1)).toBe(1048576);
    expect(megabytesToBytes(125.9)).toBe(132015718);
  });

  it("只认百度网盘的三家域名，仿冒后缀不算", () => {
    expect(isPanDownloadUrl("https://pan.baidu.com/s/1AbCdEf")).toBe(true);
    expect(isPanDownloadUrl("https://yun.baidu.com/s/1AbCdEf")).toBe(true);
    expect(isPanDownloadUrl("https://pan.baidu.com.evil.com/s/1AbCdEf")).toBe(false);
    expect(isPanDownloadUrl("http://pan.baidu.com/s/1AbCdEf")).toBe(false);
    expect(isPanDownloadUrl("https://example.com/Moyu.Cdr-0.1.7.zip")).toBe(false);
  });

  it("非网盘链接、坏摘要、0 MB 会同时报出来", () => {
    const problems = validateExternalRelease({
      ...validValues,
      downloadUrl: "https://example.com/share",
      packageSha256: "ABC",
      sizeMb: 0,
    });

    expect(problems.some((item) => item.includes("百度网盘"))).toBe(true);
    expect(problems.some((item) => item.includes("SHA256"))).toBe(true);
    expect(problems.some((item) => item.includes("包大小"))).toBe(true);
  });

  it("构建请求体时统一 trim 并把摘要转小写", () => {
    const payload = buildExternalReleasePayload({
      ...validValues,
      version: " 0.1.7 ",
      packageSha256: "A".repeat(64),
      releaseNotes: "  ",
    });

    expect(payload.version).toBe("0.1.7");
    expect(payload.packageSha256).toBe("a".repeat(64));
    expect(payload.packageSize).toBe(132015718);
    // 空说明不往服务端送空字符串，保持字段可选语义。
    expect(payload.releaseNotes).toBeUndefined();
    // 签名只能由服务端做，浏览器请求体里不该出现 signature 字段。
    expect(Object.keys(payload)).not.toContain("signature");
  });
});
