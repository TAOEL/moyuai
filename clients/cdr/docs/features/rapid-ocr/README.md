# RapidOCR 本地 OCR

RapidOCR 是 `AI 智能文字识别` 的可选内置 OCR 引擎。默认引擎仍为 AI 视觉 OCR；用户在主面板设置中选择“本地 OCR”后，图片或截图会交给独立 Python Worker 识别。

## 目标

- 不让 Python Worker 接触 CorelDRAW COM。
- 与 AI 视觉 OCR 共用 `OcrDocument`、polygon 坐标归一化和 CDR 原位写回链路。
- 保留行级文字位置、置信度和图像尺寸。
- 本地引擎失败时返回明确错误，不静默切换到 AI 视觉 OCR。

## 运行时

运行时位于插件目录：

```text
Assets/RapidOCR/
  python.exe
  rapidocr_worker.py
  Lib/site-packages/rapidocr/
  Lib/site-packages/onnxruntime/
  Lib/site-packages/rapidocr/models/
```

模型和 Python 运行时随 Host 产物复制，不进入 AI 模型池，也不需要用户单独配置 API Key。

该运行时是外部大二进制（约 270 MB），**不放进 Git**：构建机需先准备到 `clients/cdr/artifacts/ocr-runtime/RapidOCR`（或用 `Invoke-MoyuPackage.ps1 -OcrRuntimePath` 指定），打包时复制进 `App/Assets/RapidOCR`。缺少任一关键文件时打包脚本直接失败，不再产出缺少 OCR 运行时的发布包。准备步骤见 `build/README.md` 的「RapidOCR 运行时准备」。

## 当前边界

- V1 只识别文字行，不识别表格结构、合并单元格或表头语义。
- 不使用 skeleton 或 LLM 进行页面重建。
- 旋转角度会保存在统一 OCR 结果中，但 V1 写回默认不对文字对象做拉伸或强制旋转。
- 主面板提供 `选中识别 / 区域识别`、自动矫正、字体、颜色、原位 X/Y 偏移和保留原图。只有选中识别携带 CDR 文档选区坐标，能够执行原位写回；区域识别仅提取文字。
- `段落文本 / 表格` 写回模式在界面中处于禁用态，等待结构化 OCR 契约接入后再开放。

当前实现状态见 [STATUS.md](STATUS.md)，需求到证据见 [TRACEABILITY.md](TRACEABILITY.md)。
