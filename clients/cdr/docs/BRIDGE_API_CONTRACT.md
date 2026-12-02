# Moyu.Cdr Bridge API 契约

本文档定义 Moyu.Cdr 内部 Bridge API 契约。它不是 HTTP API、不是 OpenAPI/Swagger，也不代表外部可调用接口；它只约束 Web UI、WPF 原生参数面板与 Core 命令链路之间的 JSON 消息。

## 项目基础信息

| 项目 | 内容 |
| --- | --- |
| 项目名称 | Moyu.Cdr |
| 产品名称 | 企图插件 |
| 当前产品版本 | V1.0 |
| 契约版本 | Bridge Contract V1 |
| 通信方式 | WebView2 message / WPF Native command / JSON DTO |
| 数据格式 | JSON |
| 字符编码 | UTF-8 |
| 时间字段 | Unix time seconds；新增字段优先使用 ISO8601 |
| ID 规范 | `requestId` 必须唯一；推荐 UUID |

## 设计原则

- Bridge 契约版本当前固定为 `1.0`。
- Web UI 和 WPF 面板只发送 JSON 参数，不保存 CorelDRAW COM 对象。
- 所有业务请求必须走：

```text
Panel
  -> RequestDto
  -> BridgeDispatcher
  -> IBridgeCommand
  -> Service
  -> ICorelDocumentAdapter
  -> IComDispatcher
  -> CorelDRAW COM
```

- `src/Shared/Actions.cs` 是 action 名称的代码来源。
- `src/Shared/ErrorCodes.cs` 是错误码的代码来源。
- 本文档是工具参数、响应、事件的人工契约来源；新增工具时必须同步更新。

## 参考文档取舍

本项目不采用完整 JSON-RPC / Electron / 文档树查询式 API。原因：

- Moyu.Cdr 当前不是 Electron 应用，真实宿主是 CorelDRAW + C# Native + WPF + WebView2。
- Web 层不能拥有 `Document`、`Page`、`Layer`、`Shape` 等宿主对象状态。
- `shape.getTree`、`shape.get`、`document.getList` 这类通用查询接口容易诱导 UI 层缓存 COM 状态，和项目红线冲突。
- V1 以“工具命令契约”为主，不建立外部 SDK 或通用文档数据库。

可采纳部分：

- 契约作为工具通信的单一人工事实来源。
- 明确项目元信息、版本策略、错误码、事件、DTO 字段。
- 为未来任务中心、命名规则、配置接口预留边界，但不提前实现。

## 版本兼容策略

- 新增可选字段允许。
- 删除字段禁止，除非进入新的主版本。
- 修改字段类型禁止。
- 修改字段语义禁止。
- 新增 action 必须向后兼容现有 action。
- 废弃 action 至少保留一个主版本，并在本文档标记 `Deprecated`。
- UI 可以忽略未知响应字段；Core 必须忽略未知请求字段，除非该字段会影响安全或 COM 执行。

## 领域模型边界

V1 不定义完整 `DocumentInfo`、`PageInfo`、`LayerInfo`、`ShapeInfo` 查询 API。

允许的数据模型只用于短生命周期快照：

| 模型 | 当前用途 | 边界 |
| --- | --- | --- |
| `SelectionSnapshot` | 选区工具执行前捕获 Shape 标识 | 只在 Core/Host 内部使用，不暴露长期对象引用。 |
| `CorelShapeSnapshot` | 检测和测试场景的对象摘要 | 只包含必要布尔/统计字段，不承诺完整文档树。 |
| `BatchExportOptions` | 批量导出参数 | 只描述用户选择和输出参数，不持有文档对象。 |
| `BatchLayoutOptions` | 批量排版参数 | 描述数据行、绑定关系、模板快照和排版参数，不持有 COM 对象。 |
| `BatchLayoutBinding` | 批量排版绑定关系 | 只保存字段名、目标类型和短生命周期 ShapeId 快照。 |
| `BannerBatchMakeOptions` | 横幅批量制作参数 | 描述横幅生产表、毫米尺寸、颜色和数量，不持有 COM 对象。 |
| `ConvertTextOptions` | 批量转曲参数 | 只描述处理范围和类型选择。 |

如果未来需要“文档浏览器”或“对象树”，必须另立 `DOMAIN_MODEL.md`，并满足：

- 只返回快照，不返回 COM 引用。
- 每次业务执行前重新解析宿主对象。
- 不允许 Web UI 以缓存 Shape ID 的方式跨文档执行命令。
- 大文档下禁止默认全量读取对象树。

## 通用 RequestDto

```json
{
  "version": "1.0",
  "requestId": "uuid",
  "action": "batchExport",
  "payload": {}
}
```

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `version` | string | 否 | 默认 `1.0`。 |
| `requestId` | string | 是 | 请求唯一 ID，用于匹配响应。 |
| `action` | string | 是 | 命令名称，对应 `Actions.cs`。 |
| `payload` | object | 否 | 参数对象；缺失时 Native 侧归一化为空对象。 |

## 通用 ResponseDto

```json
{
  "version": "1.0",
  "requestId": "uuid",
  "success": true,
  "errorCode": null,
  "message": "",
  "payload": {}
}
```

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `success` | boolean | 是否执行成功。 |
| `errorCode` | string/null | 失败时必须提供标准错误码。 |
| `message` | string | 面向 UI 的简短说明；详细原因写日志。 |
| `payload` | object | 成功或检测结果数据。 |

## 通用 EventDto

```json
{
  "event": "task.completed",
  "timestamp": 1716600000,
  "payload": {}
}
```

当前标准事件：

| 事件 | 用途 |
| --- | --- |
| `task.progress` | 长任务进度。 |
| `task.completed` | 任务完成。 |
| `task.failed` | 任务失败。 |
| `plugin.stateChanged` | 插件状态变化。 |
| `plugin.recovery` | 恢复流程事件。 |
| `host.documentChanged` | CorelDRAW 文档变化。 |
| `host.selectionChanged` | CorelDRAW 选区变化。 |

## 标准错误码

| 错误码 | 说明 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `EMPTY_SELECTION` | 当前没有有效选区。 |
| `INVALID_PAYLOAD` | 参数非法。 |
| `WEBVIEW_NOT_READY` | WebView2 或原生桥未就绪。 |
| `COM_EXCEPTION` | CorelDRAW COM 调用异常。 |
| `TASK_CANCELLED` | 任务取消或超时。 |
| `STATE_FORBIDDEN` | 当前插件状态不允许执行业务命令。 |
| `OCR_UNAVAILABLE` | 本地 OCR 引擎未安装、不可用、超时或返回无效结果。 |
| `CLOUD_NOT_CONFIGURED` | 云授权客户端未初始化；业务命令一律拒绝。 |
| `COMMAND_NOT_ALLOWED` | 命令未在授权策略中登记；按默认拒绝处理。 |
| `ONLINE_REQUIRED` | 未登录、未激活，或设备/授权凭证失效。 |
| `ENTITLEMENT_REQUIRED` | 已登录，但当前授权不含该工具所需权益。 |
| `CLOUD_UNAVAILABLE` | 联网授权校验失败；离线不可用。 |
| `UNKNOWN_ERROR` | 未知异常。 |

## 公共运行时检测

### `detectToolRuntime`

用于工具按钮或参数面板执行前的轻量可用性检测。

Request payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `targetAction` | string | 目标工具 action。 |
| `mode` | string | 目标工具模式；按工具解释。 |
| `width` | number/null | 尺寸规整检测参数。 |
| `height` | number/null | 尺寸规整检测参数。 |
| `outlineWidth` | number/null | 尺寸规整检测参数。 |
| `confirmed` | boolean | 冗余清理确认状态。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `runtimeState` | string | `NoDocument`、`EmptyDocument`、`NoSelection`、`NoTargetObject`、`Ready`、`Error` 等。 |
| `errorCode` | string/null | 对应错误码。 |
| `message` | string | 简短状态说明。 |
| `selectionCount` | number/null | 可解析选区数量。 |

## 云账号与授权

授权门位于 `BridgeDispatcher`，在插件状态机和业务命令之前执行；被拒请求不会进入 `Busy`，也不会触碰 CorelDRAW 文档。

- 免费动作：`echo`、`getState`、`cancelCurrentTask`、`detectToolRuntime`、`cloud.*`、`batchExportReadDocumentInfo`。
- `batchExportReadDocumentInfo` 只读取当前文档名、目录和页数，不碰画布；账号面板和“打开文档目录”必须能在本地授权服务暂不可用时给出准确空态。`batchExport` 本身仍走 `module.export.batch` 授权，不因这条只读命令被绕过。
- 除 `batchExportReadDocumentInfo` 外，其余 20 个业务动作全部要求在线授权，并同时持有 `core.app`、`host.bridge`、`host.cdr` 三项权益。
- 策略中未登记的命令按 `COMMAND_NOT_ALLOWED` 默认拒绝。
- 环境变量 `MOYU_CLOUD_BASE_URL` 可覆盖服务地址；缺省 `http://127.0.0.1:3000`。

### `cloud.login`

Request payload：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `email` | string | 账号邮箱。 |
| `password` | string | 密码。 |

成功后返回账号状态快照。

### `cloud.activate`

Request payload：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `activationCode` | string | 激活码。 |

成功后返回账号状态快照。

### `cloud.status`

无请求 payload；返回最后一次已知状态，并尽力在线刷新。刷新失败不改变响应成功语义，面板据 `licenseActive` 与 `lastError` 展示。

### `cloud.logout`

无请求 payload；清除本地会话和授权，服务端不可达时也必须本地登出。

### `cloud.ensure`

Request payload：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `entitlementKey` | string/null | 可选；指定则额外校验单项权益。 |

### 账号状态快照

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `loggedIn` | boolean | 是否持有登录会话。 |
| `deviceRegistered` | boolean | 设备是否已注册。 |
| `licenseActive` | boolean | 本次在线校验是否通过。 |
| `email` | string/null | 账号邮箱。 |
| `deviceId` | string/null | 设备 ID。 |
| `licenseId` | string/null | 授权 ID。 |
| `licenseExpiresAt` | string/null | 授权到期时间。 |
| `revocationEpoch` | number | 撤销代际。 |
| `entitlements` | array | `[{ key, value }]` 权益列表。 |
| `lastError` | string/null | 最后一次云错误码。 |
| `lastSyncAt` | string/null | 最后一次同步时间。 |
| `onlineVerifiedAt` | string/null | 最后一次在线校验时间。 |

## 批量转曲

### `convertText`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `range` | string | `Selection` | `Selection`、`CurrentPage`、`Document`。 |
| `includeHidden` | boolean | `false` | 是否包含隐藏对象。 |
| `includeText` | boolean | `true` | 是否处理文字。 |
| `includeOutline` | boolean | `true` | 是否处理轮廓对象；匹配非文本对象且 `Outline.Width > 0.001`，带描边对象优先归入轮廓。 |
| `includeShape` | boolean | `false` | 是否处理预设形状；仅匹配无有效描边的 `1/2/4/19/21/26`。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `converted` | number | 成功处理数量。 |
| `skipped` | number | 跳过数量。 |
| `total` | number | 已处理总量。 |
| `textCount` | number | 内部统计：文字目标数量。 |
| `outlineCount` | number | 内部统计：轮廓目标数量。 |
| `shapeCount` | number | 内部统计：形状目标数量。 |

Events:

- `task.progress`
- `task.completed`
- `task.failed`

UI 可见状态保持极简：成功显示 `转曲完成`，未打开文档显示 `未打开文档`，其它细节写日志。

### `detectConvertText`

历史/诊断能力。批量转曲主 UI 不应依赖它做实时扫描；大型文档场景禁止为了显示数量而持续遍历对象树。

## 批量导出

功能级展开契约见 [批量导出契约](features/batch-export/CONTRACT.md)。全局契约记录 Bridge 边界、核心 payload 和错误码。

### `batchExportReadDocumentInfo`

读取当前 CorelDRAW 文档信息，供 WPF 端“路径获取”和“客户取值”使用。

Request payload: `{}`。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `documentName` | string | 当前文档文件名。 |
| `documentNameWithoutExtension` | string | 不含扩展名的文档名。 |
| `documentDirectory` | string | 当前文档所在目录。 |
| `pageCount` | number | 当前文档总页数，供页范围“全部”写入 `1-pageCount`。 |

失败：

- `NO_DOCUMENT`：当前没有打开 CorelDRAW 文档。
- `COM_EXCEPTION`：读取文档信息失败。

### `batchExport`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `range` | string | 从 `mode` 推断 | `Selection`、`CurrentPage`、`Document`。 |
| `mode` | string | `selection` | `selection` 或 `page`。 |
| `subMode` | string | `whole` | `whole`、`group`、`all`。 |
| `format` | string | `PNG` | `JPG`、`PNG`、`TIF`、`TIFF`、`PSD`、`PDF`、`SVG`；`WEBP` 仅兼容旧 payload。 |
| `outputFolder` | string | 必填 | 输出目录，Core 会尝试创建。 |
| `pageFrom` | number/null | null | 文档按页导出起始页，仅支持 `1-999` 的整数。 |
| `pageTo` | number/null | null | 文档按页导出结束页，仅支持 `1-999` 的整数。 |
| `separatePages` | boolean | `false` | 兼容字段；新链路由 `mode/subMode` 决定拆分。 |
| `openFolderAfterExport` | boolean | `true` | 完成后是否打开输出目录。 |
| `customer` | string | `""` | 命名字段。 |
| `craft` | string | `""` | 命名字段。 |
| `spec` | string | `""` | 命名字段。 |
| `quantity` | string/number/null | `""` | 命名字段。 |
| `quantityUnit` | string | `""` | 数量单位。 |
| `namingParts` | string[] | `["sequence"]` | 命名项按用户拖拽后的视觉顺序传入，支持空数组和 `customer/craft/spec/quantity/date/sequence`；未显式包含 `sequence` 时导出端自动在末尾补导出目标序号，不使用文档名兜底或 `_p001`。 |
| `joiner` | string | `_` | 命名连接符。 |
| `dpi` | number/string/null | null | null、空、`自动` 或 `Auto` 为自动；手动值仅支持 `1-99999` 整数。 |
| `colorMode` | string | `Auto` | `Auto`、`RGB`、`CMYK`、`Gray`。 |
| `scale` | string/number | `1` | 倍率数值，仅支持 `1-99999` 整数；旧 `1x/2x` 会兼容解析。 |
| `scaleUnit` | string | `x` | `x` 表示倍数，`%` 表示百分比；如 `2 + x` 为 2 倍，`200 + %` 也为 2 倍。 |
| `includeBleed` | boolean | `false` | 已废弃兼容字段；当前批量导出会忽略该字段，不再设置 PDF 出血。 |
| `transparentBackground` | boolean | `true` | 透明背景。 |
| `iccProfile` | boolean | `false` | 应用 ICC。 |
| `overprintBlack` | boolean | `false` | 黑色叠印。 |
| `lzwCompression` | boolean | `false` | LZW 压缩。 |
| `smoothEdges` | boolean | `false` | 光滑处理。 |
| `naming` | string | ignored | Web 预览预留字段，V1 Core 接收但不使用。 |
| `unit` | string | ignored | Web 预览预留字段，V1 Core 接收但不使用。 |
| `namingParams` | object | ignored | Web 预览预留字段，V1 Core 接收但不使用。 |

导出模式语义：

| mode | subMode | 语义 |
| --- | --- | --- |
| `selection` | `whole` | 当前选区整体导出为一个文件。 |
| `selection` | `group` | 当前选区中的顶层群组各导出一个文件。 |
| `selection` | `all` | 当前选区中的顶层对象各导出一个文件，群组作为一个对象。 |
| `page` | `whole` | 指定页范围内每页导出一个文件。 |
| `page` | `group` | 指定页范围内每页顶层群组各导出一个文件。 |
| `page` | `all` | 指定页范围内每页顶层对象各导出一个文件，群组作为一个对象。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `exported` | number | 导出文件数量。 |
| `outputFolder` | string | 输出目录。 |
| `files` | string[] | 导出文件路径列表。 |

Events:

- `task.progress`
- `task.completed`
- `task.failed`

导出实现约束：

- PDF 必须走 CorelDRAW `PDFSettings + PublishToPDF`。
- PNG/JPG/TIF/PSD/SVG/WEBP 走 `Export/ExportEx`，并以 best-effort 传入 CorelDRAW 导出结构参数。
- PSD/SVG 如果当前 CorelDRAW v26 filter 不可用，返回明确导出失败，不静默成功。
- `includeBleed` 已废弃：图片和 PDF 导出都不再通过该字段扩展边界或设置出血。
- 失败原因写日志；UI 状态栏只显示短反馈。

## 批量排版

功能级展开契约见 [批量排版契约](features/batch-layout/CONTRACT.md)。全局契约只记录 Bridge 边界、核心 payload 和错误码。

### `batchLayoutBindSelection`

在 CorelDRAW 中选中模板里的可变对象后，把当前选区绑定到某个表头字段。

Request payload:

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `field` | string | 是 | 表头字段名。 |
| `targetType` | string | 是 | `text` 或 `image`。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `field` | string | 绑定字段。 |
| `targetType` | string | `text` 或 `image`。 |
| `selectionCount` | number | 当前绑定选区对象数量。 |
| `shapeIds` | number[] | 当前绑定对象的 ShapeId 快照。 |

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `EMPTY_SELECTION` | 当前没有选中要绑定的对象。 |
| `INVALID_PAYLOAD` | 字段为空或绑定类型不支持。 |
| `COM_EXCEPTION` | CorelDRAW 绑定操作失败。 |

边界：

- 文本绑定要求当前选区为文本对象。
- 图片绑定允许单个 PowerClip 框架 / 容器、矩形、曲线、形状、位图等稳定占位对象；连接线、文本、多选和群组不支持。
- UI 只保存返回的 `shapeIds`，不保存 Shape COM 对象。

### `batchLayoutCaptureTemplate`

框选整个需要排版的母版区域后，捕获模板选区快照。

Request payload: 空对象。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `templateShapeIds` | number[] | 模板对象 ShapeId 快照。 |
| `selectionCount` | number | 模板对象数量。 |

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `EMPTY_SELECTION` | 当前没有框选模板区域。 |

边界：

- 只保存 ShapeId 快照，不长期持有 COM 对象。
- 执行排版时必须基于 `templateShapeIds` 重新解析模板对象，不依赖执行按钮点击时的当前实时选区。

### `batchLayout`

根据已导入数据、字段绑定和模板快照生成批量排版。

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `perRow` | number | `3` | 每行固定排多少个版面；页面宽度不限制该数量。 |
| `pageMargin` | number | `0` | 页边距，单位 mm。 |
| `horizontalSpacing` | number | `0` | 水平间距，单位 mm。 |
| `verticalSpacing` | number | `0` | 垂直间距，单位 mm。 |
| `imageFit` | string | `fill` | `fill`、`fit`、`stretch`、`center`；兼容 `contain` / `cover`。 |
| `autoPage` | boolean | `false` | 是否自动分页；开启后按网格行和页面高度分页，不改变 `perRow`。 |
| `autoPageStartPage` | number | `2` | 自动分页起始页。 |
| `groupLayouts` | boolean | `true` | 生成后的单条版面是否设为群组。 |
| `skipFirstRow` | boolean | `true` | 是否跳过导入源首行 / 表头行参与排版；WPF 会据此决定 payload 是否包含表头行，Core 只按 `rows` 执行。 |
| `dataSource` | string | `excel` | `excel`、`paste`；旧 `manual` 兼容值仍可接收。 |
| `hasTemplate` | boolean | `false` | 兼容字段；执行判断以 `templateShapeIds` 为准。 |
| `templateShapeIds` | number[] | `[]` | `batchLayoutCaptureTemplate` 返回的模板快照。 |
| `bindings` | object[] | `[]` | 字段绑定列表。 |
| `rows` | object[] | `[]` | 待排版数据行。 |

`bindings[]`:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `field` | string | 表头字段名。 |
| `targetType` | string | `text` 或 `image`。 |
| `shapeIds` | number[] | 被绑定对象 ShapeId。 |

`rows[]`:

- 每一项是字段名到字符串值的字典。
- 图片字段值必须是本机完整图片路径。
- 空值按空字符串处理。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `arranged` | number | 成功排版数量。 |
| `rows` | number | 输入数据行数量。 |
| `pages` | number | 本次使用或新增页面数量。 |

Failure payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `missingImagePaths` | object[] | 图片绑定列中不存在的本机路径列表；仅在图片路径校验失败时返回。 |

`missingImagePaths[]`:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `rowIndex` | number | 1-based 数据行序号。 |
| `field` | string | 图片绑定字段名。 |
| `path` | string | 不存在的本机图片路径。 |

Events:

- `task.progress`：payload 包含 `action=batchLayout`、`arranged`、`rows`、`pages`、`percent`，用于 WPF 原生参数面板更新执行进度条。
- `task.completed`：payload 包含 `action=batchLayout`、`arranged`、`rows`、`pages`。
- `task.failed`：payload 包含 `action=batchLayout`、`errorCode`、`message`。

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `INVALID_PAYLOAD` | 参数、数据、绑定或模板字段不合法。 |
| `EMPTY_SELECTION` | 模板快照不可解析或已失效。 |
| `TASK_CANCELLED` | 用户取消或任务超时。 |
| `COM_EXCEPTION` | CorelDRAW 批量排版操作失败。 |

校验规则：

- `perRow` 必须在 `1..24`。
- `pageMargin`、`horizontalSpacing`、`verticalSpacing` 不能为负数，不能超过 `1000`。
- `autoPageStartPage` 必须在 `1..999`。
- `rows` 至少一行。
- `templateShapeIds` 至少一个。
- `bindings` 至少一个。
- 每个绑定必须有 `field`、`targetType` 和非空 `shapeIds`。
- 同一个 `ShapeId` 只能出现在一个绑定项内；WPF 面板重绑同一对象时以最后一次绑定为准，并移除旧字段绑定。
- 图片绑定只能绑定一个受支持的非文本占位对象。
- 图片绑定列中的本机完整路径必须存在；不存在时返回 `INVALID_PAYLOAD` 和 `missingImagePaths`，不进入 CorelDRAW COM 排版。
- 非图片绑定对象必须包含在模板快照内。
- 绑定字段必须存在于已导入数据行。

图片适配：

| UI 文案 | payload | 说明 |
| --- | --- | --- |
| 填充 | `fill` | 等比填满并裁切。 |
| 适应 | `fit` | 等比完整显示。 |
| 拉伸 | `stretch` | 非等比拉伸铺满。 |
| 居中 | `center` | 居中放置。 |

实现边界：

- Web/WPF 只发送 JSON 参数，不保存 COM 对象。
- `templateShapeIds` 和绑定 `shapeIds` 只作为短生命周期快照。
- 执行前必须重新解析 ShapeId；不可解析时失败，不静默改用错误对象。
- 图片路径只读取本机文件，不下载远程资源。
- `perRow` 决定每行固定列数，页面宽度不得压缩每行数量；自动分页只根据网格行、页面高度、页边距、模板高度和垂直间距决定是否新增页面。

## 横幅批量制作器

功能级展开契约见 [横幅批量制作器契约](features/banner-batch-maker/CONTRACT.md)。全局契约只记录 Bridge 边界、核心 payload 和错误码。

### `bannerBatchMake`

根据生产表数据，在当前 CorelDRAW 活动文档中为每份横幅追加新页并生成生产稿。

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `rows` | object[] | 必填 | 横幅生产表数据。 |
| `convertToCurves` | boolean | `true` | 是否默认把文字转曲。 |

`rows[]`:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `content` | string | 主内容，必填。 |
| `direction` | string | `horizontal` / `vertical`，WPF 可传 `横` / `竖`。 |
| `clothColor` | string | 布料色，支持 `#RRGGBB` 和常见中文颜色名。 |
| `textColor` | string | 字色，支持 `#RRGGBB` 和常见中文颜色名。 |
| `lengthMm` | number/string | 长度，单位毫米。 |
| `widthMm` | number/string | 布宽，单位毫米。 |
| `ribbonWidthMm` | number/string | 色带宽，单位毫米，可为 0。 |
| `quantity` | number/string | 数量，范围 `1..999`。 |
| `signature` | string | 可选落款。 |
| `signaturePosition` | string | `left` / `center` / `right`，WPF 可传 `左` / `居中` / `右`。 |
| `style` | string | 首版保留字段，未知值回退默认样式。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `generated` | number | 已生成横幅份数。 |
| `rows` | number | 输入数据行数。 |
| `pages` | number | 新增页面数。 |

Events:

- `task.progress`：payload 包含 `action=bannerBatchMake`、`generated`、`total`、`page`。
- `task.completed`：payload 包含 `action=bannerBatchMake`、`generated`、`rows`、`pages`。
- `task.failed`：payload 包含 `action=bannerBatchMake`、`errorCode`、`message`。

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `INVALID_PAYLOAD` | 空数据、非法尺寸、非法颜色或非法数量。 |
| `TASK_CANCELLED` | 用户取消或任务超时。 |
| `COM_EXCEPTION` | CorelDRAW 横幅生成或转曲失败。 |

实现边界：

- Web/WPF 只发送 JSON 参数，不保存 COM 对象。
- 执行目标只允许当前活动文档；不会自动新建文档。
- Host adapter 必须在一个 CorelDRAW command group 内完成本次生成。
- 首版不做 PLT 拼接、X4 另存或直接批量导出文件。

## 一键居中

### `centerObjects`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `mode` | string | `group` | `group`、`individual`、`page`。`page` 模式要求只选中一个对象。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `centered` | number | 已处理对象数量。 |

Events:

- `task.completed`
- `task.failed`

## 尺寸规整

### `normalizeSize`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `width` | number/null | null | 目标宽度，必须大于 0。 |
| `height` | number/null | null | 目标高度，必须大于 0。 |
| `outlineWidth` | number/null | null | 描边宽度，必须大于等于 0。 |
| `lockRatio` | boolean | `false` | 是否等比例锁定。 |

至少提供 `width`、`height`、`outlineWidth` 其中之一。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `normalized` | number | 已处理对象数量。 |

Events:

- `task.completed`
- `task.failed`

## 冗余清理

### `cleanupRedundant`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `confirmed` | boolean | `false` | 必须为 `true`，避免误清理。 |

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `removed` | number | 已清理数量。 |

Events:

- `task.completed`
- `task.failed`

## 取消当前任务

### `cancelCurrentTask`

用于取消当前正在执行的业务任务。UI 不直接终止线程，不直接访问 COM。

Request payload: 空对象。

Response: 标准 `ResponseDto`。

## 未来预留边界

以下能力当前不作为 V1 Bridge API：

| 能力 | 当前状态 | 说明 |
| --- | --- | --- |
| 任务中心 `task.create/start/progress` | 预留 | 当前工具仍是单次命令模型；等批量文件处理或后台队列出现后再设计。 |
| 通用文档 API `document.get/page.get/shape.getTree` | 不采纳 V1 | 容易突破 COM 安全边界；需要独立领域模型设计。 |
| 命名 API `naming.generate` | 预留 | 批量导出当前先使用 `customer/craft/joiner`，后续再升级为模板 token。 |
| 配置 API `config.get/save/reset` | 预留 | 当前配置由 Native 配置仓库和偏好设置页面管理。 |
| 外部插件 SDK | 不采纳 V1 | 当前只服务内置工具，不开放第三方调用。 |

## 新增工具契约清单

新增真实工具时必须完成：

1. 在 `src/Shared/Actions.cs` 添加 action 常量。
2. 在 `src/Core/Host` 添加参数或结果模型，复杂 payload 不直接散落在 Service 内。
3. 添加 `IBridgeCommand` 实现。
4. 在 Service 内完成 payload 校验、默认值归一化、错误码映射和事件发布。
5. 如需访问 CorelDRAW，扩展 `ICorelDocumentAdapter`，并在 Host adapter 内走 `IComDispatcher`。
6. 在 `CoreServiceFactory` 注册命令。
7. 更新本文档的 action 契约。
8. 添加或更新单元测试，至少覆盖成功、无文档、非法 payload、COM 失败。
## 字体助手 Action

### `fontManagerReadDocumentFonts`

读取当前 CorelDRAW 文档中可识别文本对象的字体统计。请求 payload 可为空对象；`批量替换字体` 可传入 `range`，用于让源字体列表与替换范围保持一致：

```json
{
  "range": "CurrentPage"
}
```

成功响应 payload：

```json
{
  "fonts": [
    {
      "family": "Arial",
      "count": 2,
      "pageNumbers": [1]
    }
  ],
  "totalFamilies": 1,
  "totalTextCount": 2,
  "range": "CurrentPage"
}
```

`range` 可选值：`Selection`、`CurrentPage`、`Document`。省略时按 `Document` 读取，兼容 `字体助手` 旧调用；`Selection` 会先捕获短生命周期选区快照，不持有 COM 对象。

### `fontManagerReadSelectionText`

读取当前选区中的文本内容，用于 WPF `字体助手` 的预览文案。请求 payload 为空对象：

```json
{}
```

成功响应 payload：

```json
{
  "text": "示例文字"
}
```

边界：

- 无文档返回 `NoDocument`。
- 无选区、选区失效或选区内无可读取文本返回 `EmptySelection`。
- 只返回字符串快照，不返回任何 CorelDRAW COM 对象引用。
- 多个文本对象按 adapter 遍历顺序用换行拼接。

### `fontManagerApplyFont`

应用目标字体到当前选中，或把当前文档中指定来源字体替换为目标字体。

选中模式 payload：

```json
{
  "range": "Selection",
  "targetFont": "Arial"
}
```

文档替换模式 payload：

```json
{
  "range": "Document",
  "sourceFont": "SimSun",
  "targetFont": "Arial"
}
```

`range=Document` 时 `sourceFont` 必填；`range=Selection` 时 `sourceFont` 可为空。

### `batchReplaceFontCreateDocumentList`

用于 WPF `批量替换字体` 在当前 CorelDRAW 活动页画布生成已用字体清单文本对象。UI 只传递普通字体数据，不持有 `Document`、`Layer`、`Shape` 等 COM 对象。

请求 payload：

```json
{
  "fonts": [
    {
      "family": "Arial",
      "count": 2,
      "pageNumbers": [1, 3]
    }
  ]
}
```

成功响应 payload：

```json
{
  "action": "batchReplaceFontCreateDocumentList",
  "createdShapeCount": 1,
  "totalFamilies": 1
}
```

边界：

- 无文档返回 `NoDocument`。
- 未传入有效字体列表返回 `InvalidPayload`。
- CorelDRAW 创建文本对象失败返回 `ComException`。
- 文本对象由 adapter 在 `IComDispatcher` 内短生命周期创建，执行后立即释放 COM 引用。
