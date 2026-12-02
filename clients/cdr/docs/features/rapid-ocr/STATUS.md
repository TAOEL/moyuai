# 状态

## 当前结论

`RapidOCR` 已作为 `AI 智能文字识别` 的可选本地 OCR 引擎接入。当前生产边界是行级文字识别与美术字原位写回；段落文本、表格结构和区域识别原位写回仍未开放。

## 生命周期矩阵

| 项目 | 状态 | 证据 |
|---|---|---|
| 本地 OCR 引擎选择 | 已实现 | 设置页可选择 `本地 OCR`，运行时使用 `OcrEngineOptions.RapidOcr`。 |
| Worker 路径解析 | 已实现 | 运行时优先解析插件目录 `Assets/RapidOCR`。 |
| Worker JSON 解析 | 已测试 | `RapidOcrPayloadParserKeepsPolygonAndImageSize`。 |
| polygon 坐标映射 | 已测试 | `PolygonPlacementMapsPixelCoordinatesToDocumentCoordinates`。 |
| 美术字行级写回 | 已实现 | `InsertRecognizedTextLayoutAsync` 创建多行 `CreateArtisticText`。 |
| 写回后选中新对象 | 已测试 | `InsertRecognizedTextLayoutSelectsGeneratedShapes`。 |
| 删除原图时机 | 已实现 | 只有 `created > 0` 后才删除原选区。 |
| 字号无拉伸校准 | 已测试 | `RecognizedTextHeightUsesMillimeterPointConversion`，写回仅调整字号。 |
| 区域识别原位写回 | 未实现 | 当前区域识别仅提取文字，不携带 CDR 文档区域坐标。 |
| 段落文本写回 | 未实现 | UI 保持禁用态。 |
| 表格结构写回 | 未实现 | UI 保持禁用态。 |

## 下一个可交付切片

1. 先补 `区域识别` 的文档坐标采集，再谈区域原位写回。
2. 段落文本需要行聚类契约。
3. 表格需要单元格结构契约，不能用普通 OCR 行伪装。
