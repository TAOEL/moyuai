import type { AdminPackageReleaseExternalInput } from "../api/types";

/*
 * 服务端外链白名单只有这三家。前端提前拦一次，是为了让人在填表时就明白
 * “随便一个 https 链接不行，必须是网盘分享页”，而不是点了发布才吃 400。
 * 注意：这只是体验优化，真正的安全边界仍在服务端 assertExternalDownloadHost。
 */
export const PAN_DOWNLOAD_HOSTS = ["pan.baidu.com", "yun.baidu.com", "eyun.baidu.com"];

export type ReleaseChannel = "trial" | "beta" | "stable";
export type PackageFormat = "zip" | "nsis-exe";

export interface ExternalReleaseFormValues {
  channel: ReleaseChannel;
  version: string;
  packageFileName: string;
  packageFormat: PackageFormat;
  downloadUrl: string;
  packageSha256: string;
  /** 表单让人填 MB，服务端只认字节，转换统一放在 build 里做。 */
  sizeMb: number;
  releaseNotes?: string;
  reason: string;
}

const VERSION_PATTERN = /^\d+\.\d+\.\d+$/;
const FILE_NAME_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/;
const SHA256_PATTERN = /^[a-f0-9]{64}$/;

/** 只接受 https；http 既不合规也不该出现在更新通道里。 */
export function downloadHostOf(url: string): string | null {
  try {
    const parsed = new URL(url.trim());
    if (parsed.protocol !== "https:") return null;
    return parsed.hostname.toLowerCase();
  } catch {
    return null;
  }
}

/**
 * 精确匹配域名，不用 endsWith。
 * 否则 pan.baidu.com.evil.com 这类仿冒地址会被误判成合法网盘。
 */
export function isPanDownloadUrl(url: string): boolean {
  const host = downloadHostOf(url);
  return host !== null && PAN_DOWNLOAD_HOSTS.includes(host);
}

export function megabytesToBytes(sizeMb: number): number {
  return Math.round(sizeMb * 1024 * 1024);
}

/** 返回给 Form 校验用的人话错误；空数组代表可以提交。 */
export function validateExternalRelease(values: ExternalReleaseFormValues): string[] {
  const errors: string[] = [];
  const version = values.version?.trim() ?? "";
  const fileName = values.packageFileName?.trim() ?? "";
  const sha256 = values.packageSha256?.trim().toLowerCase() ?? "";
  const reason = values.reason?.trim() ?? "";

  if (!VERSION_PATTERN.test(version)) {
    errors.push("版本号必须是三段数字，例如 0.1.7");
  }
  if (!FILE_NAME_PATTERN.test(fileName)) {
    errors.push("包文件名必须以字母或数字开头，并以 .zip 或 .exe 结尾");
  }
  if (!isPanDownloadUrl(values.downloadUrl ?? "")) {
    errors.push("下载链接必须是 https 的百度网盘分享页（pan.baidu.com / yun.baidu.com / eyun.baidu.com）");
  }
  if (!SHA256_PATTERN.test(sha256)) {
    errors.push("SHA256 必须是 64 位小写十六进制字符");
  }
  if (!Number.isFinite(values.sizeMb) || values.sizeMb <= 0) {
    errors.push("包大小必须大于 0 MB");
  } else if (megabytesToBytes(values.sizeMb) > 2000000000) {
    errors.push("包大小超过服务端上限（约 1907 MB）");
  }
  if (reason.length < 2 || reason.length > 256) {
    errors.push("发布原因需要 2–256 个字，会写入审计");
  }
  return errors;
}

export function buildExternalReleasePayload(
  values: ExternalReleaseFormValues,
): AdminPackageReleaseExternalInput {
  return {
    channel: values.channel,
    version: values.version.trim(),
    packageFileName: values.packageFileName.trim(),
    packageFormat: values.packageFormat,
    downloadUrl: values.downloadUrl.trim(),
    // 服务端只认小写摘要；这里统一转小写，避免用户贴大写后莫名被拒。
    packageSha256: values.packageSha256.trim().toLowerCase(),
    packageSize: megabytesToBytes(values.sizeMb),
    releaseNotes: values.releaseNotes?.trim() || undefined,
    reason: values.reason.trim(),
  };
}
