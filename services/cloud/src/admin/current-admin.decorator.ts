import { createParamDecorator, ExecutionContext } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";

export const CurrentAdmin = createParamDecorator(
  (_data: unknown, context: ExecutionContext): AuthenticatedAdmin => {
    const request = context.switchToHttp().getRequest<AdminRequest>();
    if (!request.admin) throw new Error("CurrentAdmin used without AdminTokenGuard");
    return request.admin;
  },
);
