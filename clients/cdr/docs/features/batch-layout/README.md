# 批量排版功能文档

批量排版是 Moyu.Cdr 的批量类核心功能之一，用于从表格或粘贴数据读取多行记录，将字段绑定到 CorelDRAW 模板对象，按页面尺寸和排版参数复制生成版面，并替换文本或图片。

## 当前范围

已纳入当前阶段：

- 数据导入：`.xlsx`、`.xls`、`.txt`、`.csv`、`.tsv`、粘贴数据。
- 导入后默认全选数据行。
- 绑定类型：文本、图片。
- 模板设置：框选完整母版区域后保存 `SelectionSnapshot.ShapeIds` 快照。
- 执行排版：按已保存模板快照复制，不依赖执行时当前选区。
- 排版参数：每行排、页边距、水平间距、垂直间距、图片适配、自动分页、起始页。
- 图片适配：填充、适应、拉伸、居中。
- 图片占位：文本、曲线、PowerClip、矩形、形状、位图等对象尽量作为图片占位。
- 图片导入优先进入 PowerClip；必要时回退为替换对象。
- 执行完成后的单条版面应设为群组。

当前不纳入：

- 条码 / 二维码生成。
- 云端数据源。
- 远程图片下载。
- Web 层保存 CorelDRAW 文档对象状态。
- 跨文档长期复用模板 ShapeId。

## 用户主流程

```text
1. 准备表格数据
2. 在 CDR 中准备模板母版
3. 导入数据并默认全选
4. 选中模板中的可变对象
5. 在表头绑定为文本或图片
6. 框选整个母版区域并设为模板
7. 设置排版参数
8. 点击批量生成排版
9. 按数据行生成群组版面，必要时自动新增页面
```

## 文档入口

- [阶段全流程规范](FLOW.md)
- [Bridge / Payload 契约](CONTRACT.md)
- [验收清单](ACCEPTANCE.md)

## 代码入口

```text
web/src/ui/App.tsx
src/Shared/Actions.cs
src/Core/Host/BatchLayoutOptions.cs
src/Core/Host/BatchLayoutBinding.cs
src/Core/Host/BatchLayoutResult.cs
src/Core/Tools/Layout/
src/Host/NativePanels/Panels/BatchLayoutPanel.cs
src/Host/Environment/DynamicCorelDocumentAdapter.cs
src/Host/Environment/TypedCorelDocumentAdapter.cs
tests/Unit/Moyu.Cdr.Tests/NativePanelVisualTests.cs
tests/Unit/Moyu.Cdr.Tests/NativeToolCommandContractTests.cs
tests/Unit/Moyu.Cdr.Tests/ToolServiceAdapterTests.cs
```

## 当前默认参数

| 参数 | 默认值 | 说明 |
| --- | --- | --- |
| 每行排 | `3` | 每行固定排多少个版面，不受页面宽度限制。 |
| 页边距 | `0 mm` | 每页第一个版面到页面边缘之间的间距。 |
| 水平间距 | `0 mm` | 相邻版面之间的水平距离。 |
| 垂直间距 | `0 mm` | 相邻版面之间的垂直距离。 |
| 图片适配 | `填充` / `fill` | 默认填充占位，超出部分裁切。 |
| 群组 | 开启 | 每条生成版面完成后设为群组。 |
| 自动分页 | 关闭 | 关闭时只在当前页按网格继续排版。 |
| 起始页 | `2` | 从第 2 页开始自动排版，便于跳过封面和目录。 |
| 默认表格 | 空 | 仅保留空白表头和空白容器占位，不预置模拟数据。 |

## 记录要求

每次修改批量排版后必须同步：

- 用户可见变化：`CHANGELOG.md`
- UI 视觉调整：`docs/UI_IMPLEMENTATION_LOG.md`
- action / payload / response：本目录 `CONTRACT.md` 和全局 `docs/BRIDGE_API_CONTRACT.md`
- 验收结果：本目录 `ACCEPTANCE.md` 或对应真实宿主验收文档
- 未完成问题：`docs/TODOS.md`
