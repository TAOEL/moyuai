import { Module } from "@nestjs/common";
import { ReleasePublicController } from "./release.controller";
import { PackageReleaseService } from "./package-release.service";
import {
  RELEASE_ARTIFACT_STORAGE,
  createReleaseArtifactStorage,
} from "./release-artifact-store";
import {
  RELEASE_MANIFEST_STORAGE,
  createReleaseManifestStore,
} from "./release-manifest-store";
import { AuthenticodePolicy } from "./release-authenticode";
import { RELEASE_AUTHENTICODE_POLICY } from "./package-release.service";
import { ReleaseTrustService } from "./release-trust.service";

@Module({
  controllers: [ReleasePublicController],
  providers: [
    ReleaseTrustService,
    PackageReleaseService,
    {
      provide: RELEASE_ARTIFACT_STORAGE,
      useFactory: createReleaseArtifactStorage,
    },
    {
      provide: RELEASE_MANIFEST_STORAGE,
      useFactory: createReleaseManifestStore,
    },
    {
      provide: RELEASE_AUTHENTICODE_POLICY,
      useFactory: () => AuthenticodePolicy.fromEnvironment(),
    },
  ],
  exports: [PackageReleaseService, ReleaseTrustService],
})
export class ReleaseModule {}
