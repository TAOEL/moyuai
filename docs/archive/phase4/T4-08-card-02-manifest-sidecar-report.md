# T4-08 卡 2 补充：Package Manifest Sidecar 服务端交付与客户端集成（实施记录）

- 卡片：T4-08-02（补充任务，依据技术负责人 2026-11-29 下发的《T4-08 卡 2 补充任务》）
- 分支：`feat/t4-08-client-updater`
- 起点提交：`047712f`（卡 2 文档提交）
- 状态：**本补充任务已完成自检，停下等待技术负责人复核；未开始卡 3**
- 边界：未 push / merge / rebase / reset / clean / stash / cherry-pick；未部署；未改 T4-07 验收结论；未动原始工作区 `刀` 的任何未提交改动

---

## 1. 补卡原因（卡 2 遗留硬卡点）

卡 2 交付时记录了一个无法靠客户端解决的问题：**服务端没有任何 manifest 原文交付源**。

- 清单文件 `release-package-manifest.json` 被 NSIS 打进 `app.7z`，下载阶段读不到；
- `/releases/latest` 只返回签名 metadata，不返回清单原文；
- `clientRelease` 表只有 `packageManifestSha256` / `packageManifestKeyId`，没有清单原文字段。

结果就是：客户端要么放弃“安装前验证清单”，要么由调用方塞一份清单 JSON —— 后者等于让被验证的数据自己证明自己，签名绑定形同虚设。

技术负责人选择方案 B：**服务端把签名清单作为独立 sidecar 存储并公开只读交付，客户端按签名 Metadata 里的摘要自动拉取，调用方不再能注入清单**。

## 2. 一个必须先讲清的契约事实

`metadata.packageManifestSha256` 是 **规范清单文本的 SHA-256**（`MOYU-PACKAGE-MANIFEST-V1` 固定行格式），**不是 JSON 文件字节的 SHA-256**。

- 服务端：`packageManifestDigest(manifest)` = 解析 → 规范化 → 对规范文本取 SHA-256；
- 客户端：`PackageManifestCodec.Digest(manifest)` 与之逐字节一致（跨端 fixture 已验证）。

因此 sidecar 的“内容寻址”不能直接对落盘字节做 `sha256`，必须**解析后再重算规范摘要**。本卡按此实现，并在写入、读取两个方向都做重算复核。这是对任务书原文“写入前计算 SHA-256 必须与 `packageManifestSha256` 一致”的一句必要澄清，不是放宽要求。

## 3. 服务端改动

### 3.1 新增 `server/src/releases/release-manifest-store.ts`

- `RELEASE_MANIFEST_STORAGE` 注入令牌；`RELEASE_MANIFEST_PREFIX = "release-manifests/sha256"`；`RELEASE_MANIFEST_MAX_BYTES = 8MB`。
- `manifestSidecarKey(digest)` → `release-manifests/sha256/{digest}.json`，摘要必须 64 位小写 hex。
- `manifestSidecarDigest(bytes)`：拒绝空 / BOM / 超限 → 严格 UTF-8 → `parsePackageManifestJson` → 拒绝清单自引用（`release-package-manifest.json` 不得出现在 `files`）→ `packageManifestDigest`。
- `LocalDevReleaseManifestStore`（driver `local-dev`）：
  - `put`：先重算摘要并与声明摘要比对，不一致直接 `RELEASE_MANIFEST_DIGEST_MISMATCH`；写临时文件 + `fs.linkSync` 落位；`EEXIST` 时逐字节比较（相同 = 幂等成功，不同 = `RELEASE_MANIFEST_IMMUTABLE_CONFLICT`）；
  - `read`：校验大小预算、读取后重算摘要必须等于请求摘要（否则 `RELEASE_MANIFEST_HASH_MISMATCH`）、拒绝路径逃逸与非法键；
  - 复用 `RELEASE_LOCAL_STORAGE_ROOT`，与包制品同根但独立前缀。
- `createReleaseManifestStore()`：`prod` / `NODE_ENV=production` 拒绝 `local-dev`；未知 driver fail-closed。

### 3.2 `package-release.service.ts`

- 注入 manifest store；新增 `manifest(digest)`：按 `packageManifestSha256 = digest AND status = "published"` 查表，查不到 → `RELEASE_NOT_FOUND`；存储缺失或摘要被改动一律转 404（fail-closed，**不降级成“没有清单”**）。
- `publishInternal`：把原始 `input.packageManifestJson` 的 UTF-8 字节写入 sidecar → 读回逐字节比对（`RELEASE_MANIFEST_UNSTABLE`），任何失败即整次发布失败、不产生记录。顺序刻意放在 **DB 事务之前**：否则会出现“记录已 published、客户端却拿不到清单”的半成品发布。
- 版本/序号冲突检查被移到 sidecar 写入之前，避免为注定失败的发布写孤儿 sidecar。
- 审计 metadata 增加 `manifestStorageKey`；`adminView.package` 增加 `manifestPath`。

### 3.3 公开接口 `GET /releases/manifests/:sha256`

- 声明在 `@Get(":version")` 之前，避免被版本路由吞掉；
- 无 guard（与 `/releases/latest`、artifact 下载同等级，公开只读）；
- 响应头：`Content-Type: application/json; charset=utf-8`、`Content-Length`、`ETag: "manifest-<digest>"`、`X-Moyu-Manifest-Sha256`、**`Cache-Control: no-store`**；
- 原样返回存储字节，不做 JSON 解析后重新序列化。

### 3.4 DTO / Module

- `ReleaseManifestParamsDto`：`sha256` 必须匹配 `^[a-f0-9]{64}$`（大写、非 hex 直接 400，不打到存储层）。
- `release.module.ts` 新增 `RELEASE_MANIFEST_STORAGE` provider（`useFactory: createReleaseManifestStore`）。

## 4. 客户端改动

### 4.1 新增 `clients/cdr/src/Cloud/Releases/ReleaseManifestSource.cs`

- `IReleaseManifestSource.FetchManifest(string digest)`：返回服务端原样交付字节。
- `HttpReleaseManifestSource`：
  - `https` 强制，明文 HTTP 仅 `allowInsecureLocalhost` 且 `127.0.0.1` / `localhost`；
  - `AllowAutoRedirect = false`，不带任何 Token；
  - 请求前校验摘要格式（64 位小写 hex），不合规直接 `RELEASE_MANIFEST_DIGEST_INVALID`；
  - 先看 `Content-Length` 再边读边计（`MaxManifestBytes = 8MB`，与服务端预算一致），防超大响应打满内存；
  - 404 → `RELEASE_MANIFEST_NOT_FOUND`，其他状态码 / 传输失败各自有独立错误码。

### 4.2 `ReleasePackageAcquisitionService` 改造

- 构造函数新增 `IReleaseManifestSource`；`Acquire` **删除了 `manifestJson` 参数**（编译期就不允许调用方注入清单）。
- 执行顺序：keyring 根验签 → `FetchManifestJson`（按 `metadata.PackageManifestSha256` 拉取、严格 UTF-8 解码）→ 下载到 `.partial` → 完整性/Authenticode 校验。
- 清单在下载**之前**取：拿不到就不花带宽，也不会留下任何 exe。
- 摘要缺失 → `RELEASE_MANIFEST_REQUIRED`；空响应 → `RELEASE_MANIFEST_EMPTY`；非法 UTF-8 → `RELEASE_MANIFEST_ENCODING_INVALID`；源错误统一包装成 `ReleaseContractException`（错误码原样保留），调用方只需处理一类错误。
- 失败/取消路径仍然删除目标 exe。

### 4.3 新增 `ReleaseAcquisitionComposition.cs`

把“真实 HTTP 源 + 真实下载器 + 真实 WinVerifyTrust”固化成唯一组装入口 `CreateHttpAcquisition(...)`，根信任默认取 `ReleaseRootTrust.LoadDefault()`（随包 `release-root-keys.json`，当前空 = 全拒）。卡 3 接线时不允许绕开它手写清单或假下载器。

> 说明：客户端目前**没有任何生产组合根**引用这套服务（卡 1/卡 2 只在测试中使用），生产接线是卡 3 的范围。

## 5. 测试证据

### 5.1 服务端单测（新增）

`server/test/unit/release-manifest-store.spec.ts`（5 条）：

1. 原始签名字节按摘要键存储、读回逐字节一致；
2. 同摘要同字节幂等；同摘要不同字节拒绝覆盖；
3. 写入字节与声明摘要不一致时拒绝；非法键拒绝；
4. 磁盘内容被篡改或文件缺失时读取拒绝；
5. 生产模式 / 未知 driver fail-closed。

### 5.2 服务端 E2E（扩展 + 新增）

`server/test/release-public.e2e-spec.ts` 新增 4 条：

- 公开按摘要取回**逐字节等于发布时提交的签名 JSON**，校验 `Content-Type` / `Cache-Control: no-store` / `ETag` / `X-Moyu-Manifest-Sha256`，且**不带任何鉴权**；
- 撤回（文件仍在磁盘）、草稿、未知摘要一律 404；非 64 位 hex / 大写 hex 一律 400；
- 磁盘 sidecar 被改动后立即 404，恢复后可读（fail-closed）；
- sidecar 无法落稳（同摘要已存在冲突内容）时整次发布 400、**不产生任何记录**、公开读取 404。

`server/test/release-sidecar-client.e2e-spec.ts`（新增，跨端）：

- 真实启动 Nest + 真实 Postgres + 临时存储根，走 admin 登录 / step-up / 发布 trial 包；
- 由 `clients/cdr/tests/Integration/Moyu.Cdr.ReleaseIntegration`（新增 C# 探针，引用生产 `Moyu.Cdr.Cloud`）用**生产同一套客户端类型**跑完整链路：keyring 根验签 → `latest` → 元数据验签 → 按摘要拉 sidecar → 下载 → 大小/SHA/清单签名与绑定/Authenticode；
- 正向：拿到的文件字节与发布一致、版本/摘要/清单文件数匹配；
- 负向：删除已发布 sidecar → 客户端 `RELEASE_MANIFEST_NOT_FOUND`，下载目录**不残留 exe**；
- 探针只允许用参数指定根信任文件，不允许自带公钥绕过根信任。

> 为什么不是 stable：stable 需要真实 Authenticode 有效签名与白名单指纹，属于卡 6 全量回归/真实签名材料的范围；本卡跨端链路用 trial 渠道的 `AllowUnsignedForTrialTestBuild` 策略跑通，未放宽 stable 判据。C# 侧“真实签名 PE 通过 WinVerifyTrust”已有既有用例（`dotnet.exe`）。

### 5.3 客户端单测（新增/更新）

- `ReleaseIntegrityVerifierTests` 新增 5 条：按签名摘要拉取清单（断言传给源的摘要 = metadata 值）、sidecar 不可用时**不开始下载也不留 exe**、摘要不匹配拒绝、sidecar 返回坏签名清单拒绝、Metadata 缺摘要时根本不请求源；
- 原 4 条编排层用例同步改为新的构造/签名（不再传 `manifestJson`）；
- `ReleaseManifestSourceTests`（新增 3 条）：非 HTTPS 拒绝（localhost 需显式开关）、非法摘要请求前即拒绝、大小预算与服务端一致。

### 5.4 回归结果

| 项目 | 命令 | 结果 |
| --- | --- | --- |
| 服务端构建 | `npm run build`（server） | 通过 |
| Prisma 校验 | `npx prisma validate`（带测试库 URL） | `The schema at prisma\schema.prisma is valid` |
| 服务端单测 | `npm test`（server） | **23 suites / 131 tests 全通过** |
| 服务端 E2E | `npm run test:e2e`（server） | **16 suites / 153 tests 全通过** |
| C# 构建 | `dotnet build clients\cdr\Moyu.Cdr.sln -c Release` | **0 warning / 0 error** |
| C# 单测 | `dotnet test ...\Moyu.Cdr.Tests.csproj -c Release` | **434 passed / 0 failed / 0 skipped** |
| 既有契约漂移 | `contracts\validate-cdr-cloud.mjs` | 仍为 **18 vs 17**（未改预期） |
| 既有契约漂移 | `contracts\validate-platform-matrix.mjs` | 仍为 **34 vs 36**（未改预期） |

其余 phase4 契约脚本、user-web/admin-web 测试与构建未在本卡重跑（本卡未触碰相关代码），留卡 6 全量回归。

## 6. 本地环境处置（重要，避免误判为“污染仓库”）

新建的 worktree `刀-t4-08` 没有 `node_modules`，也没有测试签名密钥文件。为了让服务端测试真实跑起来，只做了两件**不在版本库里**的事：

1. `server/node_modules` 建成指向原工作区 `刀\server\node_modules` 的**目录联接**（Junction）：未联网、未安装任何包，`package.json` / `package-lock.json` 与 HEAD 完全一致（忽略换行符比对为 `True`）。
2. 把原工作区的 `server/test/.keys/test-signing-keys.json`（**仅测试环境、仅本地**）复制到本 worktree，使 e2e 启动时的测试签名密钥与本地 `moyu_test` 库里已注册的指纹一致。

两者都被 `.gitignore` 覆盖，不会进入提交。原始工作区未做任何写操作。

## 7. 未验证项与残余风险

1. **sidecar 与包制品不是原子关系**：包制品在发布前已落盘（既有流程），sidecar 在 DB 事务前落盘。若两者之间进程崩溃，只留下内容寻址的孤儿 sidecar（无 published 记录 → 不可公开读取），不会产生“可读但不可信”的清单。
2. **撤回后的 CDN 缓存失效未证明**：接口已用 `Cache-Control: no-store`，但生产 CDN/对象存储的失效能力本轮无法验证；若将来前面加了缓存层，撤回语义需要重新证明。
3. **生产存储未配置**：`RELEASE_MANIFEST_STORAGE` 与包制品一样只有 `local-dev`，生产 driver 仍 fail-closed；对象存储/CDN 供应商仍未定。
4. **卡 3 未接线**：`ReleaseAcquisitionComposition.CreateHttpAcquisition` 目前无生产调用方，`release-root-keys.json` 仍为空（全拒）；这是卡 3 的范围，不是本卡缺陷。
5. **stable 真实签名包的跨端链路未在本卡跑**：本卡用 trial 未签名策略跑通链路，stable 的 Authenticode 白名单判据未放宽。
6. **既有契约漂移仍在**：`contract:cdr-cloud`、`contract:platform-matrix` 两项基线失败按任务书要求保留，未改预期值。

## 8. 回滚方式

- 代码：`git revert` 本卡对应提交（服务端 3 个文件 + 客户端 3 个文件 + 测试与探针），或整支回退到 `047712f`。
- 数据：无需 migration；`clientRelease` 表无结构变化；sidecar 是新增目录 `release-manifests/`，删掉不影响已发布记录（只会让清单接口 404）。
- 接口：新增路由独立于既有路由，回滚后 `/releases/latest`、`/releases/:version`、artifact 下载行为不变。

## 9. 文档同步

- 新增本文件 `docs/archive/phase4/T4-08-card-02-manifest-sidecar-report.md`；
- `docs/archive/phase4/T4-08-boundary-baseline.md` 升为 **v2**：D0/D9 标记已锁定，新增 D11（sidecar 决策）；
- `docs/archive/phase4/T4-08-task-cards.md`：卡 2 下补“补充子任务”与真实历史，保留卡 1/卡 2 原始口径。

两份文档原本只存在于原始工作区 `刀` 且未跟踪；为不触碰该工作区，本卡把更新后的版本随分支提交。
