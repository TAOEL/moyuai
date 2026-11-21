import { Injectable, OnModuleInit } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { LicenseKeyService } from "./license-key.service";
import { OfflineGrantKeyService } from "./offline-grant-key.service";
import { KeyDescriptor } from "./key-provider.types";

@Injectable()
export class KeyIdRegistryService implements OnModuleInit {
  constructor(
    private readonly prisma: PrismaService,
    private readonly online: LicenseKeyService,
    private readonly offline: OfflineGrantKeyService,
  ) {}

  async onModuleInit(): Promise<void> {
    await this.synchronize();
  }

  async synchronize(tx?: Prisma.TransactionClient): Promise<void> {
    await this.ensureActive(this.online.getActiveDescriptor(), tx);
    for (const descriptor of this.online.getTrustedDescriptors()) {
      if (descriptor.kid !== this.online.getKeyId()) await this.ensureTrusted(descriptor, tx);
    }
    await this.ensureActive(this.offline.getActiveDescriptor(), tx);
    for (const descriptor of this.offline.getTrustedDescriptors()) {
      if (descriptor.kid !== this.offline.getKeyId()) await this.ensureTrusted(descriptor, tx);
    }
  }

  async assertAvailable(descriptor: KeyDescriptor, tx?: Prisma.TransactionClient): Promise<void> {
    const client = tx ?? this.prisma;
    const existing = await client.keyIdRecord.findUnique({ where: { kid: descriptor.kid } });
    if (existing) {
      throw new AppError("INTERNAL_ERROR", `Signing key id ${descriptor.kid} has already been used`);
    }
  }

  async markActive(
    descriptor: KeyDescriptor,
    previousKid: string,
    tx: Prisma.TransactionClient,
  ): Promise<void> {
    await tx.keyIdRecord.create({
      data: {
        kid: descriptor.kid,
        keyType: descriptor.keyType,
        publicKeyFingerprint: descriptor.publicKeyFingerprint,
        status: "active",
      },
    });
    await tx.keyIdRecord.updateMany({
      where: {
        keyType: descriptor.keyType,
        status: "active",
        kid: { not: descriptor.kid },
      },
      data: { status: "trusted", retiredAt: new Date() },
    });
  }

  private async ensureActive(
    descriptor: KeyDescriptor,
    tx?: Prisma.TransactionClient,
  ): Promise<void> {
    const client = tx ?? this.prisma;
    const persistedActive = await client.keyIdRecord.findFirst({
      where: { keyType: descriptor.keyType, status: "active" },
    });
    if (
      persistedActive &&
      persistedActive.kid !== descriptor.kid &&
      process.env.NODE_ENV !== "test" &&
      process.env.ALLOW_KEY_REACTIVATION !== "true"
    ) {
      throw new AppError(
        "INTERNAL_ERROR",
        `Configured active ${descriptor.keyType} key ${descriptor.kid} differs from persisted active key ${persistedActive.kid}; deploy the persisted private key or explicitly set ALLOW_KEY_REACTIVATION=true`,
      );
    }
    const existing = await client.keyIdRecord.findUnique({ where: { kid: descriptor.kid } });
    if (!existing) {
      await client.keyIdRecord.create({
        data: {
          kid: descriptor.kid,
          keyType: descriptor.keyType,
          publicKeyFingerprint: descriptor.publicKeyFingerprint,
          status: "active",
        },
      });
      return;
    }
    this.assertCompatible(existing, descriptor);
    if (existing.status === "retired") {
      throw new AppError("INTERNAL_ERROR", `Signing key ${descriptor.kid} is retired and cannot be reused`);
    }
    if (existing.status !== "active") {
      await client.keyIdRecord.update({
        where: { kid: descriptor.kid },
        data: { status: "active", lastActivatedAt: new Date(), retiredAt: null },
      });
    }
    await client.keyIdRecord.updateMany({
      where: {
        keyType: descriptor.keyType,
        status: "active",
        kid: { not: descriptor.kid },
      },
      data: { status: "trusted", retiredAt: new Date() },
    });
  }

  private async ensureTrusted(
    descriptor: KeyDescriptor,
    tx?: Prisma.TransactionClient,
  ): Promise<void> {
    const client = tx ?? this.prisma;
    const existing = await client.keyIdRecord.findUnique({ where: { kid: descriptor.kid } });
    if (!existing) {
      await client.keyIdRecord.create({
        data: {
          kid: descriptor.kid,
          keyType: descriptor.keyType,
          publicKeyFingerprint: descriptor.publicKeyFingerprint,
          status: "trusted",
        },
      });
      return;
    }
    this.assertCompatible(existing, descriptor);
  }

  private assertCompatible(
    existing: { keyType: string; publicKeyFingerprint: string },
    descriptor: KeyDescriptor,
  ): void {
    if (
      existing.keyType !== descriptor.keyType ||
      existing.publicKeyFingerprint !== descriptor.publicKeyFingerprint
    ) {
      throw new AppError(
        "INTERNAL_ERROR",
        `Signing key ${descriptor.kid} is already registered with a different scope or public key`,
      );
    }
  }
}
