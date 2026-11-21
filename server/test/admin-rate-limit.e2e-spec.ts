import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PrismaService } from "../src/prisma/prisma.service";

process.env.RATE_LIMIT_DISABLED = "false";

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;

async function login(password: string) {
  const response = await fetch(`${baseUrl}/admin/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email: "rate-limit-probe@example.com", password, totp: "000000" }),
  });
  return response.status;
}

beforeAll(async () => {
  // Loaded after RATE_LIMIT_DISABLED=false so config.ts sees the value.
  // eslint-disable-next-line @typescript-eslint/no-var-requires
  const { AppModule } = require("../src/app.module");
  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  app = moduleRef.createNestApplication();
  app.useGlobalPipes(new ValidationPipe({ whitelist: true, transform: true }));
  app.useGlobalFilters(new CloudExceptionFilter());
  await app.init();
  await app.listen(0);
  const address = app.getHttpServer().address() as AddressInfo;
  baseUrl = `http://127.0.0.1:${address.port}`;
  prisma = app.get(PrismaService);
  await prisma.$executeRawUnsafe('TRUNCATE TABLE "RateLimitBucket" CASCADE');
});

afterAll(async () => {
  await app.close();
});

describe("C2 admin login rate limiting", () => {
  it("returns 401 for five attempts and 429 on the sixth attempt", async () => {
    const statuses: number[] = [];
    for (let attempt = 0; attempt < 6; attempt += 1) {
      statuses.push(await login("Example-Password-123"));
    }
    expect(statuses.slice(0, 5)).toEqual([401, 401, 401, 401, 401]);
    expect(statuses[5]).toBe(429);
  });
});
