# 批量排版契约

本文档是批量排版功能的展开契约。全局 action 入口仍需同步 `docs/BRIDGE_API_CONTRACT.md`。

## Actions

| Action | 用途 |
| --- | --- |
| `batchLayoutBindSelection` | 绑定当前 CDR 选区到表头字段，类型为文本或图片。 |
| `batchLayoutCaptureTemplate` | 捕获当前 CDR 选区为模板快照。 |
| `batchLayout` | 按数据行、绑定关系和模板快照生成排版。 |

## `batchLayoutBindSelection`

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
| `selectionCount` | number | 本次绑定选区对象数量。 |
| `shapeIds` | number[] | 本次绑定对象快照。 |

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `EMPTY_SELECTION` | 当前没有选中要绑定的对象。 |
| `INVALID_PAYLOAD` | 字段为空或绑定类型不支持。 |
| `COM_EXCEPTION` | 绑定过程中 CorelDRAW 调用失败。 |

## `batchLayoutCaptureTemplate`

Request payload: 空对象。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `templateShapeIds` | number[] | 模板对象快照。 |
| `selectionCount` | number | 模板对象数量。 |

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `EMPTY_SELECTION` | 当前没有框选模板区域。 |

## `batchLayout`

Request payload:

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `perRow` | number | `3` | 每行固定排多少个版面；页面宽度不限制该数量。 |
| `pageMargin` | number | `0` | 页边距，单位 mm。 |
| `horizontalSpacing` | number | `0` | 水平间距，单位 mm。 |
| `verticalSpacing` | number | `0` | 垂直间距，单位 mm。 |
| `imageFit` | string | `fill` | `fill`、`fit`、`stretch`、`center`。兼容 `contain` / `cover`。 |
| `autoPage` | boolean | `false` | 是否自动分页；开启后按网格行和页面高度分页，不改变 `perRow`。 |
| `autoPageStartPage` | number | `2` | 自动分页起始页。 |
| `groupLayouts` | boolean | `true` | 生成后的单条版面是否设为群组。 |
| `skipFirstRow` | boolean | `true` | 是否跳过导入源首行 / 表头行参与排版；WPF 会据此决定 payload 是否包含表头行，Core 只按 `rows` 执行。 |
| `dataSource` | string | `excel` | `excel`、`paste`，旧 `manual` 映射到 `paste`。 |
| `hasTemplate` | boolean | `false` | 兼容字段；执行判断以 `templateShapeIds` 为准。 |
| `templateShapeIds` | number[] | `[]` | 设为模板时捕获的 ShapeId 快照。 |
| `bindings` | object[] | `[]` | 字段绑定列表。 |
| `rows` | object[] | `[]` | 待排版数据行。 |

`bindings[]`:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `field` | string | 表头字段名。 |
| `targetType` | string | `text` 或 `image`。 |
| `shapeIds` | number[] | 被绑定对象 ShapeId。 |

绑定对象规则：

| 绑定类型 | 支持对象 | 不支持对象 | 失败提示 |
| --- | --- | --- | --- |
| `text` | 单个文本对象 | 多选 / 框选、群组、非文本对象、混合选择 | `请选择对象。`、`请选择单个对象。`、`不支持该对象。` 或 `绑定失败。` |
| `image` | 单个非文本图片占位对象：PowerClip 框架 / 容器、矩形、椭圆、曲线、多边形、位图、自定义形状、完美形状 | 多选 / 框选、群组、文本对象、连接线、选择范围对象、效果组、符号、OLE、指南线、HTML / EPS 等复杂对象 | `请选择对象。`、`请选择单个对象。`、`不支持该对象。` 或 `绑定失败。` |

文本和图片绑定当前都刻意收窄为“单个稳定对象”。文本绑定只支持单个文本对象；图片绑定允许单个曲线、PowerClip 框架 / 容器作为图片占位，但避免多选、群组、连接线或复杂对象在后续图片导入、PowerClip 和分组时出现不可控替换结果。用户可见提示保持极简，只说明下一步动作，不解释底层类型细节。

绑定关系必须保持一对一：同一个模板对象 `ShapeId` 只能绑定一个数据列。WPF 面板内再次把同一对象绑定到其他字段时，以最后一次绑定为准，并自动移除该对象原来的字段绑定；Core 执行和运行检测层会拒绝包含重复 `ShapeId` 的 payload。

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

| 事件 | payload |
| --- | --- |
| `task.completed` | `action=batchLayout`、`arranged`、`rows`、`pages` |
| `task.failed` | `action=batchLayout`、`errorCode`、`message` |

校验规则：

- `perRow` 必须在 `1..24`。
- `pageMargin`、`horizontalSpacing`、`verticalSpacing` 不能为负数，不能超过 `1000`。
- `autoPageStartPage` 必须在 `1..999`。
- `rows` 至少一行。
- `templateShapeIds` 至少一个。
- `bindings` 至少一个。
- 每个绑定必须有 `field`、`targetType` 和非空 `shapeIds`。
- 同一个 `ShapeId` 只能出现在一个绑定项内。
- 图片绑定只能绑定一个受支持的非文本占位对象。
- 图片绑定列中的本机完整路径必须存在；不存在时返回 `INVALID_PAYLOAD` 和 `missingImagePaths`，不进入 CorelDRAW COM 排版。
- 非图片绑定对象必须包含在模板快照内。
- 绑定字段必须存在于导入数据行。

排版规则：

- `perRow` 是每行固定列数，具体数量只由参数决定。
- 页面宽度不限制每行数量，版面可以超出页面右侧。
- `pageMargin` 只控制每页第一个版面距页面边缘的起始距离。
- `horizontalSpacing` / `verticalSpacing` 控制网格中相邻版面之间的距离。
- `autoPage = false` 时，所有版面只在当前页按 `perRow` 自动换行生成，不新建页面。
- `autoPage = true` 时，仍按 `perRow` 排列每行；超出当前页可排高度的后续网格行从 `autoPageStartPage` 起继续分页。
- 模板本体归入第一个排版槽位，不额外保留备份；勾选 `跳过首行` 时模板本体使用第一条数据行，取消勾选时模板本体使用表头行，后续复制件按 payload 剩余行顺延。
- `groupLayouts = true` 时，每条生成版面完成后设为群组；关闭时保持原对象结构。

失败：

| 错误码 | 场景 |
| --- | --- |
| `NO_DOCUMENT` | 当前没有打开 CorelDRAW 文档。 |
| `INVALID_PAYLOAD` | 参数、数据、绑定或模板字段不合法。 |
| `EMPTY_SELECTION` | 模板快照不可解析或已失效。 |
| `TASK_CANCELLED` | 用户取消或任务超时。 |
| `COM_EXCEPTION` | CorelDRAW 批量排版操作失败。 |

## 数据源契约

| 数据源 | 解析规则 |
| --- | --- |
| `.xlsx` / `.xls` | 第一行作为表头，后续行为数据。 |
| `.csv` | 自动处理中文编码，避免乱码。 |
| `.tsv` | 制表符优先。 |
| `.txt` | 优先按制表符、逗号等分隔符解析。 |
| 粘贴多行 | 替换或生成多行数据表。 |
| 粘贴单行 / 手动输入 | 追加为一条数据，默认选中新行。 |

导入后默认全选数据行。

## 图片适配契约

| UI 文案 | payload | 说明 |
| --- | --- | --- |
| 填充 | `fill` | 等比填满并裁切。 |
| 适应 | `fit` | 等比完整显示。 |
| 拉伸 | `stretch` | 非等比拉伸铺满。 |
| 居中 | `center` | 居中放置。 |

兼容值：

- `cover` 可视为 `fill`。
- `contain` 可视为 `fit`。

## 安全边界

- Web/WPF 只发送 JSON 参数。
- 不把 COM 对象放入 payload。
- `templateShapeIds` 和绑定 `shapeIds` 只作为短生命周期快照。
- 执行前必须重新解析 ShapeId。
- ShapeId 不可解析时必须失败，不静默改用错误对象。
- 图片路径只读取本机文件，不下载远程资源。
