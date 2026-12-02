# 03｜技术栈与宿主兼容性（TECH_STACK / HOST_COMPATIBILITY）

## 技术栈基线

| 模块 | 技术 |
|---|---|
| 官网 / 用户中心 / Admin | Next.js + TypeScript |
| Cloud API | NestJS + TypeScript，模块化单体 |
| 数据库 / ORM | PostgreSQL + Prisma |
| CDR 插件 | C# / .NET Framework 4.8，x64 |
| CDR Docker / UI | WPF Docker + WebView2 + TypeScript / React |
| Photoshop | CEP Panel + ExtendScript/JSX；必要时 ActionManager |
| Illustrator | CEP Panel + ExtendScript/JSX |
| 共享契约 | schema 为事实源，生成 / 同步 TypeScript 类型与 C# DTO |
| ExtendScript 边界 | ES3 兼容，只通过受控 JSON 通信 |
| AI / 算法 | 可选 Python Worker |
| 部署 | Docker Compose + VPS；不使用 Kubernetes |

依赖版本在 POC 后锁定到对应 lockfile / 构建配置；当前不预先写死未经验证的 NuGet、npm 或 SDK 版本号。

## 宿主矩阵

### 当前事实

| 宿主 | 实际 build | 当前用途 | 状态 | 对外支持声明 |
|---|---|---|---|---|
| CorelDRAW 2024 | 25.0.0.230 | 唯一开发 / 调试宿主 | 已安装；真实宿主主链路 PASS；文本切片 PASS；关闭/重开与 WebView2 异常恢复 PASS；`0.1.0` 便携包安装/卸载与面板冒烟 PASS | 不声明 |
| CorelDRAW 2025 | 26.2.0.170 | 本机隔离冒烟 | 已冒烟：VS-01～VS-11 PASS，证据 `m1/evidence/version-smoke/cdr2025/` | 不声明 |
| CorelDRAW 2026 | 27.0.0.121 | 本机隔离冒烟 | 已安装；冒烟暂缓（DLL 被用户实例占用） | 不声明 |
| CorelDRAW 2020 | 未安装 | 远期兼容目标 | NOT TESTED / BLOCKED | 不声明 |
| Photoshop 2026 | 27.9.1.1 | CEP 开发基线 | 已安装，POC 未完成 | 不声明 |
| Illustrator 2026 | 30.0 | CEP 开发基线 | 已安装，POC 未完成 | 不声明 |
| Windows 11 | 10.0.26300 x64 | 当前开发 OS | 已安装，未认证 | 不声明 |
| Windows 10 22H2 | 无 | 外部测试目标 | NOT TESTED | 不声明 |
| macOS Intel / Apple Silicon | 无 | Adobe 外部测试目标 | NOT TESTED | 不声明 |

规则：

- “已安装”只用于安排 POC，不是兼容认证。
- 兼容声明必须绑定精确 build、OS、架构、用例和证据，记录在 `07_TEST_RELEASE_PLAN.md`。
- 修改开发宿主 build 后，相关 POC 结论视为失效，需重测或明确说明影响。

### CorelDRAW

**已确认：**

- Windows only；不开发 macOS。
- 当前开发 / 调试基线为 **CorelDRAW 2024 25.0.0.230**。
- 插件采用 C# / .NET Framework 4.8 + WPF Docker + WebView2，x64。
- CorelDRAW 2025 / 2026 只做本机隔离冒烟，不得干扰 2024 的注册、调试和文件关联。

**Target，尚未验证：**

- CorelDRAW 2020 是远期最低目标，不是当前正式支持底线。
- 2021–2023 未安装、未测试，不声明支持。
- 用 CDR 2024 SDK / Interop 编译的二进制不能证明兼容 2020。

**多版本约束：**

- 每版本使用独立安装 / 注册 / 卸载路径，禁止不同 CDR 版本共享同一注册配置和调试覆盖。
- Adapter 需评估 PIA / Interop / Embed Interop Types / 晚绑定策略；最终方案以 POC 结果为准。
- COM 调用集中在宿主 STA / UI 线程边界，后台任务不得直接持有 COM 引用。
- 文档关闭、宿主退出、面板重载时必须释放对象引用并退订事件。
- 只有在真实 2020 环境完成回归后，才允许增加 2020 到支持矩阵。

**运行时：**

- .NET Framework 4.8 已检测为 4.8.10008 / Release 534296；插件加载与目标包编译仍需 POC。
- WebView2 Runtime 已检测为 157.0.4341.60；采用 Evergreen，缺失时引导安装，不把便携包当作免除运行时。
- `0.1.0` 便携包只声明 CDR 2024 `25.0.0.230` 的本机内部技术预览；未验证 .NET 4.8 / WebView2 缺失、标准用户、其他 OS build 或其他 CDR 版本。
- WebView2 SDK 版本在方案确定后固定；用户数据目录放在每用户可写路径。
- Windows ARM 首期不承诺完整支持。

### Photoshop

**已确认（锁定）：**

- 路线为 **CEP Panel + ExtendScript/JSX**，必要时使用 ActionManager。
- 原 UXP 方案为 Superseded，不使用 UXP manifest、API v2、`executeAsModal`、UDT 或 `.ccx`。
- 当前开发基线为 Photoshop 2026 27.9.1.1（Windows）。
- 面板通过 CSInterface 与 ExtendScript 通信；`evalScript` 只允许固定命令、白名单参数和 schema 校验。
- ExtendScript 保持 ES3 兼容，不承担现代 TypeScript / Node 运行时。

**待验证：**

- `manifest.xml` 的 Host 范围与实际 CEP 加载方式。
- CEP / CSInterface / Chromium / Node 实际版本与能力。
- Photoshop DOM 与 ActionManager 对首批功能的覆盖、异常与 Undo 行为。
- Photoshop 正式最低版本与旧版本覆盖范围。原 UXP 22.0 候选口径已删除，不能平移为 CEP 承诺。
- macOS 上的 PS CEP 兼容性；当前无 macOS 环境。

**分发：**

- 按 CEP 扩展目录 / 安装器与 `manifest.xml` 分发，不沿用 UXP 流程。
- PlayerDebugMode 仅用于开发；生产包不得要求客户开启开发模式。
- Adobe 生命周期风险：Photoshop CEP 计划于 2027 年 12 月默认禁用，旗舰应用 CEP 计划于 2029 年 12 月移除。该风险已记录，但在用户解锁前不得改回 UXP。

### Illustrator

**已确认：**

- 路线为 CEP + ExtendScript/JSX。
- 当前开发基线为 Illustrator 2026 30.0（Windows）。
- 与 Photoshop 共用通信原则，但 manifest、Adapter、运行时能力独立。

**Target / 待验证：**

- Illustrator CC 2018 只是原计划中的测试起点，不是已承诺最低版本；当前未安装、未测试。
- macOS 与 Apple Silicon 未测试。
- 本期不实施 Illustrator UXP；未来迁移不在当前范围。
- 需记录实际 CEP / Chromium / Node 运行时，不允许从 Photoshop 的运行时推断。

## 运行时矩阵

| 运行时 | 当前事实 | 策略 |
|---|---|---|
| .NET Framework 4.8 | 已安装 4.8.10008 / Release 534296 | CDR 必须检测；不得改为 .NET 8 |
| WebView2 Evergreen | 已安装 157.0.4341.60 | 检测、引导、固定 SDK；不承诺 Fixed Version |
| CEP / CSInterface | 已安装宿主中待 POC 记录 | PS / AI 各自登记，不共享猜测 |
| CEP Chromium / Node | 待 POC 记录 | 共享层不得依赖 CEP 专有 API |
| Python Worker | 未安装，可选 | 缺失不得影响插件基础功能 |
| Windows 11 | 10.0.26300 x64 | 当前开发基线 |
| Windows 10 22H2 | 未测试 | 外部兼容验证目标 |

## 能力模型

不使用少量静态布尔值代表全部兼容性。Capability Registry 以**操作级能力**为单位，至少包含：

- 能力 ID，例如 `document.getActive`、`layer.create`、`export.pdf`。
- 宿主、适配器版本、最低宿主版本。
- 可用状态：`supported` / `degraded` / `unsupported`。
- 不支持或降级原因、替代路径。
- 依赖的运行时或功能特性。

能力检测负责运行时降级，版本测试矩阵负责对外支持声明；两者不能互相替代。

## 兼容策略

### 支持层级

- **L1 基础兼容**：插件可加载，能安全获取宿主与文档信息，失败可恢复。
- **L2 核心兼容**：首批文档 / 选区 / 图层 / 对象读写能力通过真实宿主测试。
- **L3 完整兼容**：该版本声明的全部功能、异常路径和分发流程通过验收。

层级只描述测试深度，不等于自动覆盖所有宿主版本。每个宿主版本仍需独立记录。

### 版本分支原则

- 优先能力检测与操作级降级，避免大量散落的版本号 `if/else`。
- 当 API、线程或运行时存在结构差异时，使用版本化 Adapter 实现，不把差异泄漏到 UI / 业务层。
- 不得通过“安装在 2026 上能用”推导 2024、2025、2020 可用。
- 未经实测不得对外宣称支持；新版本加入矩阵前必须先完成 POC 与回归。

## 依赖与构建基线

- CDR 插件固定 x64；使用与 2024 开发基线匹配的 SDK / Interop，并为旧版 Target 预留版本化适配空间。
- WebView2 SDK、CEP 相关依赖、Cloud API 与前端依赖在 POC 后锁定版本并提交 lockfile。
- ExtendScript 代码保持 ES3，不引入现代 JS 语法、模块加载器或 Node 依赖。
- 构建产物与宿主版本、架构、协议版本、适配器版本建立可追溯关系。

## 非功能基线

- **可靠性**：插件 / 授权 / 云端异常不得损坏用户文档；关键失败必须可恢复或明确报错。
- **性能**：POC 记录面板打开、Bridge 往返、内存增量基线；后续以回归预算约束，不在未测量前承诺固定 SLA。
- **安全**：最小权限、白名单命令、消息限长、日志脱敏、临时文件过期清理。
- **可维护性**：schema、Adapter、错误码、测试 fixture 统一版本化；跨宿主共享业务逻辑，不强行共享 UI 运行时。
