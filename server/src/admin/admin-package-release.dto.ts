import { Type } from "class-transformer";
import {
  IsBoolean,
  IsIn,
  IsInt,
  IsNotEmpty,
  IsOptional,
  IsString,
  Length,
  Matches,
  Max,
  Min,
  ValidateNested,
} from "class-validator";
import { AdminReasonDto } from "../admin/admin.dto";

export class AuthenticodeEvidenceDto {
  @IsIn(["moyu.authenticode-evidence.v1"])
  schema: string;

  @IsInt()
  @Min(1)
  @Max(1)
  contractVersion: number;

  @IsString()
  @Matches(/^[a-f0-9]{64}$/)
  packageSha256: string;

  @IsInt()
  @Min(1)
  @Max(2000000000)
  packageSize: number;

  @IsIn(["valid", "unsigned", "invalid"])
  status: string;

  @IsOptional()
  @IsString()
  @Length(40, 40)
  signerThumbprint: string | null;

  @IsOptional()
  @IsString()
  @Length(1, 512)
  signerSubject: string | null;

  @IsBoolean()
  timestamped: boolean;

  @IsString()
  @Matches(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/)
  checkedAt: string;

  @IsIn(["RSA-PSS-SHA256"])
  algorithm: string;

  @IsString()
  @Matches(/^release-(test|prod)-[0-9]{4}-[0-9]{2}$/)
  keyId: string;

  @IsString()
  @Matches(/^[A-Za-z0-9_-]{40,8192}$/)
  signature: string;
}

// 管理端只接收“已经签好名的元数据和包清单”，绝不接收私钥。服务端只负责
// 验证、入库和公开只读分发，生产私钥不进入业务服务器。
export class AdminPackageReleasePublishDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  @Length(3, 4000000)
  metadataJson: string;

  @IsString()
  @IsNotEmpty()
  @Length(3, 4000000)
  packageManifestJson: string;

  @ValidateNested()
  @Type(() => AuthenticodeEvidenceDto)
  authenticode: AuthenticodeEvidenceDto;
}

// 外链发布（网盘）：包不经过我们服务器，只登记“版本 + 可点击下载地址 + SHA256”。
// 服务端用本机发布私钥签 metadata（B 方案：私钥在服务器），因此这里禁止客户端自带签名。
export class AdminPackageReleaseExternalDto extends AdminReasonDto {
  @IsOptional()
  @IsString()
  @Matches(/^[a-z][a-z0-9_-]{2,63}$/)
  productId?: string;

  @IsIn(["stable", "beta", "trial"])
  channel: string;

  @IsString()
  @Matches(/^\d+\.\d+\.\d+$/)
  @Length(5, 40)
  version: string;

  @IsString()
  @Matches(/^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/)
  packageFileName: string;

  @IsIn(["nsis-exe", "zip"])
  packageFormat: string;

  @IsString()
  @Matches(/^https:\/\/[A-Za-z0-9.-]+(\/[^\s]*)?$/)
  @Length(12, 300)
  downloadUrl: string;

  @IsString()
  @Matches(/^[a-f0-9]{64}$/)
  packageSha256: string;

  @IsInt()
  @Min(1)
  @Max(2000000000)
  packageSize: number;

  @IsOptional()
  @IsString()
  @Length(0, 300)
  releaseNotes?: string;
}

export class AdminPackageReleaseWithdrawDto extends AdminReasonDto {  @IsOptional()
  @IsString()
  @IsNotEmpty()
  releaseId?: string;
}

export class PackageReleaseListQueryDto {
  @IsOptional()
  @IsString()
  @Length(3, 64)
  productId?: string;

  @IsOptional()
  @IsIn(["stable", "beta", "trial"])
  channel?: string;

  @IsOptional()
  @IsIn(["published", "withdrawn"])
  status?: string;

  @IsOptional()
  @IsString()
  @Matches(/^\d+$/)
  limit?: string;
}

export class ReleaseVersionQueryDto {
  @IsOptional()
  @IsString()
  @Length(3, 64)
  productId?: string;

  @IsOptional()
  @IsIn(["stable", "beta", "trial"])
  channel?: string;

  @IsOptional()
  @IsString()
  @Length(5, 40)
  hostVersion?: string;

  @IsOptional()
  @IsString()
  @Length(5, 40)
  clientVersion?: string;
}

export class ReleaseArtifactParamsDto {
  @IsString()
  @Matches(/^[a-f0-9]{64}$/)
  sha256: string;

  @IsString()
  // 下载路由参数与存储层同口径：允许 .exe 与 .zip 两种制品。
  @Matches(/^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/)
  fileName: string;
}

export class ReleaseManifestParamsDto {
  // 只接受 64 位小写十六进制摘要，直接对应签名 Metadata 的 packageManifestSha256。
  @IsString()
  @Matches(/^[a-f0-9]{64}$/)
  sha256: string;
}

export class ReleaseLatestQueryDto extends ReleaseVersionQueryDto {}
