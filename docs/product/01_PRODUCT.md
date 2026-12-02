# 01｜产品定义与范围（PRODUCT）

## 产品定位

DESIGN STUDIO 是面向专业设计工作流的跨宿主生产力平台。通过统一云端账户与能力平台、三套宿主插件和可选本地 Worker，为 CorelDRAW、Photoshop、Illustrator 提供一致的产品体验。

## 产品组成

- 官网：产品介绍、价格、功能、教程、更新日志、下载、帮助与反馈。
- 用户中心：账号、订阅/订单、设备、授权、额度流水、任务与下载。
- 宿主插件：
  - CorelDRAW Windows：C# / .NET Framework 4.8 + WPF Docker + WebView2。
  - Photoshop：CEP Panel + ExtendScript/JSX。
  - Illustrator：CEP Panel + ExtendScript/JSX。
- Cloud API：认证、授权、Entitlement、订单、额度、AI Provider、任务元数据、版本配置。
- Admin：用户、授权、订单、Provider、版本、公告、反馈和运营管理。
- 可选 Python Worker：AI / 图像算法、ComfyUI、本地模型、自动化和长任务。

Photoshop 原 UXP 方案已被 **CEP + ExtendScript/JSX** 锁定替代，详见 `08_AI_AGENT_RULES_DECISIONS.md`。

## 交付阶段

### M0：宿主技术 POC

目标是用真实宿主关闭关键技术未知项，不对外销售，不承诺兼容范围。

- CDR 2024 优先：插件加载、WPF Docker、WebView2、Bridge、文档 / 选区读取、矩形创建与修改。
- Photoshop 2026：CEP 面板加载、CSInterface ↔ ExtendScript、文档 / 图层最小读写。
- Illustrator 2026：CEP 面板加载、ExtendScript 通信与对象最小读写。

POC 失败的能力必须降级、替换或回到架构决策，不允许“先写成支持、以后再补验证”。

### M1：CorelDRAW 单宿主垂直切片

先跑通一个可真实使用的窄闭环：CDR 2024 面板 → 受控 Bridge → Host Adapter → 对象读写 / 选区 → 结果回传 → 面板恢复。

包括：插件安装与卸载、Docker 生命周期、错误恢复、依赖检测、基础日志与诊断。此阶段不并行开发完整云平台。

### M2：共享契约与 Adobe 最小面板

以 M1 的真实命令反推统一契约，完成 schema、TypeScript 类型、C# DTO、错误模型和操作级能力模型；同时交付 Photoshop 2026 与 Illustrator 2026 的最小 CEP 面板和受控 ExtendScript 桥接。

### M3：最小商业试点（P0）

完成账号、设备、License、Entitlement、基础 Admin 和客户端授权检查。AI Provider、额度账本、订单支付、自动更新、Worker 不作为 P0 阻塞项。

P0 授权可由 Admin 或内部工具人工开通；不以此阶段验证自动计费。

### M4：增长闭环（P1）

在 P0 稳定后逐步加入订单 / 订阅、额度账本、AI Provider、任务进度 / 取消、可选 Python Worker、自动更新与功能市场。

### P2：扩展

团队协作、MCP / Agent、更多 Provider、本地模型、扩展生态和跨宿主工作流。

## 首批功能候选

- CDR：批量导入 / 导出、对象尺寸、选区、文字、页面、基础拼版辅助、AI 结果导入。
- Photoshop：文档 / 图层操作、批处理、抠图 / 换背景 / 扩图等 AI 流程。
- Illustrator：画板与对象批处理、文字替换、颜色检查、矢量辅助。

候选不代表首发全部实现。每项功能必须绑定目标宿主版本、所需宿主能力、云端依赖和验收用例，按 POC 与用户价值排序。

## 非目标

- 不开发 CDR macOS。
- 不维护三套独立业务后台。
- 不上微服务 / Kubernetes。
- 不建设永久图片存储。
- 不让 Python 成为插件基础运行的硬依赖。
- 不允许未经验证的远程 JS / Python 任意执行。
- 不承诺未经真实测试的宿主版本。
- **不在本期实施 Photoshop UXP，也不把 UXP 作为 CEP 的隐藏后备路线。**
- 不把 CDR 2020、Illustrator CC 2018 等 Target 版本写成当前已支持。

## P0 成功标准

用户被授予账号与 Entitlement → 登录并绑定设备 → 安装插件 → 在 CDR 2024 中打开面板并完成真实对象读写 → Photoshop 2026 / Illustrator 2026 至少完成最小面板加载与受控读写 → 调用一个非计费的受控云端接口 → 授权失效时安全降级 → 手工升级、回滚与卸载可控。

P0 不以“已自动计费”为成功条件。额度扣减、订单支付、自动更新属于 P1，必须分别验收。

## P1 成功标准

在 P0 已验证的链路之外，完成额度预留 / 扣减 / 返还、订单与授权联动、AI 任务进度与取消、Worker 缺失 / 崩溃恢复、自动更新验签与回滚，且并发与幂等测试通过。

## 核心不变量

- 插件或授权异常不得破坏用户文档。
- 未实测的版本不得对外宣称支持。
- 云端不可用不得阻断基础的本地宿主操作。
- 宿主对象和凭据不得越过已定义的适配层与安全边界。
