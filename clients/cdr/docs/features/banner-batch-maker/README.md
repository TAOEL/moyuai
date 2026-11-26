# 横幅批量制作器

横幅批量制作器用于把生产表数据批量生成到当前 CorelDRAW 文档中。首版只做核心制作：每条数据按数量追加新页，并生成横幅生产稿。

## 当前范围

- 原生 WPF 工具入口：`bannerBatchMaker`，显示名“横幅批量制作器”。
- Bridge action：`bannerBatchMake`。
- 数据字段固定为 `content / direction / clothColor / textColor / lengthMm / widthMm / ribbonWidthMm / quantity / signature / signaturePosition / style`。
- `lengthMm / widthMm / ribbonWidthMm` 统一按毫米解释。
- 生成内容包含底色矩形、主内容文字、可选落款、可选色带参考线、边框、可选裁切线和可选规格备注。
- 默认转曲，避免字体交付问题。
- 主文字按「宽高双约束」拟合字号，长内容不会横向溢出页面。
- `样式` 支持 `默认 / 单行 / 双行`，双行按语义断点折行。
- 规格备注默认关闭，不污染量产成品；裁切线长度可配置（0 表示不画）。
- 量产前预检：色带盖住主文字、长宽比过于极端时提前提示，避免整批作废。
- 从剪贴板粘贴带重试（借用 CdrCloudPlugin SDK 的 `SafeSetClipboardText` 思路），并直接指出第一个需要检查的行号。
- 可选的「制作后导出」：制作完成后自动把本次新增页导出为 PNG / JPG / PDF，默认只处理新增页，不波及原稿；目录留空时使用当前文档所在目录。

## 取证依据

本功能的能力与规范依据 [`横幅批量制作器-深度取证报告`](file:///C:/Users/Administrator/Desktop/DEo/Craft%20Anything/c-program-files-corel-coreldraw-graphics/app/横幅批量制作器-深度取证报告.md)。

取证对象是第三方平台 `CdrCloudPlugin`（插件宿主 / SDK / 会员计费），该平台**不含横幅业务功能**；Moyu.Cdr 借鉴其 SDK 的工程规范（命令组与优化模式捆绑、剪贴板重试、统一异常处理等）来完善自有横幅实现。

## 非目标

- 不做 PLT 拼接。
- 不做 X4 另存。
- 不做直接批量导出文件。
- 不自动新建 CorelDRAW 文档。

## 文档

- [流程](FLOW.md)
- [契约](CONTRACT.md)
- [验收](ACCEPTANCE.md)
