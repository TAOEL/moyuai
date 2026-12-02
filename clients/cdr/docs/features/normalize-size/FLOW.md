# 流程

```mermaid
flowchart LR
    A["WPF 尺寸规整面板"] --> B["CreatePayload"]
    B --> C["BridgeDispatcher"]
    C --> D["NormalizeSizeCommand"]
    D --> E["NormalizeSizeService"]
    E --> F["SelectionSnapshotService"]
    E --> G["ICorelDocumentAdapter.NormalizeSizeAsync"]
    G --> H["IComDispatcher"]
    H --> I["CorelDRAW 选区尺寸规整"]
    I --> J["task.completed / task.failed"]
```

## 执行顺序

1. 用户填写宽度、高度、描边宽度和等比例锁定。
2. 面板生成 `normalizeSize` payload。
3. `BridgeDispatcher` 进入 Busy 后创建任务取消 token。
4. `NormalizeSizeService` 检查是否打开文档。
5. 服务校验至少提供一个规整参数。
6. 服务校验宽高和描边宽度数值范围。
7. 服务捕获当前选区快照。
8. 服务校验选区快照是否可解析。
9. Host adapter 通过 `IComDispatcher` 进入 CorelDRAW COM 线程。
10. Adapter 应用尺寸和描边规整并返回处理数量。
11. 服务发布完成或失败事件。

## 状态反馈

尺寸规整采用运行时状态反馈：

- 初始：`Ready`
- 执行中：`Processing`
- 成功：`Success`
- 未打开文档：`NoDocument`
- 未选中对象：`NoSelection`
- 参数非法：`Error`
- 其它异常：`Error`
