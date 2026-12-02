import jwt from "jsonwebtoken";
import { afterEach, beforeEach, describe, expect, it } from "@jest/globals";
import { ModuleDownloadTicketService } from "../../src/catalog/module-download-ticket.service";
import { AppError } from "../../src/common/errors";

const originalSecret = process.env.MODULE_DOWNLOAD_TICKET_SECRET;

beforeEach(() => {
  process.env.MODULE_DOWNLOAD_TICKET_SECRET = "t4-06-ticket-secret-at-least-32-bytes-long";
});

afterEach(() => {
  process.env.MODULE_DOWNLOAD_TICKET_SECRET = originalSecret;
});

describe("T4-06 download ticket", () => {
  it("issues a short-lived ticket bound to user, device, release and artifact hash", () => {
    const service = new ModuleDownloadTicketService();
    const issued = service.issue({
      userId: "usr_ticket",
      deviceId: "dev_ticket",
      moduleKey: "module.ai.translate",
      host: "cdr",
      version: "2.0.0",
      releaseId: "mrel_ticket",
      sha256: "a".repeat(64),
      sizeBytes: 123,
    });
    const claims = service.verify(issued.ticket);
    expect(claims.sub).toBe("usr_ticket");
    expect(claims.deviceId).toBe("dev_ticket");
    expect(claims.releaseId).toBe("mrel_ticket");
    expect(claims.sha256).toBe("a".repeat(64));
    expect(issued.expiresAt.getTime() - Date.now()).toBeLessThanOrEqual(120 * 1000);
  });

  it("rejects tampered and expired tickets", () => {
    const service = new ModuleDownloadTicketService();
    const issued = service.issue({
      userId: "usr_ticket",
      deviceId: "dev_ticket",
      moduleKey: "module.ai.translate",
      host: "cdr",
      version: "2.0.0",
      releaseId: "mrel_ticket",
      sha256: "b".repeat(64),
      sizeBytes: 123,
    });
    expect(() => service.verify(`${issued.ticket}x`)).toThrow(AppError);
    const expired = jwt.sign(
      {
        iss: "moyu-cloud",
        aud: "moyu-module-download",
        sub: "usr_ticket",
        deviceId: "dev_ticket",
        moduleKey: "module.ai.translate",
        host: "cdr",
        version: "2.0.0",
        releaseId: "mrel_ticket",
        sha256: "b".repeat(64),
        sizeBytes: 123,
      },
      process.env.MODULE_DOWNLOAD_TICKET_SECRET!,
      { algorithm: "HS256", expiresIn: -1, jwtid: "mdt_expired" },
    );
    expect(() => service.verify(expired)).toThrow(AppError);
  });
});
