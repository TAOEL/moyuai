# WPF 参数窗口 UI 规范

本文档记录 Moyu.Cdr WPF 原生参数窗口的当前尺寸、布局和控件规则。当前真实宿主主路径为：

```text
Moyu.Cdr icon
  -> WPF 悬浮 Dock
  -> WebView2 工具面板
  -> 点击工具卡片
  -> WPF 原生参数窗口
```

WPF 参数窗口用于承载批量转曲、一键居中、冗余清理、尺寸规整等工具参数。它不是 WebView2，也不创建第二个 WebView2 实例。

## 1. 当前窗口尺寸

```text
WPF Window 总宽度：336px
外层阴影安全边距：8px × 2
面板主体视觉宽度：320px
最小总宽度：336px
最大高度：720px
高度策略：根据内容自动撑开
```

计算关系：

```text
336 - 8 - 8 = 320
```

用户肉眼看到的窗口主体是 320px，外层额外 16px 用于透明圆角和阴影安全区。

账号面板为 380px 总宽，用于容纳邮箱、密码、激活码三段表单；其余原生工具仍使用上面的默认尺寸。

## 2. 窗口结构

```text
NativeToolWindow
├─ 外层透明安全区：8px
├─ 主窗口 Border：320px 视觉宽度，10px 圆角
│  ├─ 标题栏：38px
│  ├─ 内容区：16px padding
│  └─ 页脚状态栏：短状态反馈
```

## 3. 标题栏

标题栏基准：

```text
高度：38px
标题文本：13px / Normal
右侧按钮热区：28px × 28px
右侧内边距：10px
```

当前参数窗口标题栏控件：

| 控件 | 热区 | 视觉图标 | 线宽 |
|------|------|----------|------|
| 展开 / 收起 | 28px × 28px | 10px × 10px | 1.0px |
| 关闭 | 28px × 28px | 10px × 10px | 1.0px |

规则：

- 关闭按钮贴标题栏最右侧。
- 普通按钮 hover 使用轻量背景，关闭按钮 hover 使用危险红色。
- WPF `Path.Stretch=Uniform` 会拉满图标盒，展开 / 收起和关闭图标按视觉结果使用 10px，不按 Web SVG 的 13px 盒子硬套。
- 历史版本中的置顶、设置、版本信息入口保留为配置能力参考，不再作为当前参数窗口标题栏主控件。

## 4. 内容区网格

内容区采用 4px 基准网格。

```text
内容区 padding：16px
字段行距：12px
说明文本底部间距：16px
提示卡片底部间距：16px
按钮区顶部间距：16px
按钮之间间距：10px
```

控件尺寸：

```text
输入框高度：32px
下拉框高度：32px
复选框最小高度：32px
主按钮高度：36px
次按钮高度：36px
提示卡片内边距：12px
```

## 5. 当前已落地窗口

```text
批量转曲
一键居中
冗余清理
尺寸规整
我的账号（380px）
占位工具窗口
```

这些窗口都继承 `NativeToolPanelBase`，必须统一使用同一套字段、说明、提示和按钮布局。

工具合约：

- 批量转曲：`range`、`includeHidden`、`includeText`、`includeOutline`、`includeShape`。
  - WPF 参数窗口布局固定为：处理范围下拉、处理类型复选框、智能检测结果区、居中主按钮 `执行转曲`。
  - 成功、失败、取消或异常都只显示页脚状态栏短反馈。
  - 不保留按钮下方成功标签，不显示 Toast / 轻量弹窗；详细统计进入日志、事件 payload 或验收报告。
  - `includeText/includeOutline/includeShape` 已进入 `Core Service -> Host Adapter -> IComDispatcher` 安全链路；UI 层只发送参数，不直接操作 COM。
  - 执行响应和任务事件返回 `textCount`、`outlineCount`、`shapeCount`，用于刷新智能检测结果。
  - 当前三类判定必须互斥：文字仅覆盖 `type=6`；轮廓覆盖非文本对象且 `Outline.Width > 0.001`，并优先于形状；预设形状覆盖无有效描边的 `1/2/4/19/21/26`。勾选 `轮廓` 不得处理文字；勾选 `形状` 不得处理带描边轮廓对象。PowerClip 图文框会处理内部对象和容器框架；锁定对象按单对象临时解锁执行并尽量恢复锁定。
- 一键居中：`group`、`individual`、`page` 三种模式；`page` 只允许选区快照中有 1 个对象。
- 冗余清理：必须每次执行前二次确认，不保存确认勾选状态。
- 尺寸规整：宽度、高度、描边宽度、等比例锁定。
- 我的账号：登录邮箱、密码、激活码三段式；登录、激活、刷新、退出全部走 `cloud.*` Bridge 命令，面板不直接访问 HTTP 或本地凭证文件。未授权工具在状态栏显示“去登录”，点击后打开本面板并保留原工具窗口。

## 6. 命令链路

WPF 参数窗口主按钮必须进入标准安全链路：

```text
WPF Panel
  -> RequestDto
  -> BridgeDispatcher
  -> Command
  -> Service
  -> Adapter
  -> IComDispatcher
```

规则：

- UI 层不直接访问 CorelDRAW COM。
- UI 层不保存 Shape、Document、Layer 等宿主对象状态。
- 取消按钮进入 `cancelCurrentTask` 链路，不直接终止线程。
- 用户可见反馈统一走页脚状态栏；标准错误码进入日志、事件 payload 或验收报告。
- 参数窗口内部不显示 Toast / 轻量弹窗：成功、警告、异常短提示都进入页脚状态栏，不弹系统 MessageBox。

## 7. 标题栏弹层

历史配置弹层统一使用轻量 WPF 浮动窗口 `NativeToolPopupWindow`。它不是 WebView2，也不会参与参数窗口的内容高度计算。

保留规则：

- 弹层可拖动，也可拖出参数窗口外。
- 弹层不影响主窗口收起 / 展开 / 自动高度计算。
- 同一个参数窗口内同时只显示一个标题栏弹层。
- 关闭参数窗口时自动关闭它打开的弹层。
- 支持 `ESC` 关闭和点击外部关闭。
- 当 `保存窗口位置` 开启时，弹层位置写入本地配置并跨重启恢复。

滚动条规则：

```text
风格：微信式窄滚动条
轨道：透明
默认滑块宽度：4px
悬停滑块宽度：6px
滚动条热区：8px
位置：贴弹层外壳右边缘
显示时机：鼠标进入滚动区域时显示，离开后隐藏
```

## 8. 文件位置

窗口壳：

```text
src/Host/NativePanels/NativeToolWindow.cs
src/Host/NativePanels/Styles/NativeWindowStyles.xaml
src/Host/NativePanels/Styles/NativeButtonStyles.xaml
src/Host/NativePanels/Styles/NativeFormStyles.xaml
```

工具面板：

```text
src/Host/NativePanels/Panels/NativeToolPanelBase.cs
src/Host/NativePanels/Panels/ConvertTextPanel.cs
src/Host/NativePanels/Panels/CenterPanel.cs
src/Host/NativePanels/Panels/CleanupPanel.cs
src/Host/NativePanels/Panels/NormalizePanel.cs
```

主题：

```text
src/Host/NativePanels/Themes/NativeLightTheme.xaml
src/Host/NativePanels/Themes/NativeDarkTheme.xaml
```

## 9. 后续待优化

- 若重新启用置顶 / 设置 / 版本入口，必须先和 Web 参数面板标题栏重新对齐，不得直接恢复旧 32px 标题栏。
- 真实 CorelDRAW 26 中需要继续回归参数窗口圆角、图标尺寸、暗黑主题、按钮 hover 和状态栏反馈。
