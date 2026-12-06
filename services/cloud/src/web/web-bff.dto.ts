import { IsOptional, IsString, MaxLength } from "class-validator";

/** 进后台交接：只允许带一个站内相对路径，具体白名单由服务端再判一次。 */
export class AdminHandoffDto {
  @IsOptional()
  @IsString()
  @MaxLength(300)
  returnTo?: string;
}
