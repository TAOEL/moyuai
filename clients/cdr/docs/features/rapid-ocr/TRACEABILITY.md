# 追踪矩阵

## 需求到证据

| 需求 | 当前状态 | 实现入口 | 自动化证据 | 宿主证据 |
|---|---|---|---|---|
| 可在设置中切换 `AI 视觉 OCR / 本地 OCR` | 已实现 | `SmartTranslatePanel.cs` | `SmartTranslateUiContractTests` 覆盖 RapidOCR 设置入口 | 待用户真实宿主复验 |
| 本地 OCR 使用内置 Worker，不进入模型池 | 已实现 | `RapidOcrProcessClient.cs`、`CoreServiceFactory.cs` | `RapidOcrRuntimeResolverPrefersPluginAssemblyDirectoryOverHostBaseDirectory` | CDRv25 部署包含 `Assets/RapidOCR` |
| Worker 返回文字、置信度、图像尺寸和 polygon | 已实现 | `RapidOcrProcessClient.ParseResult` | `RapidOcrPayloadParserKeepsPolygonAndImageSize` | 待样图复验 |
| 空文本和无效框不写回 | 已实现 | `RapidOcrProcessClient.ParseResult` | `RapidOcrPayloadParserSkipsEmptyOrInvalidLines` | 待样图复验 |
| 选中图片按原位生成多行可编辑美术字 | 已实现 | `SmartTranslateService.InsertTextAsync`、`InsertRecognizedTextLayoutAsync` | `PolygonPlacementMapsPixelCoordinatesToDocumentCoordinates` | 待 CDRv25 样图复验 |
| 写回后自动选中本次生成对象 | 已实现 | `DynamicCorelDocumentAdapter.cs`、`TypedCorelDocumentAdapter.cs` | `InsertRecognizedTextLayoutSelectsGeneratedShapes` | 待 CDRv25 手测 |
| 文字不通过拉伸变形 | 已实现 | `TryFitRecognizedTextFontSize` | `RecognizedTextHeightUsesMillimeterPointConversion` | 待样图复验 |
| 删除原图只在生成成功后执行 | 已实现 | `InsertRecognizedTextLayoutAsync` | 代码路径：`created > 0 && deleteOriginal` | 待 CDRv25 手测 |
| 区域识别也原位写回 | 未实现 | 无 | 无 | 无 |
| 段落文本写回 | 未实现 | UI 禁用 | 无 | 无 |
| 表格结构写回 | 未实现 | UI 禁用 | 无 | 无 |

## 下一轮验收样例

| 样例 | 目的 |
|---|---|
| 单张多行中文图片 | 验证行距、字号层级和选中生成对象。 |
| 深浅颜色文字图片 | 验证统一设置色覆盖和无变形。 |
| 删除原图开启 | 验证生成成功后才删除原选区。 |
| RapidOCR runtime 缺失 | 验证明确错误且不写回。 |
