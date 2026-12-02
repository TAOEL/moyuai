import { IsInt, IsOptional, IsString, Length, Max, MaxLength, Min } from "class-validator";

export class AdminCreditAdjustDto {
  @IsString()
  @Length(1, 64)
  userId!: string;

  @IsInt()
  @Min(-1_000_000_000)
  @Max(1_000_000_000)
  amount!: number;

  @IsString()
  @Length(1, 256)
  reason!: string;

  @IsOptional()
  @IsString()
  @MaxLength(64)
  refType?: string | null;

  @IsOptional()
  @IsString()
  @MaxLength(128)
  refId?: string | null;
}
