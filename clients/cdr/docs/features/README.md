# 功能文档体系

本文档是 Moyu.Cdr 功能级文档入口。后续每开发一个新功能，都必须在 `docs/features/<feature-key>/` 下建立独立文档包，避免需求、设计、契约、验收和问题记录散落在聊天记录或通用文档中。

## 当前功能文档包

| 功能 | 目录 | 状态 | 说明 |
| --- | --- | --- | --- |
| AI 模型 | [ai-model](ai-model/README.md) | 进行中 | 自定义模型、预设服务商、OpenAI 兼容接入、能力标签、模型映射和连通性测试。 |
| 批量导出 | [batch-export](batch-export/README.md) | 进行中 | 选区、页面和批量目标导出，覆盖命名、格式、缩放和打开输出目录。 |
| 批量排版 | [batch-layout](batch-layout/README.md) | 进行中 | 数据导入、对象绑定、模板快照、自动分页、图片导入和 PowerClip 适配。 |
| 批量替换字体 | [batch-replace-font](batch-replace-font/README.md) | 进行中 | 读取文档已用字体并批量映射替换，复用字体选择与收藏能力。 |
| 横幅批量制作器 | [banner-batch-maker](banner-batch-maker/README.md) | 进行中 | 粘贴生产表数据并在当前文档追加新页生成横幅生产稿。 |
| 一键居中 | [center-objects](center-objects/README.md) | 进行中 | 当前选区按整体、独立或单对象页面模式快速居中。 |
| 冗余清理 | [cleanup-redundant](cleanup-redundant/README.md) | 进行中 | 清理页面辅助线、隐藏空图层和空文本框，执行前强制二次确认。 |
| 批量转曲 | [convert-text](convert-text/README.md) | 进行中 | 按选区、当前页或全文档将文字、轮廓和形状批量转为曲线。 |
| 字体助手 | [font-management](font-management/README.md) | 进行中 | 本机字体、文档字体、收藏、最近使用和选中对象字体应用。 |
| 尺寸规整 | [normalize-size](normalize-size/README.md) | 进行中 | 批量统一当前选区对象的宽度、高度和描边宽度。 |
| AI 智能文字识别 / RapidOCR | [rapid-ocr](rapid-ocr/README.md) | 进行中 | 本地 OCR Worker、行级 polygon、可编辑美术字原位写回和后续结构化 OCR 边界。 |
| 智能翻译 / AI 智能文字识别 | [smart-translate](smart-translate/README.md) | 进行中 | OCR、翻译、模型池能力筛选和写回链路的历史功能包。 |

## 新功能文档包标准

每个真实功能至少包含：

```text
docs/features/<feature-key>/
  README.md        功能总览、范围、当前状态、文档入口
  FLOW.md          标准阶段流程、开发顺序、交互链路
  CONTRACT.md      action、payload、response、event、错误码
  ACCEPTANCE.md    Web / WPF / CorelDRAW 真实宿主验收清单
```

复杂功能可以继续补充：

```text
IMPLEMENTATION_LOG.md  阶段实现记录
STATUS.md              当前实现、未开放边界和下一切片
TRACEABILITY.md        需求、实现、测试和宿主证据追踪矩阵
TEST_DATA.md           测试文件、样例数据和边界样例
KNOWN_ISSUES.md        已知问题、延期项和风险
```

## 记录规则

- 功能文档包记录该功能自己的需求、阶段、链路和验收细节。
- `CHANGELOG.md` 仍记录用户可见变化和已完成验证摘要。
- `docs/BRIDGE_API_CONTRACT.md` 仍是全局 Bridge 契约入口，功能包中的 `CONTRACT.md` 是该功能的展开版。
- UI 视觉共性仍以 `docs/UI_DESIGN_SYSTEM.md`、`docs/NATIVE_WINDOW_UI.md` 和 `docs/UI_IMPLEMENTATION_LOG.md` 为准。
- 架构和 COM 共性仍以 `docs/ARCHITECTURE.md`、`docs/COM_SAFETY.md` 为准。
- 延期项必须同步 `docs/TODOS.md`，不能只写在功能包内部。

## 新功能启动检查

新增功能编码前必须确认：

- 已创建 `docs/features/<feature-key>/README.md`。
- 已写清楚用户场景、非目标、核心数据流和失败边界。
- 已列出至少一版 `FLOW.md` 阶段计划。
- 已在 `CONTRACT.md` 中预定义 action 名称、payload 和错误码。
- 已把业务 action 登记到 `tools/validation/Test-MoyuFeatureDocs.ps1` 的功能映射中；`CONTRACT.md` 必须包含这些 action 名称。
- 已在 `ACCEPTANCE.md` 中列出 Web 预览、WPF 面板、真实 CorelDRAW 26 和自动化测试验收项。
- 已通过 `tools/validation/Test-MoyuFeatureDocs.ps1 -FailOnError`。

没有功能文档包的新功能，不进入正式开发。
