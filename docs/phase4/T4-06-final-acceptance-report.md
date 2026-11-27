# T4-06 最终验收报告：模块真实签名与验签

- 日期：2026-11-27
- 实施依据：`docs/phase4/T4-06-architecture-review.md`（2026-11-27 最终批准版）
- 结论：**阶段 0～6 已完成，单测与构建门禁全绿，可提交技术负责人验收；生产签名仍禁用，不批准 T4-07。**

## 1. 阶段与提交

| 阶段 | 内容 | 提交 |
| --- | --- | --- |
| 0 | 基础设施核实、共享测试向量、报告审批状态 | `eda60ce` |
| 1 | Manifest/keyring canonicalizer、跨语言验签 | `abd908d` |
| 2 | 服务端发布验签、制品 hash/大小复算 | `e0f0cd0` |
| 3 | 发布元信息、keyring、下载票据与二次鉴权 | `49b12b8` |
| 4 | CDR 下载/验签/受控安装/加载门禁 | `0f36dbe` |
| 5 | 离线新鲜度、时钟回拨、吊销、缓存门禁 | `5672d19` |
| 6 | 全量回归与最终验收 | 本报告随最终提交 |

分支：`feat/user-web-base`；未 push、未 merge/rebase/reset/clean/stash；3 个未跟踪 T4-05 报告原样保留。

## 2. 强制安全门禁核对

| 门禁 | 状态 | 证据 |
| --- | --- | --- |
| 生产私钥不进 Git/DB/宝塔/业务服务器/客户端/普通 env | 通过 | 仓库只有公钥 fixture；私钥仅测试运行时生成，未落盘 |
| D-04/D-05 未确认前不生成生产密钥 | 通过 | 未生成、未启用；部署 env 未接入 |
| 开发/测试仅临时密钥或 CI Secret | 通过 | 测试每次生成临时 RSA 密钥 |
| Node/C# 共享固定向量，逐字节 canonical，双向验签 | 通过 | `tests/fixtures/module-signature-v1.json`；Manifest 368 bytes、keyring 812 bytes |
| SIG-26～SIG-28 时钟回拨/缓存异常 | 通过 | C# 缓存测试：回拨 10 分钟、损坏缓存、7/30 天边界 |
| SIG-29～SIG-30 权益防枚举/下载二次鉴权 | 通过 | 服务端 P0 测试、票据测试、下载重校验测试 |
| 下载票据不退化为匿名永久地址 | 通过 | HS256 120 秒票据，绑定 user/device/module/host/version/release/hash/size；下载再校验 |
| 可变目录模块必须过安装前验证门禁 | 通过 | `ModuleLoadGate.VerifyInstalledAssemblyFromCache`；`AddonEntry` 不再绕过 |
| CDR COM/VGCore 宿主线程约束 | 未触发 | 本阶段未启动 CorelDRAW；沿用既有宿主线程模型 |
| 不假设 `Assembly.LoadFrom` 可卸载 | 通过 | 运行中模块切换返回 `MODULE_INSTALL_REQUIRES_HOST_RESTART`，安排宿主重启 |

## 3. 全量验证结果

```powershell
npm --prefix server run build
npm --prefix server test -- --runInBand
node contracts\validate-cloud.mjs
node contracts\validate-admin-api.mjs
dotnet build clients\cdr\Moyu.Cdr.sln -v:minimal
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -v:minimal
```

- 服务端构建：通过。
- 服务端单测：13 套件 / 67 用例全部通过。
- `cloud.v1` 契约：37 operations、34 paths、62 schemas 通过。
- `admin-api.v1` 契约：51 paths、58 operations、54 protected 通过。
- CDR 解决方案构建：0 警告 / 0 错误。
- C# 单测：330 / 330 通过。
- 未执行真实 PostgreSQL 迁移、真实 HTTPS 下载、真实 CorelDRAW 宿主验证；均无生产/桌面主窗口操作。

## 4. 数据库、API 契约与历史数据

- Prisma schema 与迁移文件已提交，**未执行任何数据库迁移**，未连接生产库。
- API 契约已更新：`/modules/keyring` 公共、`/modules/catalog` 与 `/modules/release` 需 bearer+device、`/modules/download/{ticket}` 二次鉴权；发布请求改为 `artifactRef + manifestJson`。
- 历史 `ModuleRelease` 行默认 `legacy-unverified`，不会被 catalog/release 返回；无历史数据改写。
- 已知未迁移：既有 Admin E2E 仍用旧发布请求字段，不在默认单测集内，需在 E2E 专项中迁移。

## 5. 生产密钥与基础设施状态

- **未生成任何生产根密钥/发布密钥，未启用生产签名。**
- D-04 生产私钥托管设施、D-05 制品存储供应商仍未确认。
- 生产所需 env 尚未接入部署：`MODULE_KEYRING_PATH`、`MODULE_ROOT_KEYS_PATH`、`MODULE_ARTIFACT_ROOT`、`MODULE_DOWNLOAD_TICKET_SECRET`。
- 当前发布路径依赖只读 keyring/制品目录，缺失时 fail-closed。

## 6. 未通过项与剩余风险

1. **真实宿主 PSS 验签未验证**：仅在 .NET Framework 单测中验证 RSA-PSS；未在真实 CorelDRAW 宿主加载流程验证。验收后需在隔离环境做一次宿主集成。
2. **真实 HTTPS 下载未端到端**：`ModuleDownloader` 只用内存/本地构造验证；未流式写盘，大文件内存风险仍在。
3. **Admin E2E 未迁移**：旧发布请求字段仍存在，默认单测不覆盖。
4. **keyring 在线刷新未实现**：缓存门禁已接入，但没有登录/同步时拉取新 keyring 的刷新流程；缓存过期只能 fail-closed。
5. **keyring 防回滚有限**：版本单调和 root 签名可防伪造，但本地删除/回滚缓存无法强防；TPM 仍为可选，未实施。
6. **安装包部署缺口**：`AddonShell` 要求 Host 目录存在 `Trust/keyring-cache.json`、`Trust/root-keys.json`、`module.manifest.json`、`package.zip`、`install-record.json`；Host 签名安装包生成流程尚未落地。
7. **zip 压缩比上限缺失**：仅有单包总量 1GB 与条目 5000 上限，未限制单条目压缩比。
8. **下载验签错误口径未统一**：Manifest 验签失败仍按内部错误返回，未统一包装 404，需按 P0 口径确认。
9. **未执行数据库迁移**：迁移文件未在真实 PostgreSQL 演练，rollback 未验证。
10. **未做生产密钥轮换演练**：双 key 发布、旧 key 吊销、客户端刷新全链路未演练。

## 7. 验收建议

- 建议技术负责人按“代码与单测门禁”验收 T4-06；生产启用需另行批准 D-04/D-05。
- 进入 T4-07 前，至少完成：真实宿主隔离 PSS 验签、Admin E2E 迁移、keyring 刷新流程、Host 签名安装包流程。
- 本次批准仅覆盖 T4-06，不自动批准 T4-07。
