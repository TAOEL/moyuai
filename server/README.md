# DESIGN STUDIO Cloud API

NestJS 11 + Prisma 6 + PostgreSQL 的 P0 账号、设备、License 服务端。

## 本地启动

```powershell
cd server
Copy-Item .env.example .env
npm install
npx prisma migrate deploy
npm run prisma:seed
npm run build
npm start
```

健康检查：`GET http://127.0.0.1:3000/health`

## 测试

```powershell
npm test
npm run test:e2e
```

e2e 使用 `designstudio_test` 独立库，见 `test/setup-env.ts`。

## 文档

- 实现说明：`../docs/m3/M3_B_SERVER_IMPLEMENTATION.md`
- 迁移说明：`../docs/m3/M3_B_MIGRATION.md`
- 契约基线：`../docs/m3/M3_A_PLATFORM_CONTRACT.md`
- 证据：`../docs/m3/evidence/m3b-server-implementation-20261120.txt`

## 环境变量

见 `.env.example`。生产必须提供 `LICENSE_JWT_PRIVATE_KEY` / `LICENSE_JWT_PUBLIC_KEY`，并接真实邮件 Provider、Redis/网关限流。
