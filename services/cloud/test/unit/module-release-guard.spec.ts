import { AppError } from "../../src/common/errors";
import { ModuleCatalogService } from "../../src/catalog/module-catalog.service";

/*
 * P0 临时封锁回归：/modules/release 的拒绝策略必须 fail-closed。
 * 为什么所有拒绝都断言同一个 404：未授权、错误设备、模块不存在、撤回都不能
 * 通过状态码或文案差异泄露模块是否存在。
 */
function releaseFixture(overrides: Record<string, unknown> = {}) {
  return {
    id: "mrel_test",
    moduleKey: "mod_alpha",
    host: "cdr",
    channel: "stable",
    version: "1.0.0",
    minHostVersion: "1.0.0",
    minBridgeVersion: "1.0.0",
    sha256: "a".repeat(64),
    sizeBytes: 1024,
    downloadUrl: "https://downloads.example.test/mod-alpha.zip",
    signature: "A".repeat(80),
    signatureKeyId: "module-key-test",
    notes: null,
    status: "published",
    publishedAt: new Date("2026-11-26T00:00:00.000Z"),
    createdAt: new Date("2026-11-26T00:00:00.000Z"),
    updatedAt: new Date("2026-11-26T00:00:00.000Z"),
    ...overrides,
  };
}

function moduleFixture(overrides: Record<string, unknown> = {}) {
  return {
    key: "mod_alpha",
    name: "Alpha",
    host: "cdr",
    status: "active",
    free: false,
    commandsJson: [],
    description: "",
    sortOrder: 1,
    ...overrides,
  };
}

function entitledModule(overrides: Record<string, unknown> = {}) {
  return {
    key: "mod_alpha",
    name: "Alpha",
    host: "cdr",
    description: "",
    free: false,
    commands: [],
    state: "subscribed",
    source: "subscription",
    validTo: null,
    canExecute: true,
    ...overrides,
  };
}

function createService(input: {
  device?: { userId: string; status: string } | null;
  module?: Record<string, unknown> | null;
  release?: Record<string, unknown> | null;
  modules?: Array<Record<string, unknown>>;
}) {
  const calls = { device: 0, entitlement: 0, module: 0, release: 0 };
  const prisma = {
    device: {
      findUnique: async () => {
        calls.device += 1;
        return input.device === undefined
          ? { userId: "usr_test", status: "active" }
          : input.device;
      },
    },
    module: {
      findUnique: async () => {
        calls.module += 1;
        return input.module === undefined ? moduleFixture() : input.module;
      },
    },
    moduleRelease: {
      findFirst: async () => {
        calls.release += 1;
        return input.release === undefined ? releaseFixture() : input.release;
      },
    },
  };
  const entitlements = {
    effectiveForUser: async () => {
      calls.entitlement += 1;
      return {
        entitlements: [],
        modules: input.modules === undefined ? [entitledModule()] : input.modules,
        activeModuleKeys: ["mod_alpha"],
      };
    },
  };
  const audit = { recordAdminSensitive: async () => undefined };
  return {
    calls,
    service: new ModuleCatalogService(prisma as never, entitlements as never, audit as never),
  };
}

async function expectNotFound(operation: Promise<unknown>) {
  try {
    await operation;
    throw new Error("expected LICENSE_NOT_FOUND");
  } catch (error) {
    expect(error).toBeInstanceOf(AppError);
    expect((error as AppError).code).toBe("LICENSE_NOT_FOUND");
    expect((error as AppError).statusCode).toBe(404);
  }
}

describe("P0 /modules/release temporary lockdown", () => {
  it("returns metadata only when device and module entitlement are both valid", async () => {
    const { service, calls } = createService({});
    const result = await service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test");
    expect(result.moduleKey).toBe("mod_alpha");
    expect(result.version).toBe("1.0.0");
    expect(result.signatureKeyId).toBe("module-key-test");
    expect(result.manifest).toBeNull();
    expect(calls.module).toBe(1);
    expect(calls.release).toBe(1);
  });

  it("rejects a device owned by another user without reading entitlements or releases", async () => {
    const { service, calls } = createService({
      device: { userId: "usr_other", status: "active" },
    });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_other"));
    expect(calls.entitlement).toBe(0);
    expect(calls.module).toBe(0);
    expect(calls.release).toBe(0);
  });

  it("rejects a revoked device", async () => {
    const { service, calls } = createService({
      device: { userId: "usr_test", status: "revoked" },
    });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_revoked"));
    expect(calls.entitlement).toBe(0);
    expect(calls.release).toBe(0);
  });

  it("rejects a valid user without the module entitlement and does not touch release data", async () => {
    const { service, calls } = createService({
      modules: [entitledModule({ canExecute: false, state: "locked", source: "none" })],
    });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
    expect(calls.module).toBe(0);
    expect(calls.release).toBe(0);
  });

  it("rejects a free module when the effective entitlement is locked", async () => {
    const { service } = createService({
      module: moduleFixture({ free: true }),
      modules: [entitledModule({ free: true, canExecute: false, state: "locked" })],
    });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
  });

  it("returns the same not-found response for a missing module", async () => {
    const { service } = createService({ module: null });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
  });

  it("returns the same not-found response for a withdrawn or inactive module", async () => {
    const { service } = createService({ module: moduleFixture({ status: "inactive" }) });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
  });

  it("returns the same not-found response when no published release exists", async () => {
    const { service } = createService({ release: null });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
  });

  it("rejects a malformed module key without querying module or release data", async () => {
    const { service, calls } = createService({});
    await expectNotFound(service.latestRelease("../../etc/passwd", "cdr", "usr_test", "dev_test"));
    expect(calls.module).toBe(0);
    expect(calls.release).toBe(0);
  });

  it("rejects a module request for a different host", async () => {
    const { service } = createService({
      module: moduleFixture({ host: "cep" }),
      modules: [entitledModule({ host: "cdr" })],
    });
    await expectNotFound(service.latestRelease("mod_alpha", "cdr", "usr_test", "dev_test"));
  });
});
