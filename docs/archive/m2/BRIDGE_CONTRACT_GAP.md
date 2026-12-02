# Bridge v1 契约与 C# 实现差异清单

日期：2026-11-20  
状态：12 命令与 28 fixture 全量对齐；CDR 能力门禁已由真实宿主验证；Adobe CEP 只接入 `host.getSnapshot`，AI 选区保持 `PARTIAL`。  
对象：`contracts/bridge.v1.json` ↔ `src/DesignStudio.Cdr2024/Bridge` / `Host` / `src/DesignStudio.AdobeCep`。

## 1. 已对齐

- 命令白名单：`BridgeRouter` 12 个 `case` 与契约 `commands` 一致。
- fixture 覆盖：12 个命令均有请求 fixture；结果类型均有响应 fixture；另含 `hello-adobe.response.json`、`unsupported.response.json`，合计 28 个。
- capabilities：`bridge.hello` 10 个能力与契约 `capabilities` 一致；`host.ping` 是基础命令，不在 capabilities 中。
- 服务端能力表：`Bridge/CapabilityTable.cs` 的 10 个能力是 `bridge.hello` 的唯一来源；`BridgeRouter` 对已知但禁用命令返回 `UNSUPPORTED_CAPABILITY`，未知命令仍返回 `COMMAND_NOT_ALLOWED`。
- UI 能力门禁：10 个能力均有控件绑定；`applyCapabilities` 会禁用缺失入口并显示 `capabilityNotice`；`request()` 前置抛 `UNSUPPORTED_CAPABILITY`。
- 错误码：从 C# 源码扫描出 23 个 `HostException` 代码，已全部登记；其中 `HOST_TIMEOUT`、`CONTAINER_NOT_FOUND` 是本轮扫描新发现，之前文档未列。
- 事件：当前只有 `host.selectionChanged`、`host.documentClosed`，与契约一致；`documentClosed` 后释放订阅。
- `text.fitSize` 约束：必须有 `containerShapeId`，或同时提供 `width` / `height`；契约已写入并加入校验。
- `host.modifySelection` 约束：至少提供 `width` / `height` / `deltaX` / `deltaY` 之一；契约已写入并加入校验。
- `text.list` 的 `fill` 允许为 `null`；契约已改为 `TextFillInfo | null`。

## 2. 大小写差异（v1 冻结，v2 处理）

| 命令 | C# 序列化方式 | 当前字段风格 | 契约处理 |
|---|---|---|---|
| `host.getSnapshot` | `HostSnapshot` 直接序列化 | PascalCase | v1 保留，标 `x-legacyCasing` |
| `host.createRectangle` | `ShapeSnapshot` 直接序列化 | PascalCase | v1 保留 |
| `host.modifySelection` | `ShapeSnapshot` 直接序列化 | PascalCase | v1 保留 |
| `bridge.hello` / `host.ping` | 匿名对象/字典 | camelCase | v1 保留 |
| `font.list` / `text.*` | `TextJson` 显式映射 | camelCase | v1 保留 |
| `events.*` | 字典 | camelCase | v1 保留 |

**决定**：不在 v1 中静默统一；TS 类型按现状提供两套字段风格。v2 统一 camelCase 时必须提供兼容层，且不能破坏 0.1.0 客户端。

## 2.4 Adobe CEP 映射

Adobe 最小面板不运行 C# `BridgeRouter`，只实现 v1 的 hello 与 `host.getSnapshot`：

| 项 | CDR C# | Adobe CEP JSX | 说明 |
|---|---|---|---|
| `bridge.hello` | `CapabilityTable` 生成 10 能力 | `getHostInfo()` 返回宿主名与 `['host.getSnapshot']` | `host` 使用三值枚举 |
| `host.getSnapshot` | `HostSnapshot` 直接序列化 | `snapshotJson()` 手工组包 | 必填字段一致；可选字段允许 null |
| `ProcessId` | 真实进程 ID | 固定 `0` | ExtendScript 无可靠 PID |
| 错误语义 | `UNSUPPORTED_CAPABILITY` / `COMMAND_NOT_ALLOWED` / `INVALID_MESSAGE` | 同码手工返回 | 由 `test-adobe-cep.mjs` 约束 |
| JSON | C# 序列化 | 不依赖原生 JSON，受控字段解析 + 手工组包 | PS 原生 `JSON.parse` 会 `EvalScript error` |
| 选区 | CDR 对象/文本 | PS `doc.selection.bounds`；AI `doc.selection` | AI 在面板聚焦时读数为 0，保持 `PARTIAL` |

Adobe 侧静态校验结果：`PASS: 7 files, manifest hosts PHSP/PHXS/ILST, capability host.getSnapshot`。

## 3. 尚未闭环

| 项 | 现状 | M2 下一步 |
|---|---|---|
| `UNSUPPORTED_CAPABILITY` | CDR 服务端 `CapabilityTable` 已实现并由真实宿主降级构建验证；Adobe JSX 对已知但不支持的命令返回同码 | 保持现状；v2 再统一能力表来源 |
| `bridge.hello` 的 `hostVersion` | CDR 来自文件版本；PS 返回 `27.9.1`（安装文件版本 `27.9.1.1`）；AI 返回 `30.0.0` | 按宿主实际返回值记录，不做额外修正 |
| `text.fitSize` 错误文案 | 宿主返回 `INVALID_ARGUMENT`；契约已强制“容器或宽高” | 契约 v2 增加机器可读 `constraintCode`，UI 可本地前置校验 |
| `font.list` 缓存 | UI 侧 5 分钟缓存，契约未描述 | 在契约附录说明客户端缓存，不写入服务端语义 |
| `events` 事件集合 | 仅两个事件；Adobe 面板未实现事件订阅 | Adobe 侧不伪造事件，后续按宿主能力扩展 |
| `requestId` 生成 | UI 用 `crypto.randomUUID()` 或 `poc-...` | 契约已允许任意 1–80 字符串，无需约束 UUID |
| AI 选区读取 | `doc.selection` 在 CEP 面板聚焦时为空；矩形已选中仍显示 `0 个对象` | 记录为宿主行为；不以选区作为 AI 最小快照的阻塞项 |

## 4. 验证结果

```text
Bridge contract validation PASS: 12 commands, 28 fixtures, 23 error codes.
UI capability contract PASS: 10 bindings, 10 capabilities.
UI capability behavior PASS: unsupported entry disabled, notice shown, preflight blocked the request.
Adobe CEP M2 static checks PASS: 7 files, manifest hosts PHSP/PHXS/ILST, capability host.getSnapshot.
TypeScript syntax PASS (Node --experimental-strip-types).
```

本机没有 `tsc`，因此没有执行 `tsc --noEmit`；这不是类型检查通过声明。

## 5. 结论

v1 契约可以作为 M2 的共同基线使用；大小写差异和“服务端返回 `UNSUPPORTED_CAPABILITY`”是明确后续工作，不应在 0.1.0 热修中静默改变。CDR 能力门禁已由真实宿主验证；PS 2026 与 AI 2026 已完成最小 CEP 握手与文档/页面/图层/单位快照，AI 选区读取仍为 `PARTIAL`，不得写成三个宿主功能等价。
