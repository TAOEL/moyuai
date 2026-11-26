# 一键居中契约

## Actions

- `centerObjects`

## centerObjects request

```json
{
  "mode": "group"
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `mode` | string | `group` | `group`、`individual`、`page`。`page` 模式要求只选中 1 个对象。 |

## centerObjects success

```json
{
  "centered": 3
}
```

| 字段 | 说明 |
| --- | --- |
| `centered` | 已处理对象数量。 |

## Events

- `task.completed`
- `task.failed`

事件 payload 必须包含 `action = "centerObjects"`。完成事件额外包含 `centered` 和 `mode`。

## 错误与状态

| 场景 | 错误码 / 状态 |
| --- | --- |
| 未打开文档 | `NO_DOCUMENT` / `NoDocument` |
| 当前未选中可处理对象 | `EMPTY_SELECTION` / `NoSelection` |
| 选区快照失效 | `EMPTY_SELECTION` / `NoSelection` |
| 居中模式非法 | `INVALID_PAYLOAD` / `Error` |
| 多对象使用页面居中 | `INVALID_PAYLOAD` / `Error` |
| 任务取消 | `TASK_CANCELLED` / `Ready` |
| CorelDRAW 操作失败 | `COM_EXCEPTION` / `Error` |

## COM 边界

- Core 服务不得直接访问 `dynamic` 或 CorelDRAW COM。
- 文档操作只能通过 `ICorelDocumentAdapter.CenterObjectsAsync`。
- Host adapter 内部必须通过 `IComDispatcher` 执行 COM 调用。
- 执行前使用 `SelectionSnapshot`，不长期持有实时选区对象。
- 临时 COM 对象必须及时释放。
