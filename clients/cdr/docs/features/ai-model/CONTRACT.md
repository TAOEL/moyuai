# AI 模型契约

## 配置对象

模型池配置存放在 `PluginConfig.AiModels`。

```json
{
  "customModels": [
    {
      "id": "model-id",
      "provider": "DeepSeek",
      "displayName": "DeepSeek Chat",
      "modelId": "deepseek-chat",
      "endpoint": "https://api.deepseek.com/v1/chat/completions",
      "enabled": true,
      "apiKeyProtected": "<protected>",
      "capabilities": ["TextTranslate", "VisionOcr"],
      "modelMappings": [
        {
          "displayName": "DeepSeek Chat",
          "requestModel": "deepseek-chat",
          "contextWindow": 64000
        }
      ]
    }
  ],
  "defaultCustomModelId": "model-id"
}
```

## 核心字段

| 字段 | 说明 |
| --- | --- |
| `Provider` | 用户选择或预设服务商名称。 |
| `Endpoint` | OpenAI 兼容 `chat/completions` 请求地址。 |
| `ModelId` | 默认实际请求模型。 |
| `DisplayName` | 列表展示名称，可为空，空值时回退模型 ID。 |
| `ApiKeyProtected` | 本机保护后的 API Key，不以明文保存。 |
| `Enabled` | 是否进入下游筛选。 |
| `Capabilities` | 任务能力标签，空值归一化为 `TextTranslate`。 |
| `ModelMappings` | UI 映射列表，记录显示名、实际请求模型和上下文窗口。 |

## 能力标签

能力标签由 `AiModelCapabilities` 归一化：

- `TextTranslate`
- `VisionOcr`
- `TextToImage`
- `ImageToImage`
- `ImageEdit`
- `BackgroundRemoval`
- `ImageUpscale`
- `Vectorize`

## 下游筛选规则

OCR 模型：

```text
Enabled == true
Endpoint / ModelId / API Key 完整
Capabilities 包含 VisionOcr
```

翻译模型：

```text
Enabled == true
Endpoint / ModelId / API Key 完整
Capabilities 包含 TextTranslate
```

## 连通性测试

保存模型前，表单会使用当前 provider、endpoint、modelId、apiKey 和 HTTP 代理配置发起 OpenAI 兼容轻量请求。失败时不保存，并显示失败原因。

## 兼容策略

- 旧智能翻译文本模型迁移为包含 `TextTranslate` 的自定义模型。
- 旧视觉模型配置完整时迁移为包含 `VisionOcr` 的自定义模型。
- 旧 Claude / Anthropic 格式统一归一化为 OpenAI 兼容边界。
- 配置保存后需要刷新运行时 `NativeToolCommandExecutor.UpdateAiModelsConfig`，避免下游继续读取旧内存配置。
