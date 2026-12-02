export interface UserProfileDto {
  userId: string;
  email: string;
  displayName: string;
  // 头像地址（http/https 外链）。为空表示沿用默认头像占位，不影响登录与权益。
  avatarUrl?: string | null;
  status: "active" | "disabled";
  emailVerified: boolean;
  emailVerifiedAt?: string;
}

export interface AuthTokensDto {
  accessToken: string;
  expiresIn: number;
  refreshToken: string;
  refreshExpiresIn: number;
  tokenType: "Bearer";
}

export interface AuthResponseDto {
  tokens: AuthTokensDto;
  user: UserProfileDto;
  correlationId: string;
}

export interface ProfileResponseDto {
  user: UserProfileDto;
  correlationId: string;
}
