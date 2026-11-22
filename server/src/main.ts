import { NestFactory } from "@nestjs/core";
import { ValidationPipe, Logger } from "@nestjs/common";
import { AppModule } from "./app.module";
import { CloudExceptionFilter } from "./common/cloud-exception.filter";
import { config, loadEnv } from "./config";

async function bootstrap(): Promise<void> {
  loadEnv();
  const app = await NestFactory.create(AppModule, { bodyParser: true });
  app.useGlobalPipes(
    new ValidationPipe({
      whitelist: true,
      transform: true,
      forbidUnknownValues: false,
      validationError: { target: false, value: false },
    }),
  );
  app.useGlobalFilters(new CloudExceptionFilter());
  /*
   * 为什么要开 CORS：CEP 面板跑在 file:// 下，登录等请求会先发 OPTIONS 预检。
   * 但"全放行"等于任何网页都能打本机服务端，正式形态必须收敛：
   * - origin 为空：curl / 服务端到服务端，没有浏览器同源概念，放行；
   * - origin = "null"：CEP 面板的 file:// 页面（CEP 不发送具体 origin），只放行这一类本地面板；
   * - http(s) 且 host 是 127.0.0.1 / localhost：本机调试页与 Admin 本地页；
   * 其他外部域名一律拒绝。
   */
  const isAllowedOrigin = (origin?: string): boolean => {
    if (!origin) return true;
    if (origin === "null") return true;
    try {
      const url = new URL(origin);
      return (
        (url.protocol === "http:" || url.protocol === "https:") &&
        (url.hostname === "127.0.0.1" || url.hostname === "localhost")
      );
    } catch {
      return false;
    }
  };
  app.enableCors({
    origin: (origin: string | undefined, callback: (error: null, allow: boolean) => void) =>
      callback(null, isAllowedOrigin(origin)),
    allowedHeaders: ["content-type", "authorization", "x-correlation-id", "idempotency-key", "accept"],
    methods: ["GET", "POST", "DELETE", "OPTIONS"],
    maxAge: 600,
  });
  app.enableShutdownHooks();
  await app.listen(config.port, config.host);
  new Logger("Bootstrap").log(`designstudio-cloud listening on ${config.host}:${config.port}`);
}

void bootstrap();
