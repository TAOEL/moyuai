# 批量导出契约

全局 action 说明见 [Bridge API 总契约](../../BRIDGE_API_CONTRACT.md)。

## Actions

- `batchExport`
- `batchExportReadDocumentInfo`

## `batchExport` Payload

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `mode` | string | `selection` | `selection` 或 `page`。 |
| `subMode` | string | `whole` | `whole`、`group`、`all`。 |
| `range` | string | 由 `mode` 推断 | 兼容字段：`Selection`、`Document`。 |
| `format` | string | `PNG` | `JPG`、`PNG`、`TIF`、`PSD`、`PDF`、`SVG`。 |
| `outputFolder` | string | 必填 | 输出目录，Core 会尝试创建。 |
| `pageFrom` | number/null | null | 页面模式起始页，仅支持 `1-999` 整数。 |
| `pageTo` | number/null | null | 页面模式结束页，仅支持 `1-999` 整数。 |
| `openFolderAfterExport` | boolean | `true` | 完成后打开输出目录。 |
| `customer` | string | `""` | 命名字段。 |
| `craft` | string | `""` | 命名字段，最长 32 字符，不允许 Windows 文件名非法字符。 |
| `spec` | string | `""` | 兼容旧 payload；当前规格命名不读取该字段，而是在导出时自动取当前导出对象或页面尺寸。 |
| `unit` | string | `mm` | 规格命名单元：`mm`、`cm`、`m`、`px`。未知值归一为 `mm`。 |
| `quantity` | string | `""` | 命名字段。 |
| `quantityUnit` | string | `""` | 数量单位。 |
| `namingParts` | string[] | `["sequence"]` | 命名项按用户拖拽后的视觉顺序传入，支持空数组和 `customer/craft/spec/quantity/date/sequence`；未显式包含 `sequence` 时导出端自动在末尾补导出目标序号。 |
| `joiner` | string | `_` | 命名连接符。 |
| `dpi` | number/string/null | null | null、空、`自动` 或 `Auto` 表示自动；手动值仅支持 `1-99999` 整数。 |
| `colorMode` | string | `Auto` | `Auto`、`RGB`、`CMYK`、`Gray`。 |
| `scale` | string/number | `1` | 倍率数值，支持正数和小数，兼容 `1x/2x`。 |
| `scaleUnit` | string | `x` | `x` 表示倍数，`%` 表示百分比；`2 + x` 和 `200 + %` 都表示 2 倍。 |
| `includeBleed` | boolean | `false` | 已废弃兼容字段；当前批量导出忽略该字段，WPF 面板不再发送。 |
| `transparentBackground` | boolean | `true` | 透明背景。 |
| `iccProfile` | boolean | `false` | 应用 ICC。 |
| `overprintBlack` | boolean | `false` | 叠印黑色。 |
| `lzwCompression` | boolean | `false` | LZW 压缩。 |
| `smoothEdges` | boolean | `false` | 光滑边缘。 |

## 规格命名规则

- `spec` 命名片段以当前导出目标的 CorelDRAW 尺寸为准。
- 选中/页面的整体、群组、所有六种模式都按当前目标尺寸生成。
- 规格命名先以毫米尺寸乘以导出倍数，再换算为所选单位。
- `px` 使用导出 DPI 换算；自动 DPI 以 300dpi 为基准。
- `includeBleed` 不参与规格命名，也不扩展图片或 PDF 导出边界。

## Success Payload

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `exported` | number | 导出文件数量。 |
| `outputFolder` | string | 输出目录。 |
| `files` | string[] | 导出文件路径。 |

## `batchExportReadDocumentInfo`

Request payload: `{}`。

Success payload:

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `documentName` | string | 当前文档文件名。 |
| `documentNameWithoutExtension` | string | 不含扩展名的文档名。 |
| `documentDirectory` | string | 当前文档所在目录。 |
| `pageCount` | number | 当前文档总页数，页面模式点击“全部”时写入 `pageFrom=1`、`pageTo=pageCount`。 |

## 授权

- `batchExportReadDocumentInfo` 是本地只读免费动作，不受 `module.export.batch` 云授权门限制；无文档时返回 `NO_DOCUMENT`。
- `batchExport` 仍需要在线授权和 `module.export.batch` 权益，不会因为读取文档信息免费而绕过导出授权。

## 错误

- `NO_DOCUMENT`：未打开文档。
- `EMPTY_SELECTION`：选中模式无选区。
- `INVALID_PAYLOAD`：格式、页码、路径等参数无效。
- `COM_EXCEPTION`：CorelDRAW 导出失败或宿主不支持目标格式。
