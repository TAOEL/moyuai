# 流程

```mermaid
flowchart LR
    A["WPF 冗余清理面板"] --> B["CreatePayload"]
    B --> C["BridgeDispatcher"]
    C --> D["CleanupRedundantCommand"]
    D --> E["CleanupRedundantService"]
    E --> F["ICorelDocumentAdapter.CleanupRedundantAsync"]
    F --> G["IComDispatcher"]
    G --> H["CorelDRAW 冗余对象清理"]
    H --> I["task.completed / task.failed"]
```

## 执行顺序

1. 用户打开冗余清理面板。
2. 面板默认未勾选确认项。
3. 用户勾选 `我确认要执行冗余清理` 后主按钮才可执行。
4. 面板生成 `cleanupRedundant` payload。
5. `BridgeDispatcher` 进入 Busy 后创建任务取消 token。
6. `CleanupRedundantService` 检查是否打开文档。
7. 服务校验 `confirmed=true`。
8. Host adapter 通过 `IComDispatcher` 进入 CorelDRAW COM 线程。
9. Adapter 清理冗余内容并返回清理数量。
10. 服务发布完成或失败事件。

## 状态反馈

冗余清理采用保守状态反馈：

- 初始：`Ready`
- 执行中：`Processing`
- 成功：`Success`
- 未打开文档：`NoDocument`
- 未确认：`Error`
- 其它异常：`Error`
