import {
  ArrayMaxSize,
  IsArray,
  IsBoolean,
  IsIn,
  IsInt,
  IsOptional,
  IsString,
  Length,
  Matches,
  Max,
  MaxLength,
  Min,
} from "class-validator";

/*
 * T-ADMIN-09：市场内容写接口的入参。
 * 所有写操作都必须带 reason；服务端还会强制 step-up，原因写入审计。
 */
export class AdminMarketCategoryCreateDto {
  @IsString()
  @Matches(/^[a-z0-9][a-z0-9-]{1,31}$/, {
    message: "key must be 2-32 lowercase letters, digits or hyphens",
  })
  key!: string;

  @IsString()
  @Length(1, 40)
  name!: string;

  @IsOptional()
  @IsInt()
  @Min(0)
  @Max(9999)
  sortOrder?: number;

  @IsOptional()
  @IsIn(["active", "inactive"])
  status?: "active" | "inactive";

  @IsString()
  @Length(1, 256)
  reason!: string;
}

export class AdminMarketCategoryUpdateDto {
  @IsOptional()
  @IsString()
  @Length(1, 40)
  name?: string;

  @IsOptional()
  @IsInt()
  @Min(0)
  @Max(9999)
  sortOrder?: number;

  @IsOptional()
  @IsIn(["active", "inactive"])
  status?: "active" | "inactive";

  @IsString()
  @Length(1, 256)
  reason!: string;
}

export class AdminMarketModuleUpdateDto {
  @IsOptional()
  @IsString()
  @MaxLength(64)
  categoryKey?: string | null;

  @IsOptional()
  @IsString()
  @MaxLength(500)
  summary?: string | null;

  @IsOptional()
  @IsArray()
  @ArrayMaxSize(8)
  @IsString({ each: true })
  @MaxLength(24, { each: true })
  tags?: string[];

  @IsOptional()
  @IsString()
  @MaxLength(500)
  coverUrl?: string | null;

  @IsOptional()
  @IsArray()
  @ArrayMaxSize(6)
  @IsString({ each: true })
  @MaxLength(500, { each: true })
  screenshots?: string[];

  @IsOptional()
  @IsString()
  @MaxLength(20000)
  detailMarkdown?: string | null;

  @IsOptional()
  @IsBoolean()
  featured?: boolean;

  @IsOptional()
  @IsInt()
  @Min(0)
  @Max(9999)
  sortOrder?: number;

  @IsString()
  @Length(1, 256)
  reason!: string;
}
