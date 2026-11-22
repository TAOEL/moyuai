import { IsEmail, IsIn, IsOptional, IsString, Length, Matches } from "class-validator";

const PRODUCT_ID = /^prod_[A-Za-z0-9_-]{3,64}$/;
const HOSTS = ["cdr", "photoshop", "illustrator"] as const;

export class ReleasesQueryDto {
  @IsString()
  @Matches(PRODUCT_ID)
  productId!: string;

  @IsOptional()
  @IsString()
  @IsIn(HOSTS)
  host?: (typeof HOSTS)[number];

  @IsOptional()
  @IsString()
  @Length(1, 32)
  hostVersion?: string;

  @IsOptional()
  @IsString()
  @Length(1, 32)
  appVersion?: string;
}

export class AnnouncementsQueryDto {
  @IsString()
  @Matches(PRODUCT_ID)
  productId!: string;
}

export class FeedbackCreateDto {
  @IsString()
  @IsIn(["bug", "suggestion", "other"])
  category!: "bug" | "suggestion" | "other";

  @IsString()
  @Length(10, 2000)
  message!: string;

  @IsOptional()
  @IsEmail()
  @Length(3, 254)
  contactEmail?: string;

  @IsOptional()
  @IsString()
  @Length(1, 32)
  appVersion?: string;

  @IsOptional()
  @IsString()
  @IsIn(["cdr", "ps", "ai"])
  host?: "cdr" | "ps" | "ai";

  @IsOptional()
  @IsString()
  @Length(1, 32)
  hostVersion?: string;
}
