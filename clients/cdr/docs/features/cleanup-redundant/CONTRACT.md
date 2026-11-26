# 冗余清理契约

## Actions

- `cleanupRedundant`

## cleanupRedundant request

```json
{
  "confirmed": true
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `confirmed` | boolean | `false` | 必须为 `true`，避免误清理。 |

## cleanupRedundant success

```json
{
  "removed": 4
}
```

| 字段 | 说明 |
| --- | --- |
| `removed` | 已清理数量。 |

## Events

- `task.completed`
- `task.failed`

事件 payload 必须包含 `action = "cleanupRedundant"`。完成事件额外包含 `removed`。

## 错误与状态

| 场景 | 错误码 / 状态 |
| --- | --- |
| 未打开文档 | `NO_DOCUMENT` / `NoDocument` |
| 未确认清理范围 | `INVALID_PAYLOAD` / `Error` |
| 任务取消 | `TASK_CANCELLED` / `Ready` |
| CorelDRAW 操作失败 | `COM_EXCEPTION` / `Error` |

## COM 边界

- Core 服务不得直接访问 `dynamic` 或 CorelDRAW COM。
- 文档操作只能通过 `ICorelDocumentAdapter.CleanupRedundantAsync`。
- Host adapter 内部必须通过 `IComDispatcher` 执行 COM 调用。
- 清理命令由 Host adapter 控制命令组和 COM 对象释放。
