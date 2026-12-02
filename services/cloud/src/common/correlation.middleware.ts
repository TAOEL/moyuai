import { Injectable, NestMiddleware } from "@nestjs/common";
import { randomUUID } from "node:crypto";
import type { NextFunction, Request, Response } from "express";

@Injectable()
export class CorrelationMiddleware implements NestMiddleware {
  use(req: Request & { correlationId?: string }, res: Response, next: NextFunction): void {
    const incoming = req.header("x-correlation-id");
    const correlationId =
      incoming && incoming.length >= 8 && incoming.length <= 80 ? incoming : `corr-${randomUUID()}`;
    req.correlationId = correlationId;
    res.setHeader("X-Correlation-Id", correlationId);
    next();
  }
}
