# 流程

```mermaid
flowchart LR
    A["WPF 批量转曲面板"] --> B["CreatePayload"]
    B --> C["BridgeDispatcher"]
    C --> D["ConvertTextCommand"]
    D --> E["ConvertTextService"]
    E --> F["SelectionSnapshotService"]
    E --> G["ICorelDocumentAdapter.ConvertTextAsync"]
    G --> H["IComDispatcher"]
    H --> I["CorelDRAW 命令组"]
    I --> J["对象分类与转曲"]
    J --> K["ConvertTextProgressTracker"]
    K --> L["task.progress"]
    J --> M["task.completed / task.failed"]
```

## 执行顺序

1. 用户选择处理范围和处理类型。
2. 面板生成 `convertText` payload。
3. `BridgeDispatcher` 进入 Busy 后创建任务取消 token。
4. `ConvertTextService` 读取参数并捕获选区快照。
5. Host adapter 通过 `IComDispatcher` 进入 CorelDRAW COM 线程。
6. Adapter 按范围解析目标集合。
7. 对象按文字、轮廓、形状分类。
8. 符合条件的对象执行转曲。
9. 进度按批次发布。
10. 结束时发布完成或失败事件。

## 状态反馈

批量转曲采用极简状态反馈：

- 初始：`Ready`
- 执行中：`Processing`
- 成功：`Success`
- 未打开文档：`NoDocument`
- 文档为空：`EmptyDocument`
- 其它异常：`Error`

无选区、无目标对象和跳过细节不打断用户，详细信息写日志。
