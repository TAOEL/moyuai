# 02｜总体架构（ARCHITECTURE）

## 总览

```text
Website / User Center / Admin
             |
          Cloud API
             |
 Auth / License / Entitlement / Orders / Credits / AI Gateway / Update
             |
    Contract schemas + Shared TypeScript SDK
             |
   +---------+----------------+----------------+
   |                          |                |
  CDR                       Photoshop       Illustrator
  WPF + WebView2            CEP Panel       CEP Panel
  JSON Bridge               CSInterface     CSInterface
  C# Dispatcher             ExtendScript    ExtendScript
  Corel Host Adapter        PS Host Adapter Illustrator Host Adapter
  Corel Object Model        PS DOM / AM     Illustrator DOM

Optional Python Worker: AI / Image / Automation / ComfyUI / Local Models
```

## 架构风格

采用模块化单体：一个主要 Cloud API 部署单元，PostgreSQL 为主数据库。Redis 仅在队列、缓存或限流确有需求时引入。首期不拆微服务，不使用 Kubernetes。

## 分层边界

- **Cloud**：账号、订阅、订单、授权、额度、Provider、任务元数据、版本配置。
- **Contract**：跨宿主业务契约、消息模型、错误码、AI 请求响应、日志字段和 UI token 的唯一事实源。
- **Shared SDK**：不含宿主专有 API 的业务逻辑与客户端；CDR WebView2、Photoshop CEP、Illustrator CEP 按各自运行时构建。
- **Host Adapter**：封装宿主 API 差异，输出统一业务模型；能力不支持时明确失败，不伪造成功。
- **UI**：共享设计规范、token 和业务状态；不强行统一 WebView2 与两个 CEP Chromium 的 UI Runtime。
- **Local Worker**：独立进程，通过版本化 IPC / HTTP / WebSocket 通信；崩溃不得拖垮宿主。

### 契约与运行时

- schema 是事实源；生成或同步维护 TypeScript 类型、C# DTO 与 fixture。
- Photoshop / Illustrator 的 ExtendScript 只承担 ES3 兼容的宿主边界，使用受控 JSON 与 CEP 面板通信，不运行共享 TypeScript SDK。
- 共享 SDK 禁止依赖 Node、浏览器 DOM、WebView2、CEP 或宿主对象；这些能力由宿主 Transport 和 Adapter 提供。

## CDR 架构

```text
CorelDRAW 2024（开发宿主）
  -> C# Plugin (.NET Framework 4.8, x64)
  -> WPF Docker
  -> WebView2
  -> TypeScript UI
  -> JSON Bridge
  -> C# Dispatcher
  -> Corel Host Adapter
  -> Corel Object Model
```

约束：

- WebView2 不直接操作 CorelDRAW 对象；所有宿主调用经 C# Dispatcher / Adapter。
- COM 调用集中在宿主线程 / STA 边界，后台任务不持有 COM 对象。
- 文档、选区和事件订阅具备明确生命周期；文档关闭、宿主退出、面板重载时释放引用并退订。
- 多版本 CDR 使用版本独立的安装、注册和卸载路径；CDR 2024 是开发链路，2025 / 2026 仅做隔离冒烟。
- CDR 2020 是 Target；使用 2024 Interop 编译不能作为 2020 兼容证据，旧版支持必须独立实测。
- WebView2 用户数据目录放在每用户可写位置，固定初始化和释放顺序。

## Photoshop 架构（CEP 锁定）

```text
Photoshop 2026
  -> CEP Panel (HTML / TypeScript UI)
  -> CSInterface
  -> 固定命令 + 白名单参数 + schema 校验
  -> ExtendScript/JSX Bridge
  -> Photoshop Host Adapter
  -> Photoshop DOM，必要时 ActionManager
```

约束：

- Photoshop 的锁定路线是 CEP + ExtendScript/JSX；原 UXP 架构、manifest、API v2、`executeAsModal`、UDT 和 `.ccx` 均不得作为实施方案。
- UI 不得拼装任意 JSX 字符串；只发送命令 ID 和已验证参数，由 ExtendScript Adapter 执行固定命令。
- ActionManager 仅作为 DOM 未覆盖能力的受控回退，不把宿主内部 descriptor 泄漏到共享层。
- CEP 运行时、Chromium / Node 能力按实际宿主版本登记；共享业务层不依赖 CEP 专有 API。
- 面板重载、文档切换、ExtendScript 异常和网络中断必须可恢复；插件异常不得破坏文档。

## Illustrator 架构

```text
Illustrator 2026
  -> CEP Panel
  -> CSInterface
  -> 受控 ExtendScript/JSX Bridge
  -> Illustrator Host Adapter
  -> Illustrator DOM
```

- 与 Photoshop 共用 CEP 通信原则，但各自维护 manifest、Host 范围、运行时能力与 Adapter。
- 本期不实施 Illustrator UXP；未来是否迁移另立决策，不在当前交付承诺中。

## 关键数据流

1. 启动时识别宿主产品、精确版本、架构、运行时与插件版本，生成操作级 `HostCapabilities`。
2. UI 发起命令，经 Transport 进入 Bridge；Bridge 校验协议版本、来源、schema、权限、长度与超时。
3. Dispatcher 将命令路由到 Host Adapter；宿主错误转换为统一错误模型。
4. 云端任务经 API 鉴权与 Entitlement 检查；文件默认留本地，必要上传使用短期临时对象。
5. 长任务返回 taskId，进度 / 完成 / 取消通过关联 ID 回传；Worker 只接收序列化数据。
6. 结果返回 UI；失败时明确展示可恢复、不可恢复和降级状态。

## 故障与降级

- 云端不可用：本地宿主基础功能保持可用，云端能力安全禁用并提示重试条件。
- Bridge / 面板异常：宿主文档保持可编辑；重新打开面板可重建会话。
- 宿主能力缺失：返回 `UNSUPPORTED_CAPABILITY`，UI 隐藏或降级该功能，不阻断整个插件。
- Worker 缺失 / 崩溃：仅影响依赖该 Worker 的任务；主插件继续运行。
- 授权失败：不删除用户文件、不破坏文档；按离线策略提供明确的受限状态。

## 被否决或已取代的架构

| 方案 | 状态 | 原因 / 替代 |
|---|---|---|
| Photoshop UXP 作为实施路线 | Superseded | 用户锁定 CEP + ExtendScript/JSX；见 D06 |
| 三套独立业务后台 | 否决 | 增加维护与授权一致性成本 |
| WebView2 / CEP 直接调用宿主对象 | 否决 | 绕过校验、线程与生命周期边界 |
| 共享 TS 直接运行于 ExtendScript | 否决 | ExtendScript 为 ES3 环境，不能承载现代 TS / Node 运行时 |
| 微服务 / Kubernetes 首期化 | 否决 | 当前规模与团队成本不匹配 |

## 已知架构风险

- Photoshop CEP 的长期维护窗口受 Adobe 生命周期计划影响；该风险记录在决策日志中，但在用户解锁前不得擅自改回 UXP。
- CDR 2024 与 2020 的 Interop / 对象模型差异尚未实测。
- Photoshop 与 Illustrator 的 CEP Chromium / Node 版本可能不同，不能假设 UI 行为完全一致。
- 未签名分发与自动更新存在发布者身份风险，必须依赖独立更新验签补强。
