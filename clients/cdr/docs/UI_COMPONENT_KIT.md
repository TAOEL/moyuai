# Moyu.Cdr UI Component Kit

本文档定义 Moyu.Cdr 公共 UI 组件库。设计 token 以 `docs/UI_DESIGN_SYSTEM.md` 为准，本文只记录可复用组件、代码入口和使用边界。

## 1. 目标

公共组件库用于沉淀已经验收通过、容易被重复绘制的控件，避免不同面板各画一套。

核心目标：

- 控件视觉统一，不因功能页面不同而出现不同口径。
- WPF 原生参数窗口优先复用公共组件，减少局部硬编码。
- Web 原型只用于视觉对齐和轻交互，真实宿主组件以 WPF 为主。
- 组件必须轻量，不引入新的 WPF 控件库或重型依赖。

## 2. 分层

```text
docs/UI_DESIGN_SYSTEM.md
  -> 颜色、字体、间距、圆角、尺寸、状态规则

src/Host/NativePanels/Themes
  -> 深浅主题 token

src/Host/NativePanels/Styles
  -> 基础控件 Style / Template

src/Host/NativePanels/Components
  -> 可复用组合组件

src/Host/NativePanels/Panels
  -> 具体业务面板，只组合组件和业务逻辑
```

## 3. 当前组件

| 组件 | 路径 | 状态 | 用途 |
|------|------|------|------|
| `MoyuInputStepper` | `src/Host/NativePanels/Components/MoyuInputStepper.cs` | 已接入 | 输入框 + 上下步进按钮组合控件 |
| `MoyuSegmentControl` | `src/Host/NativePanels/Components/MoyuSegmentControl.cs` | 已接入 | 图标 + 文本分段控件 |
| `MoyuSourceSwitch` | `src/Host/NativePanels/Components/MoyuSourceSwitch.cs` | 已接入 | 批量排版数据源双段切换器 |
| `MoyuTokenSorter` | `src/Host/NativePanels/Components/MoyuTokenSorter.cs` | 已接入 | 可勾选、可拖拽排序的命名标签 |
| `MoyuStatusPresenter` | `src/Host/NativePanels/Components/MoyuStatusPresenter.cs` | 已接入 | WPF 工具窗口底部状态栏展示器 |
| `MoyuComboBox` | `src/Host/NativePanels/Styles/NativeFormStyles.xaml` | 已接入 | 项目统一下拉框模板 |
| `MoyuTextBox` | `src/Host/NativePanels/Styles/NativeFormStyles.xaml` | 已接入 | 项目统一输入框模板 |
| `MoyuCheckBox` | `src/Host/NativePanels/Styles/NativeFormStyles.xaml` | 已接入 | 项目统一复选框模板 |
| `MoyuSwitch` | `src/Host/NativePanels/Styles/NativeFormStyles.xaml` | 已接入 | 项目统一开关控件模板 |
| `MoyuPanelCard` | `src/Host/NativePanels/Styles/NativeFormStyles.xaml` | 已接入 | WPF 参数面板卡片容器 |
| `MoyuPrimaryButton` | `src/Host/NativePanels/Styles/NativeButtonStyles.xaml` | 已接入 | 主按钮 |
| `MoyuSecondaryButton` | `src/Host/NativePanels/Styles/NativeButtonStyles.xaml` | 已接入 | 次按钮 |
| `MoyuWindowIconButton` | `src/Host/NativePanels/Styles/NativeButtonStyles.xaml` | 已接入 | 标题栏小图标按钮 |
| `MoyuWindowCloseButton` | `src/Host/NativePanels/Styles/NativeButtonStyles.xaml` | 已接入 | 关闭按钮三态 |

## 4. MoyuInputStepper

`MoyuInputStepper` 是第一批正式沉淀的组合组件，来源于批量导出中已验收通过的 `倍数` 和 `数量` 控件。

视觉口径：

- 总高度：`28px`
- 外框圆角：`4px`
- 右侧步进区宽度：`22px`
- 上 / 下按钮高度：各 `13px`
- 图标：专用小折线箭头，不使用 IconPark 通用 `Up / Down`
- 文本框：透明背景、无边框，组合控件统一绘制外框

使用方式：

```csharp
var down = MoyuInputStepper.CreateStepButton(false, () => StepValue(-1));
var up = MoyuInputStepper.CreateStepButton(true, () => StepValue(1));
var editor = MoyuInputStepper.Create(textBox, up, down, 28);
```

规则：

- 不允许在业务面板里重新绘制输入框 + 步进器组合。
- 需要变更视觉时先修改 `MoyuInputStepper`，再回归所有使用点。
- 参数校验仍属于业务面板或 Core Validator，不放进组件。

## 5. MoyuSegmentControl

`MoyuSegmentControl` 用于 WPF 参数面板中的分段选择控件，支持图标 + 文本、等宽布局、选中态 / 未选中态资源键和外层壳配置。

当前接入：

- 批量导出 `选中模式 / 页面模式`
- 批量导出 `整体 / 群组 / 所有`

规则：

- 分段项的业务含义仍由面板决定，组件只负责视觉和选中回调。
- 新增同类分段控件时优先复用 `MoyuSegmentControl`，不要在业务面板里重新拼 Grid + Button。
- 已验收的小圆角、间距和 IconPark 图标尺寸不得在单个页面局部覆盖。

## 6. MoyuSourceSwitch

`MoyuSourceSwitch` 是批量排版数据源双段切换器，当前固定承载 `表格 / 粘贴` 两项。

视觉口径：

- 总宽：`176px`
- 高度：`28px`
- 两侧圆角：`4px`
- 激活态：微信绿实底 + 白色文字
- 未激活态：中性 hover 背景 + 弱文本

规则：

- `manual` 旧值兼容仍由批量排版面板映射到 `paste`。
- 组件不读取文件、不访问剪贴板、不保存数据源内容。

## 7. MoyuTokenSorter

`MoyuTokenSorter` 用于可勾选、可拖拽排序的标签组，来源于批量导出文件命名参数。

当前能力：

- 标签虚线描边。
- 复选框勾选 / 取消勾选。
- 拖拽排序。
- 跟随鼠标的浮层拖拽预览。
- 不动态插入占位元素，避免标签抖动。

规则：

- 组件只维护标签顺序和勾选状态。
- 命名片段含义、预览拼接、payload 生成仍属于业务面板。
- 如果后续启动台、批量排版等需要 token 排序，优先复用该组件。

## 8. MoyuStatusPresenter

`MoyuStatusPresenter` 是 WPF 原生工具窗口底部状态栏展示器，负责状态圆点、状态文本、分段着色和细进度条基础结构。

当前能力：

- `Neutral / Busy / Success / Error` 四类视觉状态。
- `结果 · 描述` 分段着色：前段使用状态色，后段使用次级状态文本色。
- 末尾标点归一化，避免状态栏出现多余句号。
- 1px 细进度条容器。

规则：

- 状态文案是否触发、业务优先级、错误码映射仍由 `NativeToolWindow` 和各工具面板控制。
- 组件不访问 CorelDRAW、不发 Bridge action。
- 保留 `NativeToolWindow` 的旧私有兼容入口，避免现有测试和诊断工具失效。

## 9. Launcher 已固定拖放排序（已验收锁定）

启动台 `已固定` 区拖放排序已通过真实宿主视觉验收，作为项目级锁定交互规范沉淀。当前实现位于 `src/Host/Addons/AddonDockPanelHost.cs`，后续出现同类“行内图标对象排序”需求时优先复用该交互模型。

锁定口径：
- 排序链路使用纯鼠标捕获，不使用 WPF / OLE `DragDrop.DoDragDrop`，避免 CorelDRAW 宿主闪退风险。
- 鼠标按下并移动超过阈值后进入排序态。
- 源对象本体跟随鼠标移动，拖拽期间只显示单色图标。
- 源对象不显示弱灰背景、绿色描边、图标色块、pin 标记或浮层预览。
- 鼠标经过的非源对象显示弱灰 hover 背景。
- 其他对象通过 FLIP 滑动让位，不使用硬跳位置替换。
- 插入判断使用稳定布局坐标，避免动画位移参与命中判断造成抖动。
- 松手提交排序并写回配置；取消或丢失捕获时刷新复位。

视觉口径：
- 启动台功能图标统一单色。
- 功能图标外层色块使用 `DockPalette.LauncherIconTileBackground`，无边框，不按功能显示彩色底块。
- 卡片上不显示固定到工具条后的 pin 角标。
- 右键菜单中的 `固定到工具条 / 取消固定到工具条` 继续使用 pin 图标。

复用规则：
- 新的行内排序需求优先复制该模型或抽为公共行为，不重新引入 OLE DragDrop。
- 如果未来第二个 WPF 面板需要同款“对象本体拖拽排序”，再抽出公共 `MoyuInlineDragSorter` 行为类。
- 未经用户重新验收，不允许改变源对象形态、hover 反馈、让位动画、pin 显示规则和色块 token。
- 回归测试 `LauncherFixedDragContractTests` 负责锁定上述关键口径。

## 10. 下拉控件

`MoyuComboBox` 当前保留为 XAML Style，因为 WPF `ComboBox` 需要模板级支持 `PART_EditableTextBox` 和 `PART_Popup`。

视觉口径：

- 高度：`28px`
- 圆角：`4px`
- 右侧绿色按钮：`18px × 18px`
- 图标：收窄、细线的上下双箭头
- 可编辑下拉必须继续保留 `PART_EditableTextBox`

规则：

- 不允许单独在业务面板里重画下拉箭头。
- 下拉图标属于控件专用图标，不受 IconPark 统一替换影响。
- DPI、工艺等可编辑下拉必须继续走同一个 `MoyuComboBox` 模板。

## 11. 新增组件流程

满足任一条件时，应沉淀为公共组件：

- 同一控件在两个以上面板重复出现。
- 控件已经过真实宿主视觉验收。
- 控件有复杂内部结构，例如输入框 + 按钮、拖拽标签、状态分段文本。
- 用户明确要求某控件“以后不要再改错”。

新增步骤：

1. 在 `src/Host/NativePanels/Components/` 新增组件类，或在 `Styles/` 新增基础 Style。
2. 业务面板只调用公共组件，不复制内部视觉结构。
3. 更新本文档的“当前组件”表。
4. 更新 `docs/UI_IMPLEMENTATION_LOG.md` 和 `CHANGELOG.md`。
5. 至少运行 `dotnet build Moyu.Cdr.sln --no-restore` 和 `dotnet test Moyu.Cdr.sln --no-build`。

## 12. 后续待沉淀组件

| 组件候选 | 当前位置 | 建议 |
|----------|----------|------|
| 启动台工具卡片 | 启动台 | 已固定排序交互已锁定；如第二处复用再抽为 `MoyuLauncherToolCard` / `MoyuInlineDragSorter` |
| 右键菜单外壳 | 启动台 / 字体管理 | 抽为 `MoyuContextMenu` |

## 13. 禁止事项

- 禁止为了单个页面临时硬编码新圆角、新色值或新图标形态。
- 禁止把已经沉淀的组件复制一份改局部样式。
- 禁止组件直接访问 CorelDRAW COM、Bridge 或业务服务。
- 禁止组件依赖 WebView2、外网服务或新增第三方 UI 框架。
- 禁止用 IconPark 通用图标替换控件专用微型箭头，除非用户重新验收。
