import {
  ArgumentsHost,
  Catch,
  HttpException,
  HttpStatus,
  Logger,
} from "@nestjs/common";
import type { ExceptionFilter } from "@nestjs/common";
import type { Request, Response } from "express";
import { AppError } from "./errors";

@Catch()
export class CloudExceptionFilter implements ExceptionFilter {
  private readonly logger = new Logger(CloudExceptionFilter.name);

  catch(exception: unknown, host: ArgumentsHost): void {
    const context = host.switchToHttp();
    const response = context.getResponse<Response>();
    const request = context.getRequest<Request & { correlationId?: string }>();
    const correlationId = request.correlationId ?? "corr-generated";

    let status = HttpStatus.INTERNAL_SERVER_ERROR;
    let code = "INTERNAL_ERROR";
    let message = "Internal error";
    let retryable = true;
    let details: Record<string, unknown> | undefined;

    if (exception instanceof AppError) {
      status = exception.statusCode;
      code = exception.code;
      message = exception.message;
      retryable = exception.retryable;
      details = exception.details;
    } else if (exception instanceof HttpException) {
      status = exception.getStatus();
      const payload = exception.getResponse();
      message =
        typeof payload === "string"
          ? payload
          : typeof payload === "object" && payload !== null && "message" in payload
            ? String((payload as { message: unknown }).message)
            : exception.message;
      code = "INVALID_ARGUMENT";
      retryable = false;
    } else if (exception instanceof Error) {
      message = "Internal error";
    }

    if (status >= 500) {
      this.logger.error(
        `${request.method} ${request.url} ${code} ${correlationId}`,
        exception instanceof Error ? exception.stack : String(exception),
      );
    }

    response.status(status).json({
      error: {
        code,
        category: status === 400 || status === 429 ? "protocol" : "cloud",
        message: message.slice(0, 200),
        retryable,
        details,
        correlationId,
      },
    });
  }
}
