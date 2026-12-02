# 流程

```mermaid
flowchart LR
    A["WPF 一键居中面板"] --> B["CreatePayload"]
    B --> C["BridgeDispatcher"]
    C --> D["CenterObjectsCommand"]
    D --> E["CenterObjectsService"]
    E --> F["SelectionSnapshotService"]
    E --> G["ICorelDocumentAdapter.CenterObjectsAsync"]
    G --> H["IComDispatcher"]
    H --> I["CorelDRAW 选区对象居中"]
    I --> J["task.completed / task.failed"]
```

## 执行顺序

1. 用户选择居中模式。
2. 面板生成 `centerObjects` payload。
3. `BridgeDispatcher` 进入 Busy 后创建任务取消 token。
4. `CenterObjectsService` 检查是否打开文档。
5. 服务捕获当前选区快照。
6. 服务校验选区快照是否可解析。
7. 服务校验 `mode` 是否为 `group`、`individual` 或 `page`。
8. `page` 模式校验选区必须只有 1 个对象。
9. Host adapter 通过 `IComDispatcher` 进入 CorelDRAW COM 线程。
10. Adapter 执行居中并返回处理数量。
11. 服务发布完成或失败事件。

## 状态反馈

一键居中采用轻量状态反馈：

- 初始：`Ready`
- 执行中：`Processing`
- 成功：`Success`
- 未打开文档：`NoDocument`
- 未选中对象：`NoSelection`
- 参数非法：`Error`
- 其它异常：`Error`
