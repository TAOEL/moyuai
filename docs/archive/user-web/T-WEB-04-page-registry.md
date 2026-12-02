# T-WEB-04 页面注册清单与同步 验收记录

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：docs/15 §9/§13 T-WEB-04（D5 落地：登录/注册入注册清单但默认不进导航、noindex）
- 状态：✅ 全部 AC 通过，待用户确认

## 一、交付内容

| 文件 | 作用 |
| --- | --- |
| `user-web/src/page-registry.ts` | 4 个已实现页面（home/login/register/account）的唯一事实源：pageKey、route、区域、inNav、noindex |
| `user-web/scripts/export-page-registry.mjs` | 导出 `contracts/page-registry.v1.json`（Node 22 类型剥离直接 import .ts，无额外依赖） |
| `contracts/page-registry.v1.json` | 代码侧清单产物（4 页），同步 CLI 的唯一输入 |
| `server/scripts/sync-page-registry.ts` | 同步 CLI：只写 `registrationStatus`/`registrySyncedAt`；清单有库无→报错 exit 1；库 registered 清单无→回置 unverified+null；差异写入保幂等 |
| `server/src/catalog/page-config-seed.ts` | 追加 `pc_public_login`/`pc_public_register`（draft、enabled=false、navKey=null、blocks=[]、sortOrder 60/70） |
| `user-web/package.json` / `server/package.json` | `export:registry` / `sync:page-registry` 脚本入口 |
| `admin-web/vite.config.ts` | `ADMIN_API_TARGET` 环境变量覆盖代理目标（默认 3000 不变），供验证实例复核 |

边界遵守：同步不碰 `enabled`/`accessPolicy`/`navKey`/区块；Admin 无写入口（界面仅"查看"）；不新建路由、不做导航消费（T-WEB-05）。

## 二、AC 实测

| AC | 结果 | 证据 |
| --- | --- | --- |
| AC-04-01 清单 4 页同步后 registered | ✅ | moyu_test 首跑 registered=4；moyu_local 同 |
| AC-04-02 清单外页面保持 unverified | ✅（口径漂移见下） | 12 行中 8 行 unverified，enabled/accessPolicy 未变 |
| AC-04-03 重复同步幂等 | ✅ | 二跑 registered=0/kept=4；两次行快照哈希一致（artifacts/t-web-04-test-rows-1/2.json） |
| AC-04-04 运营字段不被同步改写 | ✅ | 行快照比对 enabled/accessPolicy/navKey 全等 |
| AC-04-05 Admin 只读界面显示注册状态 | ✅ | 内置浏览器真实登录复核：4 页"已注册"、8 页"未核实"，login/register 导航 0 位置、运营启用=停用（draft 种子语义），仅"查看"无写入口；截图 artifacts/t-web-04-admin-page-config.png |
| AC-04-06 既有测试不回归 | ✅ | server 单测 30/30、e2e 88/88；user-web vitest 14/14 |

**口径漂移（以工作区为准）**：docs/15 AC-04-02 写"其余 6 页仍 unverified"，实际种子 10 页 + 追加 2 页 = 12 行、清单外 8 页。按实际代码执行与验收，不擅改 docs/15；建议归入 T-WEB-06 文档同步修正。

## 三、验证命令（可复跑）

```powershell
# 导出清单
cd user-web; npm run export:registry
# 同步（目标库由 DATABASE_URL 决定；对 moyu_test 需先注入测试密钥环境变量，见下）
cd server; npm run sync:page-registry
# 回归
cd server; npm test; npm run test:e2e
cd user-web; npm test
```

Admin 界面复核链路（测试库临时 admin，凭据在 gitignore 的 artifacts/t-web-04-admin-bootstrap.json，不回显）：
1. 3002 `/auth/register` 建临时用户 → 置 `emailVerifiedAt`（bootstrap 门禁要求）；
2. **注入测试密钥对**（`test/.keys/test-signing-keys.json` → LICENSE_JWT_PRIVATE_KEY/PUBLIC_KEY 环境变量）后跑 `admin-bootstrap token/consume`——否则 KeyIdRegistry 拒启动（与 T-WEB-03 ③ 同源）；
3. `node scripts/dev-totp.mjs <凭据文件>` 出 6 位码；admin-web `ADMIN_API_TARGET=http://127.0.0.1:3002 npm run dev`；
4. 内置浏览器登录（email+password+totp）→ `/admin-next/page-config` 截图。

## 四、环境观察项（沉淀）

- Vite dev 默认只绑 localhost（含 IPv6），内置浏览器用 `127.0.0.1:5173` 会连接被拒，须用 `localhost:5173`；Vite dev 产物在内置浏览器 hydration 正常（再次佐证 T-WEB-03 ① 为 Next Turbopack 特有）。
- 任何起全 AppModule 的 CLI（含 admin-bootstrap）对 moyu_test 都必须注入测试密钥对；已在本卡验证命令中注明。
- 验证进程保留：3001（user-web 生产）、3002（临时 API）、5173（admin-web dev，代理 3002），供用户体验；常驻 3000 未动。

## 五、提交

- `feat(web): T-WEB-04 页面注册清单与同步 CLI`（清单/导出/同步/种子/脚本入口）
- `chore(admin-web): vite 代理目标支持环境变量覆盖`
- `docs: T-WEB-04 验收记录`