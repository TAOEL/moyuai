# 尺寸规整契约

## Actions

- `normalizeSize`

## normalizeSize request

```json
{
  "width": 100,
  "height": 100,
  "outlineWidth": 0.2,
  "lockRatio": true
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `width` | number/null | null | 目标宽度，必须大于 0。 |
| `height` | number/null | null | 目标高度，必须大于 0。 |
| `outlineWidth` | number/null | null | 描边宽度，必须大于等于 0。 |
| `lockRatio` | boolean | `false` | 是否等比例锁定。 |

至少提供 `width`、`height`、`outlineWidth` 其中之一。

## normalizeSize success

```json
{
  "normalized": 3
}
```

| 字段 | 说明 |
| --- | --- |
| `normalized` | 已处理对象数量。 |

## Events

- `task.completed`
- `task.failed`

事件 payload 必须包含 `action = "normalizeSize"`。完成事件额外包含 `normalized`。

## 错误与状态

| 场景 | 错误码 / 状态 |
| --- | --- |
| 未打开文档 | `NO_DOCUMENT` / `NoDocument` |
| 没有任何规整参数 | `INVALID_PAYLOAD` / `Error` |
| 宽高或描边参数非法 | `INVALID_PAYLOAD` / `Error` |
| 当前未选中可处理对象 | `EMPTY_SELECTION` / `NoSelection` |
| 选区快照失效 | `EMPTY_SELECTION` / `NoSelection` |
| 任务取消 | `TASK_CANCELLED` / `Ready` |
| CorelDRAW 操作失败 | `COM_EXCEPTION` / `Error` |

## COM 边界

- Core 服务不得直接访问 `dynamic` 或 CorelDRAW COM。
- 文档操作只能通过 `ICorelDocumentAdapter.NormalizeSizeAsync`。
- Host adapter 内部必须通过 `IComDispatcher` 执行 COM 调用。
- 执行前使用 `SelectionSnapshot`，不长期持有实时选区对象。
- 临时 Outline 等 COM 对象必须及时释放。
