# 批量转曲契约

## Actions

- `convertText`
- `detectConvertText`

`detectConvertText` 是历史/诊断能力。当前主 UI 不依赖它做实时扫描。

## convertText request

```json
{
  "range": "Selection",
  "includeHidden": false,
  "includeText": true,
  "includeOutline": true,
  "includeShape": false
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `range` | string | `Selection` | `Selection`、`CurrentPage`、`Document`。 |
| `includeHidden` | boolean | `false` | 当前 UI 固定为不包含隐藏对象。 |
| `includeText` | boolean | `true` | 是否处理文字对象。 |
| `includeOutline` | boolean | `true` | 是否处理带有效轮廓的非文本对象。 |
| `includeShape` | boolean | `false` | 是否处理无有效描边的预设形状。 |

## convertText success

```json
{
  "converted": 10,
  "skipped": 1,
  "total": 11,
  "textCount": 8,
  "outlineCount": 2,
  "shapeCount": 0
}
```

| 字段 | 说明 |
| --- | --- |
| `converted` | 成功转曲数量。 |
| `skipped` | 跳过数量。 |
| `total` | 已处理总量。 |
| `textCount` | 文字目标数量。 |
| `outlineCount` | 轮廓目标数量。 |
| `shapeCount` | 形状目标数量。 |

## Events

- `task.progress`
- `task.completed`
- `task.failed`

事件 payload 必须包含 `action = "convertText"`。

## 错误与状态

| 场景 | 错误码 / 状态 |
| --- | --- |
| 未打开文档 | `NO_DOCUMENT` / `NoDocument` |
| 当前文档为空 | `EMPTY_DOCUMENT` / `EmptyDocument` |
| 任务取消 | `TASK_CANCELLED` / `Ready` |
| 参数非法 | `INVALID_PAYLOAD` / `Error` |
| 其它异常 | `UNKNOWN_ERROR` 或 `COM_EXCEPTION` / `Error` |

## COM 边界

- Core 服务不得直接访问 `dynamic` 或 CorelDRAW COM。
- 文档操作只能通过 `ICorelDocumentAdapter.ConvertTextAsync`。
- Host adapter 内部必须通过 `IComDispatcher` 执行 COM 调用。
- 执行过程使用 CorelDRAW 命令组，保证用户可撤销。
- 临时 COM 对象必须及时释放。
