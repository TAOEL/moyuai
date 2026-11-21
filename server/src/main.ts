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
  app.enableShutdownHooks();
  await app.listen(config.port, config.host);
  new Logger("Bootstrap").log(`designstudio-cloud listening on ${config.host}:${config.port}`);
}

void bootstrap();
