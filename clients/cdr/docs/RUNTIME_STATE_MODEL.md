# 运行状态模型

本文档记录 Moyu.Cdr 工具窗口共用的运行状态模型。目标是让 Web 面板、WPF 参数窗口、日志和自动化测试使用同一套状态语言，避免每个工具各自写一套提示逻辑。

## 代码位置

```text
src/Shared/RuntimeState.cs
src/Shared/RuntimeStateResult.cs
src/Shared/RuntimeStateMapper.cs
```

## 两类状态

Moyu.Cdr 当前有两类状态，不能混用：

| 状态层级 | 代码 | 职责 |
| --- | --- | --- |
| 插件生命周期状态 | `PluginStateMachine` | 管插件整体能否接收请求，例如启动、预热、空闲、繁忙、错误 |
| 工具运行状态 | `RuntimeState` | 管单个工具窗口当前业务状态，例如就绪、执行中、完成、未打开文档 |

`RuntimeState` 不替代 `PluginStateMachine`。前者是工具级 UI/业务反馈，后者是插件级生命周期保护。

## 状态枚举

```csharp
public enum RuntimeState
{
    NoDocument,        // 未打开文档
    EmptyDocument,     // 文档已打开但没有内容对象
    NoSelection,       // 无选区
    NoTargetObject,    // 无可处理对象
    Detecting,         // 检测中
    Ready,             // 就绪
    Processing,        // 执行中
    Success,           // 执行成功
    Error              // 执行失败
}
```

## 公共状态

这些状态所有工具都可以使用：

| 状态 | 用户可见文案 | 常见触发场景 |
| --- | --- | --- |
| `Ready` | 就绪 | 面板打开、参数有效、可执行 |
| `Processing` | 执行中 | 用户点击执行按钮后 |
| `Success` | 完成 / 具体完成短句 | 工具执行成功 |
| `Error` | 失败原因短句 | COM 异常、参数错误、未知异常 |
| `NoDocument` | 当前没有打开的 CorelDRAW 文档 | 未打开文档、文档被关闭 |
| `EmptyDocument` | 当前文档没有内容对象 | 文档已打开，但页面 / 文档范围内没有可处理数据对象 |

## 工具选择性状态

这些状态只在确实需要时使用：

| 状态 | 适用工具 | 使用原则 |
| --- | --- | --- |
| `NoSelection` | 一键居中、尺寸规整等强依赖选区的工具 | 没有选区时阻止执行 |
| `NoTargetObject` | 需要提前识别目标对象的工具 | 只有做实时检测/预览时使用 |
| `Detecting` | 需要实时检测或预览的工具 | 检测过程短显示，不弹窗 |

## 通用状态图

```mermaid
stateDiagram-v2
    [*] --> Ready: 面板打开

    Ready --> NoDocument: 无打开文档
    Ready --> EmptyDocument: 文档无内容对象
    Ready --> NoSelection: 需要选区但无选区
    Ready --> NoTargetObject: 有文档但无目标对象

    NoDocument --> Ready: 打开文档后刷新
    EmptyDocument --> Ready: 添加内容对象后刷新
    NoSelection --> Ready: 重新选中对象后刷新
    NoTargetObject --> Ready: 参数或对象变化后刷新

    Ready --> Processing: 点击执行
    Processing --> Success: 执行成功
    Processing --> NoDocument: 执行时发现无文档
    Processing --> EmptyDocument: 执行时发现文档为空
    Processing --> Error: COM 异常或未知异常
    Processing --> Ready: 用户取消

    Success --> Ready: 参数变化或再次执行前
    Error --> Ready: 调整参数或重新执行
```

## 批量转曲轻量状态图

批量转曲当前采用极简高性能模式：不做实时检测区，不提前扫描大型文档，不因为无目标对象弹出额外提示。执行细节写日志。

```mermaid
stateDiagram-v2
    [*] --> Ready: 面板打开

    Ready --> Processing: 执行转曲
    Processing --> Success: 转曲完成
    Processing --> NoDocument: 未打开文档
    Processing --> EmptyDocument: 文档为空
    Processing --> Error: 转曲失败

    Success --> Ready: 参数变化或再次点击
    NoDocument --> Ready: 打开文档后
    EmptyDocument --> Ready: 添加内容对象后
    Error --> Ready: 重新执行
```

批量转曲用户可见反馈保持少提示：

| 场景 | 状态 | 用户可见 |
| --- | --- | --- |
| 初始 | `Ready` | 就绪 |
| 执行中 | `Processing` | 正在转曲... |
| 成功 | `Success` | 转曲完成 |
| 未打开文档 | `NoDocument` | 未打开文档 |
| 文档为空 | `EmptyDocument` | 当前文档为空 |
| 其它异常 | `Error` | 转曲失败 |

无选区、无目标对象、跳过对象、锁定对象处理、PowerClip 处理、耗时统计等信息写入日志，不在界面打断用户。文档为空属于明确阻断状态，点击主按钮后显示红色状态点并触发与未打开文档相同的面板抖动提醒。

## 映射规则

`RuntimeStateMapper` 负责把执行结果和标准错误码映射成统一状态：

| 输入结果 | 统一状态 |
| --- | --- |
| `success = true` | `Success` |
| `NO_DOCUMENT` | `NoDocument` |
| `EMPTY_DOCUMENT` | `EmptyDocument` |
| `EMPTY_SELECTION` | `NoSelection` |
| `TASK_CANCELLED` | `Ready` |
| 其它失败错误码 | `Error` |

默认文案：

| 状态 / 错误码 | 文案 |
| --- | --- |
| `Ready` | 就绪 |
| `Processing` | 执行中 |
| `Success` | 完成 |
| `NoDocument` | 当前没有打开的 CorelDRAW 文档 |
| `EmptyDocument` | 当前文档没有内容对象 |
| `NoSelection` | 当前未选中可处理对象 |
| `NoTargetObject` | 当前没有可处理对象 |
| `InvalidPayload` | 参数填写不正确，请检查后重试 |
| `WebViewNotReady` | Web 容器尚未准备好 |
| `ComException` | CorelDRAW 操作异常，已安全拦截 |
| `TaskCancelled` | 任务已取消 |
| `StateForbidden` | 当前插件状态不允许执行 |

## 交互反馈原则

- 少提示：只显示用户必须知道的短状态。
- 少打断：不使用系统模态弹窗，不恢复 Toast 弹窗；普通前置条件和可恢复错误优先进入状态栏。
- 少动画：状态栏快速反馈，不做复杂动画。
- 少解释：用户可见提示只说明下一步动作，不暴露底层类型、错误码或实现细节。
- 有问题必须提醒：未打开文档、执行失败必须显示。
- 成功快速反馈：成功只显示短句，例如 `转曲完成`、`居中完成`。
- 细节写日志：对象数量、跳过原因、COM 异常、耗时分层全部进入本地日志。

## 弹窗使用边界

弹窗属于高打扰反馈，只允许用于用户已经发起明确动作且流程无法继续的阻断场景：

| 场景 | 推荐通道 | 说明 |
| --- | --- | --- |
| 未打开文档 | 状态栏 | 不弹窗，用户打开文档后自动恢复 |
| 未选择对象 / 未设置模板 | 状态栏 | 不弹窗，用户可直接修正 |
| 未导入数据 / 未绑定字段 | 状态栏 | 不弹窗，避免反复打断 |
| 绑定失败 | 状态栏 | 普通失败只显示短句，异常详情写日志 |
| 文件路径不存在 | 状态栏 | 不弹窗，用户可重新浏览选择 |
| 文件为空或无有效数据 | 原生弹窗 | 用户需要明确知道导入失败 |
| 文件解析异常 | 原生弹窗 | 导入动作已失败，保留短错误提示 |
| COM 异常 / 未知异常 | 状态栏 + 日志 | 状态栏显示短句，详细信息写日志 |

批量排版面板已接入 `INativeToolStatusPanel`，普通绑定失败、无效文件路径和轻量成功反馈统一走窗口页脚状态栏。

## 接入原则

- Web UI、WPF Native 面板、Core 服务层使用同一套状态枚举。
- Web 和 WPF 只显示状态，不直接判断 CorelDRAW COM 对象。
- Core 服务层负责把业务结果映射成错误码和响应数据。
- WPF / Web 再把错误码映射成统一运行状态。
- 不在 Web 层保存 `Shape`、`Document`、`Layer` 等宿主对象状态。
