# 验收

## 自动化验收

- `dotnet build Moyu.Cdr.sln --no-restore`
- `dotnet test Moyu.Cdr.sln --no-build`
- `dotnet build Moyu.Cdr.sln -c Release --no-restore`
- `dotnet test Moyu.Cdr.sln -c Release --no-build`
- Worker 启动并返回合法 JSON。
- Worker JSON 的 polygon、图像尺寸和空文本过滤通过。
- polygon 坐标映射和字号校准相关单元测试通过。

## 宿主验收

1. 在设置中选择“本地 OCR”。
2. 选中一张含多行文字的图片执行识别。
3. 确认每一行生成独立可编辑美术字。
4. 确认相对 XY、行距和字号层级保留。
5. 确认对象没有横向或纵向拉伸变形。
6. 确认本地 OCR 失败时主面板显示明确错误且不写回。
7. 确认选中“AI 视觉 OCR”后旧链路仍可用。
8. 确认一次写回可通过 `Ctrl+Z` 撤销全部生成对象。
9. 确认顶部来源切换只改变模式，不会在点击时提前开始识别。
10. 确认执行中进度层覆盖主内容区，取消后恢复可操作状态。
11. 确认自动矫正、字体、颜色、偏移和保留原图重新打开面板后保持上次设置。
12. 确认写回后 CorelDRAW 当前选区切换为本次生成的文字对象，便于继续编辑或撤销。

## 当前自动化证据

- `RapidOcrPayloadParserKeepsPolygonAndImageSize`
- `RapidOcrPayloadParserSkipsEmptyOrInvalidLines`
- `PolygonPlacementMapsPixelCoordinatesToDocumentCoordinates`
- `RecognizedTextHeightUsesMillimeterPointConversion`
- `InsertRecognizedTextLayoutSelectsGeneratedShapes`
