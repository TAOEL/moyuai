# 契约

## 统一结果

`OcrDocument` 包含：

- `ImageWidth`
- `ImageHeight`
- `CoordinateSystem`
- `Engine`
- `Lines`

每个 `OcrTextLine` 包含：

- `Text`
- `Left`
- `Top`
- `Width`
- `Height`
- `Confidence`
- `Polygon`
- `AngleDegrees`

RapidOCR 使用 `pixel_top_left`：原点在左上角，X 向右，Y 向下。

## Worker JSON

```json
{
  "ok": true,
  "engine": "RapidOCR",
  "ocr_version": "PP-OCRv5",
  "image_size": {
    "width": 1920,
    "height": 1200
  },
  "items": [
    {
      "text": "Moyu.Cdr",
      "score": 0.98,
      "polygon": [[10, 20], [160, 20], [160, 52], [10, 52]],
      "bbox": {
        "x": 10,
        "y": 20,
        "w": 150,
        "h": 32
      }
    }
  ]
}
```

## 配置

`PluginConfig.SmartTranslate.OcrEngine`：

- `AiVision`
- `RapidOCR`

`RapidOCR` 是内置引擎标识，不代表一个用户自定义模型。
