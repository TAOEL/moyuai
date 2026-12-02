import {
  Controller,
  Get,
  Header,
  Logger,
  Param,
  Query,
  Req,
  Res,
  StreamableFile,
} from "@nestjs/common";
import type { Response } from "express";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import {
  ReleaseArtifactParamsDto,
  ReleaseLatestQueryDto,
  ReleaseManifestParamsDto,
  ReleaseVersionQueryDto,
} from "../admin/admin-package-release.dto";
import { PackageReleaseService } from "./package-release.service";

function ipOf(request: AuthenticatedRequest): string {
  return request.ip ?? request.socket.remoteAddress ?? "unknown";
}

function assertVersion(version: string): string {
  if (!/^\d+\.\d+\.\d+$/.test(version)) {
    throw new AppError("RELEASE_INVALID", "release version must be x.y.z");
  }
  return version;
}

/*
 * T4-07 公开只读 Release 接口：
 * - 不要求登录或 Bearer Token；
 * - 只返回 published 记录，draft/withdrawn 一律 404；
 * - 元数据对象保持签名字段原样，客户端自行做规范化验签。
 */
@Controller("releases")
export class ReleasePublicController {
  private readonly logger = new Logger("ReleasePublicController");

  constructor(private readonly releases: PackageReleaseService) {}

  @Get("keyring")
  @Header("Cache-Control", "public, max-age=300, must-revalidate")
  keyring() {
    return this.releases.keyring();
  }

  @Get("latest")
  @Header("Cache-Control", "no-store")
  latest(@Query() query: ReleaseLatestQueryDto, @Req() request: AuthenticatedRequest) {
    return this.releases.latest(query, ipOf(request));
  }

  @Get("artifacts/sha256/:sha256/:fileName")
  async download(
    @Param() params: ReleaseArtifactParamsDto,
    @Res({ passthrough: true }) response: Response,
  ): Promise<StreamableFile> {
    const artifact = await this.releases.download(params.sha256, params.fileName);
    this.logger.log(
      `release artifact downloaded sha256=${params.sha256} bytes=${artifact.size} file=${artifact.fileName}`,
    );
    response.setHeader("Content-Type", "application/octet-stream");
    response.setHeader("Content-Length", String(artifact.size));
    response.setHeader("ETag", `"sha256-${params.sha256}"`);
    response.setHeader("X-Moyu-Artifact-Sha256", params.sha256);
    response.setHeader("Cache-Control", "public, max-age=31536000, immutable");
    return new StreamableFile(artifact.bytes);
  }

  /*
   * T4-08 卡 2 补充：Package Manifest sidecar 公开只读接口。
   * - 不需要登录/Token，和 /releases/latest 同等级；
   * - 不做长期缓存：撤回后 CDN 失效能力尚未证明，先按 no-store 处理；
   * - 原样返回存储字节，服务端已在读取时用 packageManifestSha256 复核内容。
   */
  @Get("manifests/:sha256")
  async manifest(
    @Param() params: ReleaseManifestParamsDto,
    @Res({ passthrough: true }) response: Response,
  ): Promise<StreamableFile> {
    const manifest = await this.releases.manifest(params.sha256);
    this.logger.log(
      `release manifest served digest=${params.sha256} bytes=${manifest.size}`,
    );
    response.setHeader("Content-Type", "application/json; charset=utf-8");
    response.setHeader("Content-Length", String(manifest.size));
    response.setHeader("ETag", `"manifest-${params.sha256}"`);
    response.setHeader("X-Moyu-Manifest-Sha256", params.sha256);
    response.setHeader("Cache-Control", "no-store");
    return new StreamableFile(manifest.bytes);
  }

  @Get(":version")
  @Header("Cache-Control", "no-store")
  version(
    @Param("version") version: string,
    @Query() query: ReleaseVersionQueryDto,
    @Req() request: AuthenticatedRequest,
  ) {
    assertVersion(version);
    return this.releases.version(version, query, ipOf(request));
  }
}
