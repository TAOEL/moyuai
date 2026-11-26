# 横幅批量制作器契约

全局 action 说明见 [Bridge API 总契约](../../BRIDGE_API_CONTRACT.md)。

## Actions

- `bannerBatchMake`

## `bannerBatchMake` Payload

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `rows` | array | 必填 | 横幅生产表数据。 |
| `convertToCurves` | boolean | `true` | 是否默认转曲。 |
| `showNote` | boolean | `false` | 是否在成品页左上角打印规格备注。量产默认关闭。 |
| `cutMarkMm` | number | `10` | 裁切线长度（毫米），范围 `0-100`；为 `0` 时不绘制裁切线。 |
| `exportAfterMake` | boolean | `false` | 制作完成后是否直接导出本次新增页。 |
| `exportFolder` | string | 空 | 导出目录；留空时使用当前文档所在目录。 |
| `exportFormat` | string | `PNG` | 导出格式：`PNG` / `JPG` / `PDF`。 |
| `exportDpi` | number | 空 | 导出分辨率，范围 `36-1200`；留空使用导出模块默认值。 |

### Row

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `content` | string | 主内容，必填。 |
| `direction` | string | `horizontal` / `vertical`，WPF 可传 `横` / `竖`。 |
| `clothColor` | string | 布料色，支持 `#RRGGBB` 和常见中文颜色名；缺省为 `#FF0000`。 |
| `textColor` | string | 字色，支持 `#RRGGBB` 和常见中文颜色名；缺省为 `#FFFFFF`。 |
| `lengthMm` | number/string | 长度，单位毫米，必须大于 0。 |
| `widthMm` | number/string | 布宽，单位毫米，必须大于 0。 |
| `ribbonWidthMm` | number/string | 色带宽，单位毫米，可为 0。 |
| `quantity` | number/string | 数量，范围 `1-999`。 |
| `signature` | string | 可选落款。 |
| `signaturePosition` | string | `left` / `center` / `right`，WPF 可传 `左` / `居中` / `右`。 |
| `style` | string | `default` / `single` / `double`，WPF 可传 `默认` / `单行` / `双行`；`double` 在语义断点处折成两行，未知样式回退 `default`。 |

## Success Payload

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `generated` | number | 生成横幅份数。 |
| `rows` | number | 输入数据行数。 |
| `pages` | number | 新增页面数。 |
| `exported` | number | 本次导出的文件数；未开启导出时为 0。 |
| `exportedFiles` | array | 本次导出的文件完整路径。 |

## Events

- `task.progress`：包含 `action`、`generated`、`total`、`page`。
- `task.completed`：包含 `action`、`generated`、`rows`、`pages`。
- `task.failed`：包含 `action`、`errorCode`、`message`。

## 排版规则

- 主文字同时受「页面可用宽度 = 页宽 × 0.9」和「页面可用高度 = 页高 × 0.68」双约束拟合字号，长内容不会横向溢出。
- 字号拟合最多 6 轮，单轮修正因子限制在 `[0.25, 4.0]`，收敛阈值 3%，字号硬边界 `4-160 pt`。
- 双行样式的主文字可用高度按行数分摊，避免两行内容撑破版面。
- `vertical` 方向在完成拟合与居中后整体旋转 90 度，并再次居中。

## 错误

- `NO_DOCUMENT`：未打开文档。
- `INVALID_PAYLOAD`：空数据、非法尺寸、非法颜色、非法数量、裁切线长度越界或导出 DPI 越界。
- `TASK_CANCELLED`：用户取消。
- `COM_EXCEPTION`：CorelDRAW 绘制或转曲失败。
