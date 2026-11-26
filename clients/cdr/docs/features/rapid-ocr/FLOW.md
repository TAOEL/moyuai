# 流程

```mermaid
flowchart LR
    A["CDR 图片或截图"] --> B["SmartTranslateService"]
    B --> C{"OcrEngine"}
    C -->|AiVision| D["OpenAI-compatible 视觉 OCR"]
    C -->|RapidOCR| E["Python Worker"]
    E --> F["RapidOCR / PP-OCRv5"]
    D --> G["OcrDocument"]
    F --> G
    G --> H["polygon 坐标归一化"]
    H --> I["RecognizedTextLayoutMapper"]
    I --> J["字号实际高度校准"]
    J --> K["CreateArtisticText"]
    K --> L["CDR 命令组，可 Ctrl+Z 撤销"]
```

## Worker 通信

1. Core 将 base64 图片写入临时 PNG/JPEG 文件。
2. Core 启动 `python.exe -I rapidocr_worker.py --image <path>`。
3. Worker 只输出一份 JSON 到标准输出。
4. Core 解析 `image_size`、`text`、`score`、`polygon` 和 `bbox`。
5. 临时文件在请求结束后删除。

## 失败策略

- Worker 不存在：返回“本地 OCR 组件未安装”。
- 启动失败、非零退出、超时、空输出或 JSON 损坏：返回明确错误。
- 本地 OCR 失败不自动切换到 AI 视觉 OCR。
- 只有成功创建文字对象后，才允许删除原图。
