# 04｜统一 SDK 与消息协议（SDK_CONTRACTS）

## 目标与边界

一套跨宿主业务契约，各宿主通过 Adapter 实现。宿主 API 不得泄漏到共享业务层；UI 不直接操作 Corel / Photoshop / Illustrator 原生对象。

协议当前版本为 `1.0`。本文中的 JSON / TypeScript 片段用于定义契约，不是业务实现代码。

## 契约事实源与代码生成

`@design-studio/contracts` 中的 schema 是消息与业务 DTO 的单一事实源：

- 生成或同步维护 TypeScript 类型、C# DTO、JSON Schema 和测试 fixture。
- CDR C# Dispatcher 使用生成的 C# DTO 与运行时校验，不手工维护另一套同名字段。
- Photoshop / Illustrator 的 ExtendScript 只实现固定命令处理器、轻量校验和 JSON 序列化，保持 ES3 兼容；不加载共享 TypeScript SDK。
- 每个命令都有独立 payload schema 与 schema 版本；协议版本不等于单个命令 schema 版本。
- CI 必须验证跨语言 fixture 一致性，禁止手工悄悄修改一侧字段。

建议包：

- `@design-studio/contracts`
- `@design-studio/shared-sdk`
- `@design-studio/auth-sdk`
- `@design-studio/ai-sdk`
- `@design-studio/ui-tokens`

`shared-sdk` 只允许环境无关逻辑。Node、浏览器 DOM、CEP、WebView2、宿主 API 必须放在各宿主 Transport / Adapter 中。

## 宿主信息与能力

```ts
type HostKind = "cdr" | "photoshop" | "illustrator";

interface HostInfo {
  kind: HostKind;
  productName: string;
  version: string;
  build?: string;
  os: "windows" | "macos";
  architecture: string;
  adapterVersion: string;
  hostSessionId: string;
  runtime: {
    webView2?: string;
    cep?: string;
    chromium?: string;
    node?: string;
  };
}

type CapabilityStatus = "supported" | "degraded" | "unsupported";

interface CapabilityDescriptor {
  id: string;                       // 例如 document.getActive、layer.create
  status: CapabilityStatus;
  minHostVersion?: string;
  reason?: string;
  fallback?: string;
}

interface HostCapabilities {
  protocolVersion: string;
  adapterVersion: string;
  capabilities: Record<string, CapabilityDescriptor>;
}
```

能力以操作级 ID 注册，而不是用少量布尔值掩盖差异。能力检测负责运行时降级，真实版本矩阵负责对外支持声明。

## 消息基础规则

所有消息都包含 `protocolVersion`、`messageId`、`kind`、`timestamp` 四个基础字段；其余字段按消息类型和关联关系使用：

| 字段 | 要求 |
|---|---|
| `protocolVersion` | 必须为双方已协商的版本 |
| `messageId` | UUID，全局唯一 |
| `kind` | `hello` / `helloAck` / `query` / `command` / `event` / `progress` / `result` / `cancel` |
| `timestamp` | UTC ISO-8601；不用于鉴权或超时裁决 |
| `replyTo` | 响应 / 完成 / 取消确认时关联原请求 `messageId` |
| `taskId` | 长任务的统一关联 ID |
| `subscriptionId` / `seq` | 事件与进度流的订阅和顺序控制 |
| `deadlineMs` | 请求超时 / 截止时间，单位毫秒 |
| `idempotencyKey` | 有副作用命令、云端写操作的幂等键 |

协议不传送原始 COM 指针、ExtendScript 对象或文件句柄。文档 / 对象引用使用逻辑 ID 与文档代次；宿主会话或文档代次变化后，旧引用返回 `STALE_REFERENCE`。

## 协议协商

客户端发送：

```json
{
  "protocolVersion": "1.0",
  "messageId": "uuid",
  "kind": "hello",
  "timestamp": "2026-11-19T00:00:00.000Z",
  "supportedProtocolVersions": ["1.0"],
  "client": { "kind": "cdr-ui", "version": "0.1.0" }
}
```

宿主返回：

```json
{
  "protocolVersion": "1.0",
  "messageId": "uuid",
  "kind": "helloAck",
  "replyTo": "hello-message-uuid",
  "timestamp": "2026-11-19T00:00:00.001Z",
  "selectedProtocolVersion": "1.0",
  "host": {
    "kind": "cdr",
    "productName": "CorelDRAW 2024",
    "version": "25.0.0.230",
    "build": "25.0.0.230",
    "os": "windows",
    "architecture": "x64",
    "adapterVersion": "0.1.0",
    "hostSessionId": "host-session-uuid",
    "runtime": { "webView2": "157.0.4341.60" }
  },
  "capabilities": {}
}
```

- 双方取支持版本的交集，通常选择共同支持的最高稳定版本。
- 无共同主版本时返回 `PROTOCOL_VERSION_MISMATCH`，不得继续发送业务命令。
- `helloAck` 的 `hostSessionId` 必须用于后续宿主引用校验。
- `hello` 之后、业务命令之前必须完成来源与 schema 校验。

## 请求与同步响应

查询（只读）与命令（可能产生副作用）共用请求外壳，但 schema 分开管理。

```json
{
  "protocolVersion": "1.0",
  "messageId": "uuid",
  "kind": "query",
  "module": "document",
  "action": "getActiveDocument",
  "payload": {},
  "timestamp": "2026-11-19T00:00:00.000Z",
  "deadlineMs": 5000
}
```

成功响应：

```json
{
  "protocolVersion": "1.0",
  "messageId": "uuid",
  "kind": "result",
  "replyTo": "request-uuid",
  "timestamp": "2026-11-19T00:00:00.010Z",
  "ok": true,
  "data": {},
  "error": null
}
```

失败响应：

```json
{
  "protocolVersion": "1.0",
  "messageId": "uuid",
  "kind": "result",
  "replyTo": "request-uuid",
  "timestamp": "2026-11-19T00:00:00.010Z",
  "ok": false,
  "data": null,
  "error": {
    "code": "UNSUPPORTED_CAPABILITY",
    "category": "host",
    "message": "This operation is not supported by the current host.",
    "retryable": false,
    "details": {}
  }
}
```

规则：

- `query` 不得产生文档或云端副作用；Dispatcher 对查询与命令使用不同权限集合。
- `command` 必须注册到白名单；未知 `module` / `action` 返回 `COMMAND_NOT_FOUND`。
- 有副作用的 `command` 必须携带 `idempotencyKey`；去重与重试规则见下文。
- 请求 schema 严格校验；未知命令与未知必需字段拒绝执行。
- 响应中的新增可选字段允许旧客户端忽略；破坏性变更必须升级协议或命令 schema 主版本。
- 请求超时后不得假定副作用未发生；需要查询任务 / 幂等结果后才能安全重试。

## 长任务、进度与取消

长任务命令的同步响应只表示受理：

```json
{
  "taskId": "task-uuid",
  "status": "accepted"
}
```

后续消息统一使用 `taskId`：

- `progress`：`taskId`、`seq`、`phase`、可选百分比与状态文本。
- `result`：`taskId`、最终 `status`（`succeeded` / `failed` / `cancelled` / `partial`）及结果或错误。
- `cancel`：`taskId`、取消原因与幂等键。
- 取消确认：`accepted` / `not_supported` / `already_terminal`，不代表已经停止。

取消语义：

1. 取消是协作式的，不保证立即中断宿主原子操作。
2. Adapter 在安全边界检查取消；未开始的工作应停止排队。
3. 已提交但不可回滚的宿主副作用必须如实返回 `partial` 或成功结果，不能伪报完全取消。
4. 同一 `taskId` 只允许一个终态；终态后的进度与重复取消不得改写结果。
5. 任务状态在宿主会话 / Worker 会话结束后不得继续使用旧 ID。

## 事件订阅

- 订阅命令返回 `subscriptionId`；事件携带 `subscriptionId`、递增 `seq`、事件类型与 payload。
- 文档关闭、宿主退出、面板重载时自动退订并释放原生事件引用。
- 客户端通过 `seq` 发现缺口；缺口或队列溢出时按事件类型重新拉取快照。
- 进度与事件都有有界队列和背压策略，不允许无界堆积拖垮面板或宿主。

## 幂等与重试

| 操作 | 幂等要求 | 重试要求 |
|---|---|---|
| 只读 query | 不需要幂等键 | 超时可重试，但需检查宿主状态 |
| 宿主有副作用 command | 会话内幂等键 + 结果缓存 / 去重 | 超时后先查结果，禁止盲目重放 |
| 云端写操作 | 持久化幂等键 + 数据库唯一约束 | 仅对安全错误自动重试 |
| 订单 / 额度 | 全局唯一幂等键与事务流水 | 回调重放不得重复入账 |
| Worker 长任务 | taskId + 幂等键 | 崩溃后先恢复状态，不重复提交副作用 |

宿主会话内的去重缓存必须有界、可过期；跨会话不得简单复用旧缓存。云端幂等键与数据库约束以服务端为准。

## 引用、单位与文件

### 宿主引用

- `DocumentRef` 至少包含 `documentId`、`hostSessionId` 与 `generation`。
- `ObjectRef` 必须绑定 `DocumentRef` 与对象逻辑 ID。
- 文档切换、关闭、重开或对象被替换后，旧引用必须失效。
- 不把 Corel COM、Photoshop / Illustrator ExtendScript 原生对象传进共享 SDK。

### 单位与坐标

- 尺寸、位置与坐标请求必须显式带单位与参考系；Adapter 负责转换。
- 颜色模型、页面 / 画板 / 图层语义按宿主能力描述，不能假定三宿主一致。

### 文件与大数据

- JSON 默认只传元数据和小型 payload；不把大文件 Base64 内嵌进 Bridge。
- 大文件使用受控文件引用、流式或分块协议；引用包含大小、可选哈希、来源和过期信息。
- 文件路径只在宿主文件 Adapter 内解析；共享层不直接接受任意绝对路径。
- 临时对象使用随机键、最小权限和自动过期；用户明确选择的目录才可读写。

## 错误模型

`error` 至少包含：

| 字段 | 含义 |
|---|---|
| `code` | 稳定机器码，不随 UI 文案改变 |
| `category` | `protocol` / `host` / `cloud` / `provider` / `worker` / `io` |
| `message` | 可展示的安全消息 |
| `retryable` | 是否允许自动重试；仍需满足幂等约束 |
| `details` | 经过脱敏的结构化信息 |
| `correlationId` | 关联日志，不包含凭据 |

核心错误码：

- 协议：`PROTOCOL_VERSION_MISMATCH`、`MALFORMED_MESSAGE`、`MESSAGE_TOO_LARGE`、`COMMAND_NOT_FOUND`、`INVALID_ARGUMENT`、`RATE_LIMITED`。
- 宿主：`UNSUPPORTED_CAPABILITY`、`NO_ACTIVE_DOCUMENT`、`NO_SELECTION`、`STALE_REFERENCE`、`HOST_BUSY`、`HOST_ERROR`、`TIMEOUT`、`CANCELLED`、`PARTIAL_SIDE_EFFECT`。
- 云端 / 授权：`UNAUTHORIZED`、`FORBIDDEN`、`ENTITLEMENT_REQUIRED`、`INSUFFICIENT_CREDITS`、`CLOUD_UNAVAILABLE`。
- Provider / Worker：`PROVIDER_ERROR`、`PROVIDER_TIMEOUT`、`WORKER_UNAVAILABLE`、`WORKER_CRASHED`。
- 文件 / 内部：`IO_ERROR`、`FILE_NOT_FOUND`、`PERMISSION_DENIED`、`INTERNAL_ERROR`。

COM / JSX / Provider 原始异常只能进入受限诊断日志；返回 UI 前必须脱敏，避免泄露路径、Token、文档内容和内部堆栈。

## CDR Bridge

- WebView2 只开放白名单 Bridge API，校验来源、schema、消息大小、权限和频率。
- 页面不得直接调用宿主 API、任意文件或任意进程。
- 宿主 API 调用集中在 C# Dispatcher / Adapter，COM 与 UI 线程约束在该层解决。
- WebView2 用户数据目录、导航来源和消息来源均在初始化时固定并验证。

## Photoshop / Illustrator CEP Bridge

```text
CEP Panel
  -> command ID + JSON payload
  -> CSInterface / 固定 JSX Bridge
  -> ES3 参数校验 + 固定 handler
  -> Host Adapter
  -> DOM，必要时 Photoshop ActionManager
  -> JSON result
```

强制规则：

- `evalScript` 不接收 UI、远程服务或文档内容中的任意脚本。
- UI 只选择已注册命令 ID 与参数；JSX 代码由安装包固定提供。
- 面板不直接散落 JSX 字符串，不在业务组件里拼 ActionManager descriptor。
- ExtendScript 异常统一转成 JSON 错误；面板重载时重建会话与订阅。
- CEP 的 Node / 文件 / 网络能力不进入共享 SDK；需要时由宿主专用服务封装并最小授权。

## 传输与安全限制

- 消息大小、字段长度、数组长度、嵌套深度、调用频率和队列长度都设上限；默认值在实现 POC 中测量后固化。
- 所有命令先校验后执行；危险操作要求明确确认，并返回可审计结果。
- 来源校验、固定命令白名单、最小权限、超时与取消是协议的一部分，不是可选增强。
- 远程更新只能更新签名验证通过的组件；不得通过 Bridge 下发任意 JS / JSX / Python 执行。

## 一致性验收

- 同一 contract fixture 在 TypeScript、C# 与 ExtendScript 边界得到一致结果。
- `hello` 版本不兼容、未知命令、超长消息、非法来源、超时、重复命令、取消、事件缺口均有测试。
- 三宿主至少各实现一个 query、一个安全 command 和一个错误映射，证明协议不是只适配 CDR。
- 协议变更必须同步更新 schema、fixture、适配器版本与 `07_TEST_RELEASE_PLAN.md` 中的用例。
