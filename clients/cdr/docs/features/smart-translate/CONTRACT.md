# 智能翻译契约

## Actions

- `smartTranslateReadSelectionText`
- `smartTranslateCaptureSelectionImage`
- `smartTranslateRun`
- `smartTranslateApplyText`
- `smartTranslateInsertText`

## 模型选择

翻译引擎运行时从 `PluginConfig.AiModels.CustomModels` 按能力筛选；OCR 还可以选择不进入模型池的内置 `RapidOCR`：

- OCR：`Enabled == true`、配置完整、`Capabilities` 包含 `VisionOcr`，优先使用 `SmartTranslate.SelectedOcrCustomModelId`。
- 翻译：`Enabled == true`、配置完整、`Capabilities` 包含 `TextTranslate`，优先使用 `SmartTranslate.SelectedTranslationCustomModelId`。
- 本地 OCR：`SmartTranslate.OcrEngine == "RapidOCR"` 时调用插件目录内的独立 Worker，不读取用户模型池。

官方模型暂不进入本契约。

## smartTranslateRun

Request payload:

```json
{
  "mode": "QuickTranslate",
  "sourceLanguage": "auto",
  "targetLanguage": "en",
  "inputText": "需要翻译的内容",
  "prompt": "",
  "messages": []
}
```

Success payload:

```json
{
  "action": "smartTranslateRun",
  "mode": "QuickTranslate",
  "sourceLanguage": "auto",
  "targetLanguage": "en",
  "outputText": "Translated copy",
  "provider": "CustomProvider",
  "model": "model-id",
  "pointsUsed": 1,
  "pointsTotal": 10
}
```

失败：

- `INVALID_PAYLOAD`：文本为空、文本过长、没有可用 `TextTranslate` 模型，或模型请求参数缺失。
- `TASK_CANCELLED`：任务取消或超时。
- `UNKNOWN_ERROR`：翻译请求失败。

## smartTranslateCaptureSelectionImage

Request payload:

```json
{
  "imageData": "base64 png",
  "mimeType": "image/png"
}
```

未传 `imageData` 时，Core 会通过 adapter 导出当前选区图像。

Success payload:

```json
{
  "imageData": "base64 png",
  "mimeType": "image/png",
  "text": "识别文本",
  "ocrConfigured": true,
  "provider": "CustomProvider",
  "model": "model-id",
  "ocrEngine": "RapidOCR",
  "ocrImageWidth": 1920,
  "ocrImageHeight": 1200,
  "ocrCoordinateSystem": "pixel_top_left",
  "ocrLayoutLines": [
    {
      "text": "识别文本",
      "left": 10,
      "top": 20,
      "width": 150,
      "height": 32,
      "polygon": [[10, 20], [160, 20], [160, 52], [10, 52]]
    }
  ]
}
```

未配置可用 AI OCR 模型时仍返回 `success=true`，`ocrConfigured=false`，并提示用户到 AI 模型页添加并勾选 `视觉 OCR` 能力；本地 OCR 组件缺失或执行失败时返回明确失败响应，不静默切换引擎。

## smartTranslateApplyText

Request payload:

```json
{
  "text": "译文内容"
}
```

Success payload:

```json
{
  "action": "smartTranslateApplyText",
  "updatedTextCount": 1,
  "scannedTextCount": 1
}
```

## smartTranslateInsertText

Request payload:

```json
{
  "text": "译文内容",
  "useSelectionOrigin": true,
  "deleteOriginal": false
}
```

Success payload:

```json
{
  "action": "smartTranslateInsertText",
  "createdShapeCount": 1,
  "layoutPreserved": false
}
```
