import { CanActivate, ExecutionContext, Injectable } from "@nestjs/common";
import type { AuthenticatedRequest } from "./access-token.guard";
import { AppError } from "./errors";

/**
 * T-WEB-01（D3 收紧）：设备注册与授权签发路由只允许插件会话。
 * 为什么：这些路由此前仅挂 AccessTokenGuard，任何非 admin 会话（含未来的 web 会话）
 * 都能写入设备行；虽然 ensure/activate 有设备签名兜底，但设备注册本身不该对网页开放。
 * 为什么不影响插件：合法插件调用全部使用 sessionType="plugin"，本守卫对其直接放行；
 * 不要求设备绑定，因为注册/激活发生在绑定之前。必须挂在 AccessTokenGuard 之后。
 */
@Injectable()
export class PluginSessionGuard implements CanActivate {
  canActivate(context: ExecutionContext): boolean {
    const request = context.switchToHttp().getRequest<AuthenticatedRequest>();
    const user = request.user;
    if (!user) throw new AppError("UNAUTHORIZED", "Authenticated user required");
    if (user.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin session required");
    }
    return true;
  }
}