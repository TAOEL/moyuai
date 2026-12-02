# M1 文本切片 · Bridge 契约草案（待评审）

日期：2026-11-19  
宿主：CorelDRAW 2024 `25.0.0.230`  
协议：`protocolVersion = 1`，新增命令为加法扩展，不破坏既有 `host.*` / `events.*`。

## 1. 设计约束

| 约束 | 决定 |
|---|---|
| 作用范围 | 仅 `selection` 或当前活动页 `page`，不做跨页/文档级 |
| 批量上限 | 读取最多 500 项；写操作最多 200 项，超过严格返回 `LIMIT_EXCEEDED`，不自动分批（D26） |
| 超时 | 文本批量写操作宿主超时 60s；UI 请求超时 65s，不能沿用 35s |
| 撤销 | 每个写命令一个 CDR CommandGroup，一次 `Ctrl+Z` 整体回退 |
| 分组 | 默认递归展开群组，最大深度 3；超过深度的文本跳过并标记 |
| 转曲对象 | `kind=unknown` / `skipReason=converted_to_curves`，不尝试修改 |
| 文本内容 | 只回传 `textPreview`，最长 200 字符；日志不记录全文 |
| 响应字段 | 新命令统一 **camelCase**；用字典显式构造，避免 `JavaScriptSerializer` 默认 PascalCase 再次导致 UI 字段错配 |
| 既有契约 | `host.getSnapshot` 等保持现状，不改旧字段；新 UI 只对 `text.*` 使用 camelCase |

## 2. 通用信封

### 请求

```json
{
  "protocolVersion": "1",
  "hostSessionId": "…",
  "requestId": "…",
  "command": "text.list",
  "payload": {}
}
```

### 成功响应

```json
{
  "type": "response",
  "requestId": "…",
  "ok": true,
  "hostSessionId": "…",
  "data": {}
}
```

### 失败响应

```json
{
  "type": "response",
  "requestId": "…",
  "ok": false,
  "hostSessionId": "…",
  "error": {
    "code": "FONT_NOT_FOUND",
    "message": "目标字体不存在：思源黑体"
  }
}
```

## 3. 枚举与通用结构

```ts
type Scope = "selection" | "page";
type TextKind = "artistic" | "paragraph" | "unknown";
type MutationStatus = "changed" | "skipped" | "failed";

interface Bounds {
  x: number;
  y: number;
  width: number;
  height: number;
}

interface FillInfo {
  kind: "uniform" | "none" | "complex";
  hex: string | null; // #RRGGBB
}

interface TextItem {
  staticId: number;
  pageIndex: number;
  name: string;
  kind: TextKind;
  fontFamily: string | null;
  fontStyle: string | null;
  fontSize: number | null;     // pt
  textPreview: string | null;  // 最长 200 字符
  charCount: number;
  fill: FillInfo;
  bounds: Bounds | null;       // 文档单位
  rotation: number;            // 度
  locked: boolean;
  skipReason: string | null;
}

interface MutationItem {
  staticId: number;
  status: MutationStatus;
  reason: string | null;
  fromFont?: string | null;
  toFont?: string | null;
  beforeFontSize?: number | null;
  afterFontSize?: number | null;
  beforeBounds?: Bounds | null;
  afterBounds?: Bounds | null;
  fits?: boolean | null;
}
```

`skipReason` 取值：

- `not_text`
- `converted_to_curves`
- `locked`
- `empty_text`
- `group_depth_exceeded`
- `font_missing`
- `complex_fill`
- `out_of_bounds`
- `text_read_failed`

## 4. 新增命令

### 4.1 `font.list`

读取宿主可用字体，供前端下拉与校验使用。

请求：

```json
{
  "query": "思源",
  "limit": 200,
  "includeStyles": true
}
```

响应：

```json
{
  "total": 12,
  "returned": 12,
  "truncated": false,
  "items": [
    {
      "family": "思源黑体",
      "style": "Regular",
      "fullName": "思源黑体 Regular",
      "postScriptName": "SourceHanSansSC-Regular",
      "isInstalled": true
    }
  ]
}
```

规则：

- `limit` 1–500，默认 200。
- `query` 为可选模糊匹配；空值返回前 `limit` 项。
- 结果做 5 分钟进程内缓存；字体枚举失败返回 `FONT_ENUM_FAILED`，不阻断文本读取。
- `family` 是 `text.replaceFont.targetFont` 的合法取值。

### 4.2 `text.list`

请求：

```json
{
  "scope": "selection",
  "expandGroups": true,
  "includeGeometry": true,
  "includeTextPreview": true,
  "maxItems": 200
}
```

响应：

```json
{
  "scope": "selection",
  "documentUnit": "cdrInch",
  "pageIndex": 1,
  "total": 1,
  "returned": 1,
  "truncated": false,
  "items": [
    {
      "staticId": 4,
      "pageIndex": 1,
      "name": "DESIGN_STUDIO_POC_173459",
      "kind": "artistic",
      "fontFamily": "Arial",
      "fontStyle": "Regular",
      "fontSize": 24.0,
      "textPreview": "Hello",
      "charCount": 5,
      "fill": { "kind": "uniform", "hex": "#000000" },
      "bounds": { "x": 1.0, "y": 1.0, "width": 2.0, "height": 1.0 },
      "rotation": 0.0,
      "locked": false,
      "skipReason": null
    }
  ]
}
```

规则：

- `scope=selection` 且无选区 → `NO_SELECTION`。
- `scope=page` 只读活动页，不遍历其他页。
- `expandGroups=true` 时递归展开群组；深度超过 3 的文本标记 `group_depth_exceeded`。
- 已转曲对象不是文本：`kind=unknown`、`skipReason=converted_to_curves`。
- `bounds` 和 `fontSize` 使用文档单位/点；UI 负责显示换算。

### 4.3 `text.replaceFont`

请求：

```json
{
  "scope": "selection",
  "sourceFont": "Arial",
  "targetFont": "思源黑体",
  "targetStyle": "Regular",
  "includeArtistic": true,
  "includeParagraph": true,
  "expandGroups": true,
  "maxItems": 200
}
```

响应：

```json
{
  "operationId": "text-20261119-001",
  "total": 2,
  "changed": 1,
  "skipped": 1,
  "failed": 0,
  "items": [
    {
      "staticId": 4,
      "status": "changed",
      "reason": null,
      "fromFont": "Arial",
      "toFont": "思源黑体"
    },
    {
      "staticId": 9,
      "status": "skipped",
      "reason": "converted_to_curves"
    }
  ]
}
```

规则：

- `targetFont` 必填，长度 ≤ 128；先校验字体存在，失败直接 `FONT_NOT_FOUND`，**不进入任何修改**。
- `sourceFont` 可选；为空表示替换范围内全部文本。
- `targetStyle` 可选；省略时尽量保留原字体样式，无法保留则使用目标字体默认样式。
- 字体名大小写不敏感、去除首尾空格。
- 所有修改包在一个 CommandGroup；整体成功才 `EndCommandGroup`。
- 修改过程中若宿主异常，返回 `PARTIAL_COMMIT` 并提示用户立即 `Ctrl+Z`；不伪装成功。

### 4.4 `text.fitSize`

请求：

```json
{
  "scope": "selection",
  "containerShapeId": 4,
  "unit": "mm",
  "padding": { "left": 1, "right": 1, "top": 1, "bottom": 1 },
  "minFontSize": 4,
  "maxFontSize": 200,
  "includeArtistic": true,
  "includeParagraph": true,
  "expandGroups": true,
  "maxItems": 100
}
```

响应：

```json
{
  "operationId": "text-20261119-002",
  "total": 1,
  "changed": 1,
  "skipped": 0,
  "failed": 0,
  "items": [
    {
      "staticId": 4,
      "status": "changed",
      "beforeFontSize": 24.0,
      "afterFontSize": 18.5,
      "beforeBounds": { "x": 1.0, "y": 1.0, "width": 2.0, "height": 1.0 },
      "afterBounds": { "x": 1.05, "y": 1.05, "width": 1.9, "height": 0.9 },
      "fits": true,
      "reason": null
    }
  ]
}
```

规则：

- `unit` 固定为 `"mm"`（毫米）；`width`、`height`、`padding` 全部按毫米输入，宿主按 `document.Unit` 自动换算，不改变文档单位。
- `containerShapeId` 与 `width/height` 二选一；有 container 时以容器 bounds 为准，忽略 width/height。
- `padding` 使用毫米，默认 1mm；只影响可用内容框。
- `minFontSize` 默认 4，`maxFontSize` 默认 200，必须 `min < max`。
- 算法：在 min/max 之间二分字号，最多 8 次，每次测量文本 `SizeWidth/SizeHeight`；不横向拉伸、不压扁文字。
- 最小字号仍超出内容框 → `status=failed`、`reason=out_of_bounds`；不回滚其他已成功项，但整个命令组仍在最后统一提交/回滚（实现需保证）。
- 只改字号，不改字距、行距、旋转；段落文本的换行保持原样。

### 4.5 `text.setFillColor`

请求：

```json
{
  "scope": "selection",
  "color": "#FF6600",
  "includeArtistic": true,
  "includeParagraph": true,
  "expandGroups": true,
  "maxItems": 200
}
```

响应：

```json
{
  "operationId": "text-20261119-003",
  "total": 2,
  "changed": 2,
  "skipped": 0,
  "failed": 0,
  "items": [
    { "staticId": 4, "status": "changed", "reason": null },
    { "staticId": 9, "status": "changed", "reason": null }
  ]
}
```

规则：

- 只接受 `#RRGGBB`，不接受简写、颜色名、alpha；非法格式返回 `INVALID_COLOR`。
- 只处理文本对象；`complex` 填充对象跳过，`reason=complex_fill`。
- 文档为 CMYK 时由宿主转换为 CMYK；响应追加 `colorShift`（布尔）提示色差。
- 只改填充，不改轮廓、阴影、透明度。

## 5. 错误码

| Code | 场景 |
|---|---|
| `INVALID_ARGUMENT` | 参数缺失、越界、枚举非法 |
| `INVALID_COLOR` | 颜色不是 `#RRGGBB` |
| `FONT_NOT_FOUND` | 目标字体不存在 |
| `FONT_ENUM_FAILED` | 字体枚举失败 |
| `NO_DOCUMENT` | 无活动文档 |
| `NO_SELECTION` | `scope=selection` 但无选区 |
| `TEXT_NOT_FOUND` | 范围内没有可处理文本 |
| `CONTAINER_NOT_FOUND` | `containerShapeId` 不存在 |
| `SHAPE_LOCKED` | 对象被锁定且未允许跳过 |
| `LIMIT_EXCEEDED` | 候选数量超过上限 |
| `PARTIAL_COMMIT` | 已部分写入，需要用户撤销 |
| `HOST_TIMEOUT` / `HOST_BUSY` | 宿主调度超时/队列满 |
| `COMMAND_NOT_ALLOWED` | 未注册命令 |
| `SESSION_MISMATCH` | 会话不一致 |

## 6. 实现落点（评审通过后）

| 层 | 文件 | 内容 |
|---|---|---|
| 契约 | `Bridge/BridgeContracts.cs` | 新增 `TextItem`、`TextListResult`、`TextMutationResult`、`FontInfo`、`FontListResult` |
| 校验 | `Bridge/BridgeJson.cs` | `RequiredString`、`OptionalString`、`RequiredEnum`、`OptionalInt`、`RequiredColor` |
| 路由 | `Bridge/BridgeRouter.cs` | 注册 `font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor`；`bridge.hello` capabilities 追加 |
| 宿主 | `Host/CdrHostAdapter.cs` | `ListTexts`、`ReplaceFont`、`FitTextSize`、`SetTextFill`、`ListFonts` |
| 文本工具 | `Host/TextCollector.cs`（新增） | 选区/页面遍历、群组展开、转曲/锁定/空文本过滤 |
| 文本写操作 | `Host/TextOperations.cs`（新增） | 字体替换、字号二分拟合、填充色应用、CommandGroup 包裹 |
| UI | `UI/app.js` + `UI/index.html` | 文本 Tab、字体下拉、批量操作、结果/日志；文本命令用 65s 超时 |

## 7. 待确认项

1. `scope=page` 是否包含群组内文本？草案：包含，深度 3。
2. 字体替换是否允许 `targetStyle` 省略后由宿主自动选样式？草案：允许，保留原样式优先。
3. 字号拟合是否接受“容器对象”作为唯一输入？草案：接受；`containerShapeId` 优先于 `width/height`。
4. CMYK 文档颜色是否接受转换色差？草案：接受，返回 `colorShift` 标记。
5. 页面批量写操作上限 200：已锁定为**严格拒绝**（策略 D26），不做自动分批；返回 `LIMIT_EXCEEDED`，由用户缩小选区或后续显式批次工具处理。
