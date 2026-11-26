# 字体助手契约

## Actions

| Action | 说明 |
| --- | --- |
| `fontManagerReadAvailableFonts` | 读取 CorelDRAW 当前进程可识别、可调用的可用字体列表，来源为 `Application.FontList`。 |
| `fontManagerReadDocumentFonts` | 读取当前 CorelDRAW 文档中可识别文本对象的字体统计。 |
| `fontManagerReadSelectionText` | 读取当前选中文本对象内容，用于字体预览文案。 |
| `fontManagerApplyFont` | 将目标字体应用到当前选中；Document 模式由独立 `批量替换字体` 面板复用。 |

## `fontManagerReadAvailableFonts`

Request payload:

```json
{}
```

Success response payload:

```json
{
  "fonts": [
    {
      "family": "Arial",
      "displayName": "Arial Bold",
      "styleName": "Bold"
    }
  ],
  "totalFonts": 1
}
```

规则：

- 字体来源必须是 CorelDRAW `Application.FontList`，不能由 WPF `Fonts.SystemFontFamilies` 或 `GetTypefaces()` 代替。
- UI 按 CorelDRAW 返回的真实字体条目展示；常规、粗体、斜体、窄体等样式只有在 CDR 字体列表真实存在时才展示，不允许凭空合成。
- 默认过滤 `@` 开头的竖排字体别名，避免横排设计场景出现重复项；未来如需要竖排文字能力，应新增独立筛选入口。
- 搜索文本由 UI 本地处理，使用前缀匹配中文名、英文名、常见中文别名、拼音全拼和首字母，不做中间片段模糊命中。

## `fontManagerReadDocumentFonts`

Request payload:

```json
{}
```

Success response payload:

```json
{
  "fonts": [
    {
      "family": "Arial",
      "count": 2,
      "pageNumbers": [1]
    }
  ],
  "totalFamilies": 1,
  "totalTextCount": 2
}
```

## `fontManagerReadSelectionText`

Request payload:

```json
{}
```

Success response payload:

```json
{
  "text": "示例文字"
}
```

规则：

- 必须有当前 CorelDRAW 文档。
- 必须有可解析的当前选区。
- 只读取文本对象内容，不返回 `Shape`、`Text`、`Story` 等 COM 对象引用。
- 选区内多个文本对象按遍历顺序用换行拼接。

## `fontManagerApplyFont`

Selection request:

```json
{
  "range": "Selection",
  "targetFont": "Arial"
}
```

Document replace request:

```json
{
  "range": "Document",
  "sourceFont": "SimSun",
  "targetFont": "Arial"
}
```

Success response payload:

```json
{
  "action": "fontManagerApplyFont",
  "updatedTextCount": 1,
  "scannedTextCount": 3,
  "targetFont": "Arial",
  "range": "Selection"
}
```

## 错误

| ErrorCode | 场景 |
| --- | --- |
| `NoDocument` | 未打开 CorelDRAW 文档。 |
| `EmptySelection` | 选中应用时没有可解析选区。 |
| `InvalidPayload` | 缺少目标字体，或文档替换缺少来源字体。 |
| `TaskCancelled` | 任务被取消。 |
| `ComException` | CorelDRAW 字体读取或应用失败。 |
