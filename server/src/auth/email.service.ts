import { Injectable, Logger } from "@nestjs/common";
import { config } from "../config";

@Injectable()
export class EmailService {
  private readonly logger = new Logger(EmailService.name);
  private readonly lastTokens = new Map<string, { token: string; kind: string; sentAt: number }>();

  sendVerification(email: string, token: string): void {
    this.lastTokens.set(email.toLowerCase(), { token, kind: "verify", sentAt: Date.now() });
    if (config.devExposeEmailTokens) {
      this.logger.warn(`DEV verification token for ${email}: ${token}`);
    } else {
      this.logger.log(`Verification email queued for ${email}`);
    }
  }

  sendPasswordReset(email: string, token: string): void {
    this.lastTokens.set(email.toLowerCase(), { token, kind: "reset", sentAt: Date.now() });
    if (config.devExposeEmailTokens) {
      this.logger.warn(`DEV password reset token for ${email}: ${token}`);
    } else {
      this.logger.log(`Password reset email queued for ${email}`);
    }
  }

  lastTokenFor(email: string): { token: string; kind: string } | undefined {
    const value = this.lastTokens.get(email.toLowerCase());
    return value ? { token: value.token, kind: value.kind } : undefined;
  }
}
