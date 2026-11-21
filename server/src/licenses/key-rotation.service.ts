import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES, AuditAction } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";
import { KeyIdRegistryService } from "./key-id-registry.service";
import { LicenseKeyService } from "./license-key.service";
import { OfflineGrantKeyService } from "./offline-grant-key.service";

export interface KeyRotationInput {
  kid: string;
  privateKeyPem: string;
  publicKeyPem: string;
  actorId: string;
  correlationId: string;
  onPersisted?: (tx: Prisma.TransactionClient) => Promise<void>;
}

@Injectable()
export class KeyRotationService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly registry: KeyIdRegistryService,
    private readonly online: LicenseKeyService,
    private readonly offline: OfflineGrantKeyService,
    private readonly audit: AuditService,
    private readonly rateLimit: RateLimitService,
  ) {}

  async rotateOnline(input: KeyRotationInput): Promise<{ activeKid: string; previousKid: string }> {
    await this.rateLimit.assertAdminSensitive(input.actorId, "key.online.rotate");
    const descriptor = this.online.validateKeyMaterial(
      input.kid,
      input.privateKeyPem,
      input.publicKeyPem,
    );
    const previousKid = this.online.getKeyId();
    await this.persistRotation(descriptor, previousKid, input, AUDIT_ACTIONS.onlineKeyRotated);
    this.online.activateKey(input.kid, input.privateKeyPem, input.publicKeyPem);
    return { activeKid: input.kid, previousKid };
  }

  async rotateOffline(input: KeyRotationInput): Promise<{ activeKid: string; previousKid: string }> {
    await this.rateLimit.assertAdminSensitive(input.actorId, "key.offline.rotate");
    const descriptor = this.offline.validateKeyMaterial(
      input.kid,
      input.privateKeyPem,
      input.publicKeyPem,
    );
    const previousKid = this.offline.getKeyId();
    await this.persistRotation(descriptor, previousKid, input, AUDIT_ACTIONS.offlineKeyRotated);
    this.offline.activateKey(input.kid, input.privateKeyPem, input.publicKeyPem);
    return { activeKid: input.kid, previousKid };
  }

  private async persistRotation(
    descriptor: {
      kid: string;
      keyType: "online" | "offline";
      publicKeyFingerprint: string;
      publicKeyPem: string;
    },
    previousKid: string,
    input: KeyRotationInput,
    action: AuditAction,
  ): Promise<void> {
    await this.prisma.$transaction(async (tx) => {
      await this.registry.assertAvailable(descriptor, tx);
      await this.registry.markActive(descriptor, previousKid, tx);
      await this.audit.record(
        {
          actorId: input.actorId,
          action,
          targetType: AUDIT_TARGET_TYPES.signingKey,
          targetId: descriptor.kid,
          correlationId: input.correlationId,
          metadata: { keyType: descriptor.keyType, previousKid },
        },
        tx,
      );
      await input.onPersisted?.(tx);
    });
  }
}
