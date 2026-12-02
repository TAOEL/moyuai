import { IsIn, IsOptional, IsString, MaxLength } from "class-validator";

/* 公开版本列表的查询条件：渠道白名单 + 产品 code，避免把任意字符串带进 Prisma。 */
export class PublicReleasesQueryDto {
  @IsOptional()
  @IsIn(["stable", "beta", "trial"])
  channel?: string;

  @IsOptional()
  @IsString()
  @MaxLength(20)
  product?: string;
}
