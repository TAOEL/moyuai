export interface UserProfileDto {
  userId: string;
  email: string;
  displayName: string;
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
