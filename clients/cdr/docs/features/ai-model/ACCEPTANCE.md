# AI 模型验收

## UI 验收

- 添加模型首页保持当前入口布局：自定义模型入口 + 预设服务商卡片。
- 服务商卡片只显示图标和服务商名称，不显示默认模型。
- 从任意服务商卡片进入详情页时，服务商字段必须保持来源服务商，不得回退为 OpenAI。
- 自定义模型与预设服务商详情页使用同一套字段组件。
- 服务商切换时覆盖 endpoint 和默认模型为当前服务商模板默认值。
- 模型 ID 行支持可输入、`获取` 云端列表和下拉选择。
- 模型 ID 下拉按 `云端获取` 与 `映射模型` 分组。
- API 密钥字段支持显隐切换，并提供 `获取 API Key` 入口。
- 模型能力以多选标签方式展示，表单内显示为标签胶囊。
- 高级配置仅保留 `模型映射` 和 `HTTP 代理`。
- 添加模型弹窗可拖动，高级配置展开 / 收起时窗口位置和高度稳定。

## 配置验收

- 新增模型默认勾选 `文字翻译`。
- 同一模型可以同时勾选 `文字翻译` 和 `视觉 OCR`。
- 保存后 `Capabilities` 去重、归一化，空值回填 `TextTranslate`。
- 模型映射至少保留主模型 ID 对应项。
- API Key 不以明文写入配置。
- 保存、启用、删除或调整模型后，智能翻译 / OCR 运行时配置同步刷新。

## 连通性验收

- 正确 endpoint、modelId、API Key 可通过连通性测试并保存。
- 错误 endpoint、modelId 或 API Key 会阻断保存，并显示失败原因。
- OpenAI 兼容 base URL 会归一化到 `chat/completions`。
- 预设服务商模板的默认 endpoint 使用 OpenAI 兼容协议。

## 下游验收

- `AI 智能文字识别` OCR 引擎列表只显示已启用、配置完整、包含 `视觉 OCR` 的模型。
- 智能翻译翻译引擎列表只显示已启用、配置完整、包含 `文字翻译` 的模型。
- 未启用、缺 endpoint、缺 modelId、缺 API Key、能力不匹配的模型不进入对应列表。
- 官方模型暂不进入 OCR / 翻译引擎列表。
- RapidOCR 不显示为模型池模型。

## 回归命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
dotnet build Moyu.Cdr.sln -c Release --no-restore
dotnet test Moyu.Cdr.sln -c Release --no-build
```
