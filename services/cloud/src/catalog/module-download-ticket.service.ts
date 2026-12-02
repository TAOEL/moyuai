import crypto from "node:crypto";
import { Injectable } from "@nestjs/common";
import jwt from "jsonwebtoken";
import { AppError } from "../common/errors";

export interface ModuleDownloadTicketClaims {
  iss: "moyu-cloud";
  aud: "moyu-module-download";
  sub: string;
  deviceId: string;
  moduleKey: string;
  host: string;
  version: string;
  releaseId: string;
  sha256: string;
  sizeBytes: number;
  iat: number;
  exp: number;
  jti: string;
}

const TICKET_TTL_SECONDS = 120;

// T4-06：下载票据只用于短时定位一次下载，不是永久下载地址；每次实际下载
// 仍必须重新校验用户/设备/权益/发布状态。secret 缺失时生产 fail-closed，
// 非生产仅生成进程内临时 secret，不能在服务器间共享。
@Injectable()
export class ModuleDownloadTicketService {
  private readonly secret: string;

  constructor() {
    const configured = process.env.MODULE_DOWNLOAD_TICKET_SECRET?.trim();
    if (configured) {
      if (configured.length < 32) throw new AppError("INTERNAL_ERROR", "MODULE_DOWNLOAD_TICKET_SECRET is too short");
      this.secret = configured;
    } else if ((process.env.NODE_ENV ?? "development") === "production") {
      throw new AppError("INTERNAL_ERROR", "MODULE_DOWNLOAD_TICKET_SECRET is required in production");
    } else {
      this.secret = crypto.randomBytes(32).toString("base64url");
    }
  }

  issue(input: {
    userId: string;
    deviceId: string;
    moduleKey: string;
    host: string;
    version: string;
    releaseId: string;
    sha256: string;
    sizeBytes: number;
  }): { ticket: string; expiresAt: Date } {
    const now = Date.now();
    const expiresAt = new Date(now + TICKET_TTL_SECONDS * 1000);
    const ticket = jwt.sign(
      {
        iss: "moyu-cloud",
        aud: "moyu-module-download",
        sub: input.userId,
        deviceId: input.deviceId,
        moduleKey: input.moduleKey,
        host: input.host,
        version: input.version,
        releaseId: input.releaseId,
        sha256: input.sha256,
        sizeBytes: input.sizeBytes,
      },
      this.secret,
      {
        algorithm: "HS256",
        expiresIn: TICKET_TTL_SECONDS,
        jwtid: `mdt_${crypto.randomBytes(10).toString("hex")}`,
      },
    );
    return { ticket, expiresAt };
  }

  verify(ticket: string): ModuleDownloadTicketClaims {
    try {
      const payload = jwt.verify(ticket, this.secret, {
        algorithms: ["HS256"],
        issuer: "moyu-cloud",
        audience: "moyu-module-download",
      });
      if (typeof payload === "string") throw new Error("ticket payload is not an object");
      const claims = payload as jwt.JwtPayload & Partial<ModuleDownloadTicketClaims>;
      if (
        claims.iss !== "moyu-cloud" ||
        claims.aud !== "moyu-module-download" ||
        typeof claims.sub !== "string" ||
        typeof claims.deviceId !== "string" ||
        typeof claims.moduleKey !== "string" ||
        typeof claims.host !== "string" ||
        typeof claims.version !== "string" ||
        typeof claims.releaseId !== "string" ||
        typeof claims.sha256 !== "string" ||
        !Number.isInteger(claims.sizeBytes) ||
        typeof claims.jti !== "string"
      ) {
        throw new Error("ticket claims are incomplete");
      }
      return claims as ModuleDownloadTicketClaims;
    } catch {
      throw new AppError("INVALID_ARGUMENT", "download ticket is invalid or expired");
    }
  }
}
