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
   * 为什么要开 CORS：CEP 面板跑在 file:// 下，登录等请求会先发 OPTIONS 预检，
   * 服务端不加白名单就会直接报 Failed to fetch（实测证据：panel-diag.log）。
   * 这里只用于本机 PoC，正式环境应收紧到具体来源。
   */
  app.enableCors({
    origin: (_origin: string, callback: (error: null, allow: boolean) => void) => callback(null, true),
    allowedHeaders: ["content-type", "authorization", "x-correlation-id", "idempotency-key", "accept"],
    methods: ["GET", "POST", "DELETE", "OPTIONS"],
    maxAge: 600,
  });
  app.enableShutdownHooks();
  await app.listen(config.port, config.host);
  new Logger("Bootstrap").log(`designstudio-cloud listening on ${config.host}:${config.port}`);
}

void bootstrap();
