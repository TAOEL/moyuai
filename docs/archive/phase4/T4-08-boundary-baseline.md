# T4-08 边界基线

- 基线编号：`B-T4-08-01`
- 版本：`v2（2026-11-29 技术负责人补充任务书确认；sidecar 方案 B 获批）`
- 日期：2026-11-29
- 档位：**重**
- 验收档：**验证档**
- 依据：`docs/archive/phase4/T4-06-update-architecture-impact-audit.md` §12.3、`docs/archive/phase4/T4-07-implementation-report.md` §12、`docs/phase4/T4-08-preflight-audit.md`

> 本文只锁定 T4-08 开工边界，不代表开工实施。未确认项标“暂不锁定”，不能拿来做代码假设。

## 1. 审计结论

| 项目 | 判定 | 证据 | 迁移影响 |
| --- | --- | --- | --- |
| T4-08 口径 | 冲突 | T4-06 §12.3 为客户端更新器+安装器迁移；T4-05 旧审计为模块下载服务 | 必须先由技术负责人锁定；本文推荐 T4-06 §12.3 |
| 公开 Release API | 已存在 | `/releases/latest`、`/releases/:version`、`/releases/artifacts/...` | 直接接入，不新建下载服务 |
| 发布元数据/清单契约 | 已存在 | C# `ReleaseMetadataV1`、`PackageManifestV1` | 复用，不另造 `UpdateManifestV1` |
| 客户端根信任 | 不存在 | C# 只接受显式 PEM，无 keyring 根签名链 | 必须补根信任固定与 keyring 验签 |
| 更新检查/下载/启动/状态 | 不存在 | 无对应组件 | 全部新增 |
| 安装器替换/回滚 | 部分存在且不安全 | `-Force` 直接删 `App`；无 staging/备份/回滚 | 必须重写 |
| 安装位置 | 与目标冲突 | `%LOCALAPPDATA%`、`RequestExecutionLevel user` | 目标 Program Files + LocalAppData，需 UAC/迁移/ACL |
| 固定 App 加载 | 不存在 | 仍依赖 `ModuleBootstrapper` active/attempt | 需新加载门禁并退役旧生产调用 |
| 旧模块热更新 | 已存在 | `ModuleUpdateService`、`AddonEntry` 更新菜单 | 停用生产调用，代码归档 |
| 手动下载页 | 不存在 | `user-web` 未发现发布/下载页面 | 需锁定交付方式 |
| 强制更新 | 不存在 | 元数据无 `mandatory` | 需锁定“派生”或“扩展契约” |
| 测试工具 | 可用 | `makensis`、`dotnet`、Windows SDK `signtool.exe` | 使用完整路径，不依赖 PATH |
| 生产信任/存储/CDN | 不存在 | T4-07 明确未配置 | T4-08 只用测试材料，生产仍 fail-closed |

## 2. 关键决策

| 编号 | 决策 | 状态 | 复核条件 |
| --- | --- | --- | --- |
| D0 | T4-08 采用 T4-06 §12.3：客户端更新器 + 完整安装包加载迁移，不采用 T4-05 的“模块下载服务”旧口径 | **已锁定（2026-11-29 任务书确认）** | 若改回旧口径，本基线全部重做 |
| D1 | 安装位置采用“Program Files 只读二进制 + LocalAppData 用户数据” | **暂不锁定** | 确认是否接受 UAC 和每机器安装；确认旧 `%LOCALAPPDATA%` 数据迁移范围 |
| D2 | 更新元数据复用 T4-07 `ReleaseMetadataV1` + `PackageManifestV1`；不另建第二套 `UpdateManifestV1` | **已锁定（卡 1/卡 2 按此实施并通过验收）** | 若需要新字段，单独做契约版本评估 |
| D3 | Authenticode 作为安装器发布者身份校验；stable/beta 必须通过 WinVerifyTrust + 允许指纹 | **已锁定（卡 2 按此实施，判据未放宽）** | 测试证书指纹来源在卡 6 回归中固化 |
| D4 | trial 渠道默认不参与自动更新；仅显式测试构建可手工验证未签名包 | **已锁定（卡 2 按此实施：仅显式策略开关放行 UNSIGNED）** | 生产默认拒绝，不得默认放宽 |
| D5 | 强制更新从 `latest` 元数据的 `minClientVersion` 派生；当前客户端低于该值即进入强制态 | **暂不锁定** | 确认产品语义；若需要独立 `mandatory` 字段，走契约变更 |
| D6 | 旧模块 `ModuleUpdateService` 生产调用归零，代码不删除，转归档/测试保留 | **已锁定** | 以生产调用静态检索为 0 为证据 |
| D7 | 真实 CorelDRAW 安装/更新/回滚验收留给 T4-09；T4-08 只用单元/集成/HostHarness/安装器模拟 | **已锁定** | T4-08 报告不得写“真实宿主验收通过” |
| D8 | 生产根信任、生产 Authenticode 证书、生产存储/CDN 不在 T4-08 配置范围 | **已锁定** | 生产模式继续 fail-closed；不得把测试材料当生产 |
| D9 | 工作区必须隔离：不得在现有 30 条未提交条目上直接开发 T4-08 | **已锁定（采用独立 worktree `刀-t4-08`，原始工作区未触碰）** | 原始工作区保持 33 条未提交条目原样 |
| D10 | 官网手动下载页：优先使用现有公开 Release API 的 `downloadPath`；是否新建页面待定 | **暂不锁定** | 确认是 T4-08 内交付页面，还是只给外部链接 |
| D11 | Package Manifest 采用**独立 sidecar 存储 + 公开只读交付**（方案 B）：服务端按 `packageManifestSha256` 内容寻址存原始签名字节并公开 `GET /releases/manifests/:sha256`；客户端只按签名 Metadata 的摘要自动拉取，调用方不得注入清单 | **已锁定（2026-11-29 补充任务书批准，卡 2 补充已实施）** | 新增 Prisma 字段被明确排除；撤回后 CDN 失效能力待生产缓存层确定后复验 |

## 3. 运行与权限

- 运行环境：Windows 10/11 x64；本机隔离测试；不连接生产数据库、生产存储、生产 CDN。
- 权限/认证：UpdateChecker 使用公开只读 API，不要求登录；下载不支持携带用户 token；安装器不接收 token。
- 安装权限：Program Files 方案需要 UAC；测试可以先在隔离目录模拟，不改 `LocalMachine` 证书、不改系统环境变量。
- 数据保护：更新状态/临时下载/日志放 `%LOCALAPPDATA%\Moyu.Cdr`；安装根只放只读二进制和签名清单。
- 测试证书：只用 CurrentUser 测试证书；结束只清理本轮创建的证书和信任项；不碰其他证书。
- 不触碰：生产 keyring、生产根信任、生产 Authenticode、`LocalMachine` 证书存储、生产数据库、用户已有安装。

## 4. UI 契约基线

- 页面/入口：Shell 的“检查更新”入口；不新开第二个 WebView2，不新建平行插件框架。
- 主对象与动作：
  - 有更新：展示版本、大小、更新说明、兼容性；
  - 三选择：`立即更新` / `手动下载` / `稍后提醒`；
  - 强制态：隐藏“稍后提醒”，只留立即更新和手动下载；
  - 第二确认：下载并验证完成后再次确认，只有显式“安装”才启动安装器；
  - 取消/关闭：不启动安装器、不产生新进程、不残留可执行临时文件。
- 明确不做的界面：
  - 不做静默安装；
  - 不做“下载即安装”；
  - 不在 Host 未 Ready 时要求用户先完成模块启动；
  - 不在更新过程中展示可执行文件路径让用户手动运行。
- 沿用/新增组件：
  - 沿用 WPF Shell 与现有 `UpdateConfirmationPolicy` 语义；
  - 新增专用更新对话框/状态视图；
  - 不扩展现有模块更新 UI。

## 5. 工程轨道

- 分支：从干净基线 `a06521a2547227d7bedd0120a50c41118ff02949` 派生 `feat/t4-08-client-updater`；当前脏工作区不直接开发。
- 工程目录：`clients/cdr` 为主；服务端只有在契约确实缺字段时才动，且必须单独评审。
- 提交与合并：每张卡独立本地提交；中文提交信息；不 push、不 merge、不 rebase、不 reset、不 clean、不 stash、不 cherry-pick，除非单独授权。
- 回退方式：分支回退 + 安装器旧 `App` 备份目录 + 更新状态文件；安装器替换失败必须自动恢复旧 `App`。
- 测试材料：测试证书、测试根、测试 keyring、测试发布包全部隔离在临时目录；不写入仓库。

## 6. 迁移建议

1. **先隔离工作区**：新建干净 worktree 或先经批准归档前序 30 条；不带着脏改动写 T4-08。
2. **先读后写**：每张卡先确认入口、调用链、测试和回滚，再动代码。
3. **先无副作用**：先做 UpdateChecker/StateStore/UI，不启动安装器；再做下载/验证；最后做替换。
4. **先模拟后真实**：安装器先在临时目录模拟 CorelDRAW 运行、替换失败回滚；真实宿主留 T4-09。
5. **一次只动一条链路**：不同时改安装器、App 加载和旧更新退役；每步可独立验证、独立回退。
6. **文档同步**：每张卡更新验收记录；最终报告必须区分“已自动验证”“需人工体验”“未验证”。

## 7. 门禁

本基线通过技术负责人确认后，才能出 T4-08 任务卡和写代码。当前状态：

**T4-08 v2 已确认 — D0/D2/D3/D4/D9/D11 已锁定 — WORKTREE ISOLATED (`feat/t4-08-client-updater`) — CARD 1/2 + CARD 2 SIDECAR IMPLEMENTED — AWAITING CARD-2 RECHECK**

> v2 变更：D0/D9 由技术负责人补充任务书确认；D2/D3/D4 由卡 1/卡 2 实施与验收事实确认；新增 D11（Package Manifest sidecar 方案 B）并锁定。原始工作区 `刀` 的 33 条未提交条目全程未触碰。

