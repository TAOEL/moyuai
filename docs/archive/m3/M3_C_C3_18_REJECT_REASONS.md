# C3-18 内容安全拒收原因可视化（CDR / PS·AI）

> 2026-11-23。之前面板只会说「提交失败，可修正后重试」，用户不知道改哪儿；现在把服务端给的**原因类别**翻成中文显示，命中词仍然不回显。

## 1. 交付内容

| 层 | 位置 | 改动 |
| :--- | :--- | :--- |
| 服务端 | `server/src/content-safety/content-safety.service.ts` | 无需改动：拒收时本来就在 `details.reasons` 给类别 |
| CDR 云客户端 | `src/DesignStudio.Cdr2024/Cloud/CloudApiClient.cs` | `ParseError` 读出 `error.details.reasons`；`ReadReasons` 只取字符串、去空 |
| CDR 异常模型 | `src/DesignStudio.Cdr2024/Cloud/CloudModels.cs` | `CloudApiException` 新增 `Reasons`（保留原四参构造函数，旧调用不受影响） |
| CDR Bridge | `src/DesignStudio.Cdr2024/Bridge/BridgeRouter.cs` | 失败响应在 `reasons` 非空时追加 `error.details.reasons`；旧结构不变 |
| CDR 面板 | `src/DesignStudio.Cdr2024/UI/app.js` | 桥接错误保留 `details`；反馈失败按类别显示中文 |
| CEP 云客户端 | `src/DesignStudio.AdobeCep/js/cloud.js` | `cloudError` 增加 `details` 形参；非 2xx 时带入 `error.details` |
| CEP 面板 | `src/DesignStudio.AdobeCep/js/app.js` | 同一套中文映射，反馈失败按类别显示 |

## 2. 原因类别 → 中文

| reason | 面板提示片段 |
| :--- | :--- |
| `prohibited:fraud` | 疑似欺诈/刷单类内容 |
| `prohibited:gambling` | 疑似博彩类内容 |
| `prohibited:adult` | 疑似色情类内容 |
| `prohibited:contraband` | 疑似违禁品交易内容 |
| `spam:repeated-characters` | 内容重复刷屏 |
| `link-flood:N`（前缀） | 链接过多 |
| 其他/空 | 回退原文案「提交失败，可修正后重试」 |

完整提示形如：`提交失败：疑似欺诈/刷单类内容，请修改后再试`。

## 3. 设计取舍

- **只显示类别，不显示命中词。** 服务端从设计上就不回显违规原文；面板若"贴心"地把命中词拼进提示，等于给绕过规则的人提供词库。
- **不在客户端复制词表做预判。** 规则只在服务端一份；面板只做"类别→中文"的展示映射，规则改动不会两边漂移。
- **不认识的类别不硬猜。** 回退通用文案，避免编出误导性提示（例如昵称的 `nickname-pii:phone` 目前不出现在任何反馈提示里）。
- **响应结构向后兼容。** Bridge 的 `error.details` 只在有 reasons 时出现；老面板、老自测脚本读 `code`/`message` 不受影响。

## 4. 验证

| 项 | 命令 | 结果 |
| :--- | :--- | :--- |
| CDR 编译 | `.\scripts\Build-Cdr2024.ps1` | 0 警告 0 错误，产物含 `UI\app.js` |
| C# 解析（桩） | `csc` 编 `CloudApiClient/CloudJson/CloudModels` + 本地 `HttpListener` 回 400 | `PASS`：code/status/reasons 全对 |
| 面板映射（真源码片段） | `node` + `vm` 抽取两处 `rejectReasonText` | 6 组 × 2 面板 = 12 断言 `ALL PASS` |
| CEP 正式包 | `.\scripts\Build-AdobeCepRelease.ps1` | 30571 bytes，sha256 `fcfa15cc60d08720828e4fab9627d9fc82d158d48ab384de02d8c078107f2dcc` |
| CEP 产物契约 | `node contracts/test-adobe-cep-release.mjs <解压目录>` | PASS（无 diag/dev-tools、CORS 地址合规） |
| 部署 | CDR Addons `UI\app.js` 覆盖（旧文件留 `app.js.bak-20261123`）；CEP 扩展目录用新包覆盖 | 安装后目录再跑契约 PASS |

详细输出见 `docs/archive/m3/evidence/c3-18-reject-reasons-20261123.txt`。

## 5. 遗留

- **CDR 面板需要重开宿主或重新打开面板才加载新 `app.js`**；当时宿主正开着未保存文档，未强行重启，中文提示待重开后人工确认。
- PS/AI 本轮未启动实测（扩展目录已更新到新包），下次打开面板时提交一条含违禁词的反馈即可确认。
- 面板仍无昵称输入框；将来加注册/改名入口时，可直接复用同一个 `rejectReasonText`，无需再改服务端。
