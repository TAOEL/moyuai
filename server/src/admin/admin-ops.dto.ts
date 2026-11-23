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
} from "class-validator";
import { AdminReasonDto } from "./admin.dto";

/*
 * C3-A2 运维侧入参。
 * 字段与 Release / Announcement 表一一对应，但不接受 id、status、publishedAt 这类由服务端决定的字段，
 * 避免调用方把状态改成 published 之外的中间态。
 */
export class AdminReleasePublishDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  productId: string;

  @IsString()
  @Matches(/^\d+\.\d+\.\d+$/)
  version: string;

  @IsOptional()
  @IsIn(["stable", "beta"])
  channel?: string;

  @IsString()
  @Matches(/^\d+\.\d+\.\d+$/)
  minHostVersion: string;

  @IsString()
  @IsNotEmpty()
  minBridgeVersion: string;

  @IsString()
  @Matches(/^[a-f0-9]{64}$/)
  sha256: string;

  @IsInt()
  @Min(1)
  @Max(2000000000)
  sizeBytes: number;

  @IsString()
  @Length(8, 512)
  downloadUrl: string;

  @IsOptional()
  @IsString()
  @Length(0, 4000)
  notes?: string;
}

export class AdminReleaseWithdrawDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  productId: string;

  /** 以路径参数为准；body 里带同一值也可以，但不会覆盖路径。 */
  @IsOptional()
  @IsString()
  @Matches(/^\d+\.\d+\.\d+$/)
  version?: string;

  @IsOptional()
  @IsIn(["stable", "beta"])
  channel?: string;
}

export class AdminAnnouncementPublishDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  productId: string;

  @IsString()
  @Length(1, 200)
  title: string;

  @IsString()
  @Length(1, 4000)
  body: string;

  @IsIn(["info", "warning", "critical"])
  level: string;

  @IsOptional()
  @IsBoolean()
  dismissible?: boolean;

  /** ISO 8601；缺省为发布时刻。 */
  @IsOptional()
  @IsString()
  startsAt?: string;

  /** ISO 8601；缺省为长期有效。 */
  @IsOptional()
  @IsString()
  endsAt?: string;
}

export class AdminAnnouncementRetireDto extends AdminReasonDto {
  @IsString()
  @IsNotEmpty()
  productId: string;

  /** 以路径参数为准。 */
  @IsOptional()
  @IsString()
  @IsNotEmpty()
  announcementId?: string;
}

export class AdminFeedbackCloseDto extends AdminReasonDto {
  /** 以路径参数为准。 */
  @IsOptional()
  @IsString()
  @IsNotEmpty()
  feedbackId?: string;

  @IsOptional()
  @IsIn(["open", "closed"])
  status?: string;
}
