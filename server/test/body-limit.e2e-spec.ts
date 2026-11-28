import type { AddressInfo } from "node:net";
import type { NestExpressApplication } from "@nestjs/platform-express";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { installRequestBodyLimits } from "../src/common/request-body-limits";

let app: NestExpressApplication;
let baseUrl = "";

async function post(apiPath: string, payload: string): Promise<Response> {
  return fetch(`${baseUrl}${apiPath}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: payload,
  });
}

describe("T4-07 request body limit isolation", () => {
  beforeAll(async () => {
    const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
    app = moduleRef.createNestApplication<NestExpressApplication>({ bodyParser: false });
    installRequestBodyLimits(app);
    app.useGlobalFilters(new CloudExceptionFilter());
    await app.init();
    await app.listen(0, "127.0.0.1");
    const address = app.getHttpServer().address() as AddressInfo;
    baseUrl = `http://127.0.0.1:${address.port}`;
  });

  afterAll(async () => {
    await app.close();
  });

  it("keeps the default 100KB limit for ordinary APIs", async () => {
    const body = JSON.stringify({ payload: "x".repeat(150 * 1024) });
    const response = await post("/releases/latest", body);
    expect(response.status).toBe(413);
    expect((await response.json()).error.code).toBe("PAYLOAD_TOO_LARGE");
  });

  it("allows the 8MB limit only on the Admin package release route", async () => {
    const oneMegabyte = JSON.stringify({ payload: "x".repeat(1024 * 1024) });
    // 没有 token 时，1MB 已经被 8MB 解析器接受，随后才由守卫返回 401；
    // 如果是全局 100KB，这里会是 413。
    const accepted = await post("/admin/package-releases", oneMegabyte);
    expect(accepted.status).toBe(401);

    const overEightMegabytes = JSON.stringify({ payload: "x".repeat(9 * 1024 * 1024) });
    const rejected = await post("/admin/package-releases", overEightMegabytes);
    expect(rejected.status).toBe(413);
  });
});
