# Bridge 协议 v1 契约

日期：2026-11-20  
状态：`FROZEN-V1-CURRENT-BEHAVIOR`  
适用：CorelDRAW 2024 `25.0.0.230` 已实现 Bridge；PS/AI 最小面板按同一 envelope 接入。  
机器可读契约：`contracts/bridge.v1.json`  
TypeScript 类型：`contracts/bridge.v1.ts`  
校验：`node contracts/validate.mjs`  
UI 静态校验：`node contracts/test-ui-capabilities.mjs`  
UI 行为校验：`node contracts/test-ui-behavior.mjs`  
Adobe CEP 静态校验：`node contracts/test-adobe-cep.mjs`

## 1. Envelope

### 请求

```json
{
  "protocolVersion": "1",
  "hostSessionId": "session-...",
  "requestId": "req-...",
  "command": "host.getSnapshot",
  "payload": {}
}
```

- `protocolVersion`：固定 `"1"`，其他值返回 `PROTOCOL_MISMATCH`。
- `hostSessionId`：`bridge.hello` 为 `null`；其他命令必须等于当前会话，否则 `SESSION_MISMATCH`。
- `requestId`：1–80 字符。
- `command`：必须在白名单内，否则 `COMMAND_NOT_ALLOWED`。
- `payload`：对象；消息总大小上限 1 MB。

### 响应

成功：

```json
{
  "type": "response",
  "requestId": "req-...",
  "ok": true,
  "hostSessionId": "session-...",
  "data": {}
}
```

失败：

```json
{
  "type": "response",
  "requestId": "req-...",
  "ok": false,
  "hostSessionId": "session-...",
  "error": { "code": "LIMIT_EXCEEDED", "message": "..." }
}
```

### 事件

```json
{
  "type": "event",
  "event": "host.selectionChanged",
  "hostSessionId": "session-...",
  "subscriptionId": "sub-...",
  "seq": 7,
  "data": { "Host": "CorelDRAW 2024", "...": "..." }
}
```

当前事件：`host.selectionChanged`、`host.documentClosed`。`documentClosed` 后订阅被释放。

### hello 宿主标识

`HelloResult.host` 是枚举，不是自由字符串：

```text
CorelDRAW 2024
Adobe Photoshop 2026
Adobe Illustrator 2026
```

- CDR 2024 使用 `CorelDRAW 2024`，capabilities 为 10 个能力。
- Adobe CEP 最小面板使用各自宿主名，capabilities 只有 `host.getSnapshot`。
- `contracts/fixtures/hello-adobe.response.json` 固定 PS 2026 `hostVersion=27.9.1.1`；AI 侧同形状，版本由宿主 `app.version` 返回。

## 2. 命令

| 命令 | payload | 结果 |
|---|---|---|
| `bridge.hello` | `client?` | `HelloResult` |
| `host.ping` | 无 | `{ timestamp }` |
| `host.getSnapshot` | 无 | `HostSnapshot` |
| `host.createRectangle` | `x,y,width,height` 必填 | `ShapeSnapshot` |
| `host.modifySelection` | `width?,height?,deltaX?,deltaY?` 至少一个 | `ShapeSnapshot` |
| `font.list` | `query?,limit?,includeStyles?` | `FontListResult` |
| `text.list` | `scope?,includeGeometry?,includeTextPreview?,maxItems?` | `TextListResult` |
| `text.replaceFont` | `targetFont` 必填；`sourceFont?,targetStyle?,scope?,include*,expandGroups?,maxItems?` | `TextMutationResult` |
| `text.fitSize` | `unit:"mm"` 必填；`width?,height?,padding?,minFontSize?,maxFontSize?,containerShapeId?` | `TextMutationResult` |
| `text.setFillColor` | `color:"#RRGGBB"` 必填 | `TextMutationResult` |
| `events.subscribe` | 无 | `{ subscriptionId }` |
| `events.unsubscribe` | 无 | `{ unsubscribed: true }` |

`scope` 为 `"selection"`（默认）或 `"page"`。

### 文本限制

- `text.list`：`maxItems` 默认 200，最大 200。
- `text.replaceFont`：`maxItems` 默认 200，最大 200。
- `text.fitSize`：`maxItems` 默认 100，最大 100。
- `text.setFillColor`：`maxItems` 默认 200，最大 200。
- 超过上限返回 `LIMIT_EXCEEDED`，不自动分批。

### 字号拟合

- `unit` 只接受 `"mm"`。
- 宽、高、内边距都由宿主按 `document.Unit` 换算；CDR 显示单位与文档单位可能不同。
- `padding` 四个边默认 0，不允许负数。
- `minFontSize` 默认 4，`maxFontSize` 默认 200。

## 3. 大小写规则

v1 按 0.1.0 现状冻结，不做静默统一：

| 结果 | 字段风格 |
|---|---|
| `bridge.hello`、`host.ping`、`events.*` | camelCase |
| `host.getSnapshot`、`host.createRectangle`、`host.modifySelection` | PascalCase |
| `font.list`、`text.*` | camelCase |

原因：host 系列直接序列化 `HostSnapshot` / `ShapeSnapshot`；text 系列经 `TextJson` 显式映射。v2 若要统一 camelCase，必须提供兼容层和回归证据。

## 4. 能力与错误

`bridge.hello` 返回 `capabilities`：

```text
host.getSnapshot
host.createRectangle
host.modifySelection
events.subscribe
events.unsubscribe
font.list
text.list
text.replaceFont
text.fitSize
text.setFillColor
```

`host.ping` 和 `bridge.hello` 是基础命令，不在 capabilities 中。

服务端能力表位于 `src/DesignStudio.Cdr2024/Bridge/CapabilityTable.cs`，是 CDR `bridge.hello.capabilities` 的唯一来源。`BridgeRouter` 在 envelope 校验后检查能力：已知但未启用的命令返回 `UNSUPPORTED_CAPABILITY`；未知命令仍返回 `COMMAND_NOT_ALLOWED`。`Cdr2024()` 默认启用全部 10 个能力；诊断变量 `DESIGNSTUDIO_DISABLED_CAPABILITIES` 只能移除能力，测试构建符号 `DESIGNSTUDIO_M2_DEGRADE_CREATE` 用于真实宿主降级验证。

Adobe CEP 面板不运行 `BridgeRouter`，而是在受控 JSX `DesignStudioBridge.getHostInfo()` 中返回同一形状的 hello：`host` 为 `Adobe Photoshop 2026` 或 `Adobe Illustrator 2026`，`capabilities` 只有 `host.getSnapshot`。PS/AI 的 `host.getSnapshot` 由 JSX `handle(json)` 手工组包，仍遵循 v1 envelope、`UNSUPPORTED_CAPABILITY`、`COMMAND_NOT_ALLOWED`、`INVALID_MESSAGE` 语义。

错误码共 23 个，完整列表见 `contracts/bridge.v1.json` 的 `errors`。重点语义：

- `INVALID_MESSAGE`：空消息、超 1 MB、JSON 无效、requestId/command 缺失。
- `PROTOCOL_MISMATCH`：`protocolVersion != "1"`。
- `SESSION_MISMATCH`：`hostSessionId` 与当前会话不一致。
- `COMMAND_NOT_ALLOWED`：命令不在白名单。
- `NO_DOCUMENT` / `NO_SELECTION` / `EMPTY_SELECTION`：宿主状态不满足。
- `LIMIT_EXCEEDED`：超过批量上限。
- `PARTIAL_COMMIT`：命令组已开始后异常，可能已部分写入，必须立即撤销。
- `HOST_BUSY` / `HOST_TIMEOUT`：调度队列满或宿主操作超时。
- `UNSUPPORTED_CAPABILITY`：能力缺失语义；M2 源码已由 `CapabilityTable` 在服务端返回，0.1.0 发布包未包含该改动。

## 5. 超时与锁

来自 `app.js` 客户端：

- 普通请求超时 35 秒。
- `text.*` / `font.list` 超时 65 秒。
- 操作锁 120 秒后自动解锁，支持强制解锁。

服务端 `HostDispatcher` 另有队列上限与超时，失败映射为 `HOST_BUSY` / `HOST_TIMEOUT` / `HOST_DISPATCH_FAILED`。

## 6. 校验

```powershell
node contracts/validate.mjs
```

校验内容：

- 命令集合与 `BridgeRouter` 白名单一致。
- `bridge.hello` capabilities 与契约一致。
- C# `HostException` 错误码全部登记。
- fixture 的 envelope、payload 必填、结果形状、错误码结构。

当前结果：**12 个命令、28 个 fixture、23 个错误码 PASS**。

UI 能力绑定静态校验：

```powershell
node contracts/test-ui-capabilities.mjs
```

校验每个 capabilities 都有 UI 绑定、每个绑定控件存在、`UNSUPPORTED_CAPABILITY` 前置拒绝和 `capabilityNotice` 提示存在。当前结果：**10 个绑定、10 个能力 PASS**。

行为校验：

```powershell
node contracts/test-ui-behavior.mjs
```

用 vm + 假 DOM 模拟宿主只返回 `host.getSnapshot`、`events.subscribe`、`events.unsubscribe` 三个能力，验证创建按钮被禁用、通知可见、点击后客户端拒绝且 `host.createRectangle` 未发往 Bridge。当前结果：**PASS**。

TypeScript 语法可用 Node 类型剥离检查：

```powershell
node --experimental-strip-types -e "import('./contracts/bridge.v1.ts').then(() => console.log('TypeScript syntax PASS'))"
```

本机未安装 `tsc`，因此未执行 `tsc --noEmit`；这是工具环境缺口，不是契约通过声明。

## 7. 已知契约缺口

- v1 大小写不统一；统一属于 v2。
- `host.modifySelection` 的“至少一个参数”和 `text.fitSize` 的“容器或宽高”已写入契约并由校验脚本强制。
- `UNSUPPORTED_CAPABILITY` 已在 UI 客户端前置拒绝并禁用入口；服务端由 `CapabilityTable` 返回该错误码，并在真实宿主降级构建中验证了 hello 缺能力与入口禁用。
- `text.fitSize` 的宿主侧错误文案仍是 `INVALID_ARGUMENT`，契约 v2 可增加机器可读约束码。
- Adobe 侧只纳入 `host.getSnapshot`；PS/AI 的矩形、选区修改和文本命令尚未实现，不得在 hello 中伪造能力。
- Adobe `ProcessId` 固定 `0`：ExtendScript 没有可靠 PID；契约只要求 integer，不把它当真实进程号使用。
- AI 2026 在 CEP 面板获得焦点时 `doc.selection` 读数为空；面板显示 `0 个对象`，即使画布上对象仍处于选中态。AI 选区读取保持 `PARTIAL`，不作为 M2 兼容承诺。
- Adobe JSX 不使用原生 JSON，也不运行 C# `BridgeRouter`；响应由受控字符串解析与手工组包生成，必须由 `contracts/test-adobe-cep.mjs` 持续静态约束。
