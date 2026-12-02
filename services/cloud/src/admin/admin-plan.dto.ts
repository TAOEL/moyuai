import {
  ArrayMaxSize,
  IsArray,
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
 * T-ADMIN-11：套餐维护入参。
 * 套餐只影响“之后”的订单与订阅；历史订单金额和订阅快照不会随改价回写。
 */
export class AdminPlanCreateDto {
  @IsString()
  @Matches(/^[a-z][a-z0-9-]{1,31}$/, {
    message: "code must be 2-32 lowercase letters, digits or hyphens",
  })
  code!: string;

  @IsString()
  @Length(1, 60)
  name!: string;

  @IsOptional()
  @IsString()
  @MaxLength(3000)
  description?: string | null;

  @IsInt()
  @Min(0)
  @Max(100_000_000)
  priceCents!: number;

  @IsOptional()
  @Matches(/^[A-Z]{3}$/, { message: "currency must be a 3-letter code" })
  currency?: string;

  @IsOptional()
  @IsInt()
  @Min(1)
  @Max(3650)
  periodDays?: number | null;

  @IsOptional()
  @IsInt()
  @Min(1)
  @Max(1000)
  deviceLimit?: number | null;

  @IsArray()
  @ArrayMaxSize(50)
  @IsString({ each: true })
  @MaxLength(64, { each: true })
  moduleKeys!: string[];

  @IsOptional()
  @IsIn(["active", "inactive"])
  status?: "active" | "inactive";

  @IsString()
  @Length(1, 256)
  reason!: string;
}

export class AdminPlanUpdateDto {
  @IsOptional()
  @IsString()
  @Length(1, 60)
  name?: string;

  @IsOptional()
  @IsString()
  @MaxLength(3000)
  description?: string | null;

  @IsOptional()
  @IsInt()
  @Min(0)
  @Max(100_000_000)
  priceCents?: number;

  @IsOptional()
  @Matches(/^[A-Z]{3}$/, { message: "currency must be a 3-letter code" })
  currency?: string;

  @IsOptional()
  @IsInt()
  @Min(1)
  @Max(3650)
  periodDays?: number | null;

  @IsOptional()
  @IsInt()
  @Min(1)
  @Max(1000)
  deviceLimit?: number | null;

  @IsOptional()
  @IsArray()
  @ArrayMaxSize(50)
  @IsString({ each: true })
  @MaxLength(64, { each: true })
  moduleKeys?: string[];

  @IsOptional()
  @IsIn(["active", "inactive"])
  status?: "active" | "inactive";

  @IsString()
  @Length(1, 256)
  reason!: string;
}
