# 字体助手流程

## 打开面板

```text
启动台 / 功能市场
  -> NativeToolWindowManager.FontManagement
  -> FontManagerPanel
```

面板打开后读取 CorelDRAW 当前进程可用字体列表；切换到 `文档` 分段时通过 Bridge 读取当前文档已用字体。如果没有打开文档，本机字体仍可浏览、搜索和收藏，`文档` 分段显示空列表并由页脚状态说明原因。

## 取选中对象作为预览文本

```text
FontManagerPanel
  -> Actions.FontManagerReadSelectionText
  -> FontManagerReadSelectionTextCommand
  -> FontManagerService
  -> SelectionSnapshotService
  -> ICorelDocumentAdapter.GetSelectionTextAsync
```

该流程只读取当前选区中的文本内容并写入预览输入框。读取过程必须短生命周期访问 CorelDRAW COM，不允许面板或 Web 层保存任何宿主对象引用。

## 应用到选中

```text
FontManagerPanel
  -> Actions.FontManagerApplyFont
  -> FontManagerApplyFontCommand
  -> FontManagerService
  -> SelectionSnapshotService
  -> ICorelDocumentAdapter.ApplyFontAsync
```

`range=Selection` 时 `sourceFont` 可为空，表示把当前选中文本对象改为目标字体。无选区时返回 `EmptySelection`。

## 批量替换边界

```text
批量替换字体
  -> 选择当前文档字体作为 sourceFont
  -> 选择目标字体 targetFont
  -> Actions.FontManagerApplyFont(range=Document)
```

`字体助手` 不提供全文档替换入口；全文档替换已经拆分为独立 `批量替换字体` 面板。底层 `fontManagerApplyFont(range=Document)` 仍保留给该独立面板复用，避免重复实现 COM 字体替换链路。
