# 横幅批量制作器流程

## 标准链路

```text
BannerBatchMakerPanel
  -> RequestDto(action=bannerBatchMake)
  -> BannerBatchMakeCommand
  -> BannerBatchMakeService
  -> ICorelDocumentAdapter.BannerBatchMakeAsync
  -> IComDispatcher
  -> CorelDRAW 当前活动文档
```

## 执行步骤

1. 用户在 WPF 面板粘贴或编辑表格数据。
2. WPF 面板把中文表头映射为英文标准字段。
3. WPF 面板做基础字段、颜色、尺寸和数量校验。
4. Core 服务再次校验 payload，并在无文档时返回 `NO_DOCUMENT`。
5. Host adapter 在一个 CorelDRAW command group 内切换毫米单位并逐份追加新页。
6. 每份横幅生成底色、文字、落款、参考线、边框、裁切线和备注。
7. 默认对文字执行转曲；任务完成后发布 `task.completed`。

## 失败边界

- 当前没有打开文档：`NO_DOCUMENT`。
- 空数据、非法尺寸、非法颜色、非法数量：`INVALID_PAYLOAD`。
- 用户取消：`TASK_CANCELLED`。
- CorelDRAW COM 失败：`COM_EXCEPTION`。
