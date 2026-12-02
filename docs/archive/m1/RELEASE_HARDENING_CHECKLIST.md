# DESIGN STUDIO · 发布前硬化清单（CDR 2024 POC → 发布候选）

版本：1.0
日期：2026-11-20
状态：**ACCEPTED（2026-11-20）**。`0.1.0` 内部技术预览发布候选；RH-09、RH-10、RH-38 由用户按方案 A 接受为已知风险，其余发布阻塞已 PASS。本清单不属于 M1 退出门禁，自 2026-11-20 起按已确定的发布目标启动。

## 0. 发布目标（2026-11-20 已确定）

| 项 | 决定 |
|---|---|
| 版本号 | `0.1.0`（沿用当前 csproj，作为 M1 关闭后的首个内部技术预览发布候选） |
| 安装形态 | **便携部署包 ZIP**：解压后运行 `Install.cmd` 部署到 CDR 2024 Add-ons；不是零部署绿色版 |
| 发布宿主 | CorelDRAW 2024 `25.0.0.230`，Windows x64 |
| 发布范围 | 仅 CDR 2024 POC 已验证能力；不含 CDR 2025/2026、PS、Illustrator |
| 对外口径 | 内部技术预览，不构成商业可用或兼容声明 |
| 安装包 | 0.1.0 只做 ZIP 便携部署包，不做 EXE 安装器、不做代码签名 |

## 0.1 入口与出口

**入口条件**

- M1 退出门评审已确认 GO，POC 代码冻结，只允许缺陷修复和清理。
- 发布目标、版本号、安装形态（独立安装包 / 便携包）已确定。
- CDR 2024 为唯一发布验证宿主；CDR 2025/2026 另按隔离冒烟清单执行。

**出口条件**

- 标记为“阻塞”的项全部 PASS，或有用户书面接受的风险。
- 不存在 P0/P1 未关闭缺陷；已知问题清单与兼容矩阵同步。
- 发布文件生成 SHA-256；安装、升级、回滚、卸载均有证据。
- 文档不再写“POC”“未测试”与实际状态冲突的结论。

状态口径：`TODO` 未开始；`IN PROGRESS` 进行中；`PASS` 通过；`FAIL` 失败；`BLOCKED` 阻塞；`ACCEPTED` 已接受风险。不得用构建或 mock 结果替代真实宿主证据。

## 1. 代码与配置清理（切片：发布卫生）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-01 | 移除失败注入钩子 | `ConsumeFailureInjection`、`simulate-webview-failure.once` 及相关测试代码不再进入发布包 | 代码搜索 `simulate-webview-failure` 无命中；发布包无失败注入文件 | PASS |
| RH-02 | 移除 POC 测试入口 | `security-resource-test.html/js` 等测试页不出现在发布包；测试资产留在测试目录 | ZIP 与真实安装目录均无 `security-resource-test.*`；源码资产保留 | PASS |
| RH-03 | 清理 POC 标识 | 面板标题、日志前缀、程序集描述不再出现“POC”或误导性测试文案 | `host-0.1.0-panel-final-20261120.png` 显示 `DESIGN STUDIO · 0.1.0` | PASS |
| RH-04 | 检查硬编码路径 | 不依赖开发者机器路径；WebView2 用户数据固定在 `%LOCALAPPDATA%\DesignStudio\...` | 代码搜索无项目绝对路径；日志显示 `%LOCALAPPDATA%` 用户数据 | PASS |
| RH-05 | 检查调试开关 | DevTools、默认上下文菜单、脚本对话框、自动填充均保持关闭 | 日志 `webview.security: devtools=off, permissions=deny, resources=local-only` | PASS |
| RH-06 | 检查测试命令暴露面 | Bridge capabilities 不包含仅测试用命令；未知命令仍拒绝 | `BridgeRouter` capabilities 仅业务命令；无界面 Bridge 测试 PASS | PASS |
| RH-07 | 第三方代码边界 | 不包含字醒复刻版授权逻辑、超平面云服务或 `hyperplane-tech-ccp-nginx` 资产 | 发布包 12 个载荷文件均为自研 DLL/WebView2/UI；无第三方服务文件 | PASS |
| RH-08 | 版本与产品元数据 | 文件版本、产品名、公司名、安装清单与发布版本一致 | DLL `0.1.0.0` / `DESIGN STUDIO`；manifest `version=0.1.0` | PASS |

## 2. 真实输入与 UI（切片：人机验收）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-09 | 真实鼠标按钮 | 不使用 CU 自动化；鼠标单击可触发刷新、创建、字体替换、拟合、改色 | 用户 2026-11-20 选择方案 A 接受风险；CU 鼠标已验证刷新、创建矩形、字号拟合与撤销；真实鼠标字体替换/改色未人工复测；见 `RISK_ACCEPTANCE_0.1.0.md` | ACCEPTED |
| RH-10 | 重开后的输入 | 关闭 → 重新打开后，鼠标与键盘都能操作 WebView2 按钮/输入框 | 用户 2026-11-20 选择方案 A 接受风险；受控重开与 Bridge 恢复已在 M1 验证；人工重开后输入未复测；见 `RISK_ACCEPTANCE_0.1.0.md` | ACCEPTED |
| RH-11 | 高 DPI | 100% / 125% / 150% 缩放下面板不裁切、按钮可点、坐标不偏移 | 三档截图 | TODO |
| RH-12 | 模态框前置 | 自动备份、损坏位图等模态框处理流程写入用户提示；测试前明确取消/忽略 | 操作记录 | TODO |
| RH-13 | 键盘路径 | `Tab` 顺序合理，`Enter` 可触发主要操作；焦点不丢失 | 操作记录 | TODO |
| RH-14 | 中文与长文本 | 字体名、文档名、错误消息、日志路径不截断、不乱码 | 截图 | TODO |
| RH-15 | 空态与错误态 | 无文档、无选区、无文本、Bridge 断开均有明确文案和恢复入口 | 截图 + 日志 | TODO |
| RH-16 | 加载性能 | 冷启动到可操作时间记录；字体枚举不阻塞 UI；操作锁提示准确 | 计时记录 | TODO |

## 3. 安装、升级、回滚、卸载（切片：分发）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-17 | 干净安装 | 目标机无旧版本时安装成功；Add-on 出现在 CDR 2024 泊坞窗菜单 | 临时空目录安装 PASS；真实宿主菜单显示 `DESIGN STUDIO 0.1.0` | PASS |
| RH-18 | 覆盖升级 | 旧版 → 新版保留配置、用户数据可读；无 DLL 占用导致失败 | 真实目标旧版 → 0.1.0 覆盖安装 PASS；用户数据目录未改动 | PASS |
| RH-19 | 回滚 | 新版 → 旧版可恢复；文档与工作区不被破坏 | 回滚记录 | TODO |
| RH-20 | 卸载 | 卸载移除 Add-on 文件；不删除用户文档；残留清单明确 | 真实 `Program Files` 卸载 PASS；目标目录被移除，用户目录保留 | PASS |
| RH-21 | 工作区安全 | 安装/卸载不改写用户工作区；异常恢复脚本不进入标准安装流程 | 安装器仅清理 owned 目标内 workspace 残留到 TEMP；发布包无恢复脚本 | PASS |
| RH-22 | 宿主关闭安装 | CDR 运行时安装给出明确提示；不强行覆盖被占用 DLL | 安装器检测 `CorelDRW.exe`，运行中拒绝 | PASS |
| RH-23 | 依赖检测 | .NET Framework 4.8、WebView2 Runtime 缺失时给出可执行引导，不静默失败 | 缺依赖模拟 | TODO |
| RH-24 | 文件完整性 | 发布包生成 SHA-256；安装清单与文件一致 | ZIP SHA-256 `2a6b4f9d...b9c74`；manifest 13 项与磁盘文件一致 | PASS |

## 4. 稳定性与资源（切片：长稳）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-25 | 连续关闭/重开 | 20 轮关闭/重开无崩溃、无 WebView2 残留、无 Bridge 会话错乱 | 循环日志 | TODO |
| RH-26 | 空闲稳定 | 面板打开空闲 30 分钟，无持续 CPU 占用、无内存单调增长 | 性能记录 | TODO |
| RH-27 | 重复命令 | 连续 100 次快照/读取/创建/撤销，无句柄泄漏、无 RCW 异常 | 压力日志 | TODO |
| RH-28 | WebView2 进程退出 | 关闭面板/关闭 CDR 后 WebView2 子进程按预期退出 | 进程清单 | TODO |
| RH-29 | 内存基线 | 记录加载、打开面板、一次 Bridge 往返、批量读取后的内存增量 | 基线表 | TODO |
| RH-30 | 日志治理 | 日志有大小/轮转策略；不记录 Token、密钥、完整文档内容或用户隐私 | 日志样本 | TODO |
| RH-31 | 崩溃取证 | 宿主崩溃/卡死时有 dump 或最小日志；不要求用户反复复现 | 取证流程 | TODO |

## 5. 安全与异常（切片：安全回归）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-32 | 外部导航 | 发布构建仍阻断外部导航 | 2026-11-20 真实宿主临时测试页自动跳转 `https://example.com/`；日志 `Blocked navigation: https://example.com/`；截图 `evidence/security-regression-0.1.0-20261120.png` | PASS |
| RH-33 | 外部资源 | 非本地资源返回 403；主 UI CSP 不被放宽 | 2026-11-20 真实宿主测试页外部探针；日志 `Blocked external resource: https://example.com/favicon.ico?...`；页面显示“外部资源请求失败；预期为 WebResourceRequested 返回 403”；测试后已用便携包恢复安装目录 | PASS |
| RH-34 | 权限请求 | Geolocation 等权限继续拒绝，JS 收到明确失败 | 日志 + UI 文案 | TODO |
| RH-35 | 本地来源校验 | 非 `designstudio.poc` 来源消息被拒绝 | 日志 | TODO |
| RH-36 | 消息边界 | 超大消息、非法 JSON、未知命令、错误会话均结构化失败 | Bridge 测试 | TODO |
| RH-37 | 初始化失败 | 不依赖注入钩子，真实缺失/损坏 WebView2 用户数据时给出错误与恢复入口 | 故障模拟 | TODO |
| RH-38 | 文档安全 | 插件不自动保存用户文件；批量写入失败返回 `PARTIAL_COMMIT` 并提示 `Ctrl+Z` | 用户 2026-11-20 选择方案 A 接受风险；代码路径存在，发布构建无故障注入，未自然触发；见 `RISK_ACCEPTANCE_0.1.0.md` | ACCEPTED |
| RH-39 | 操作锁 | 120 秒自动解锁与强制解锁仍有效；不会并发写同一文档 | 真实宿主 | TODO |
| RH-40 | 版本隔离 | 2024 日志/用户数据不与 2025/2026 混写；跨版本测试有独立目录 | 路径检查 | TODO |

## 6. 证据与发布材料（切片：交付）

| ID | 检查项 | 验收标准 | 证据 | 状态 |
|---|---|---|---|---|
| RH-41 | 测试矩阵 | `03_TECH_STACK_COMPATIBILITY.md`、`07_TEST_RELEASE_PLAN.md` 与实际结果一致 | 两文档已同步 0.1.0 包、真实宿主、未测版本与残项 | PASS |
| RH-42 | 已知问题 | 每条限制有影响、规避方式、归属版本；不使用“应该没问题” | `m1/KNOWN_ISSUES_0.1.0.md` 17 项 | PASS |
| RH-43 | 安装说明 | 依赖、安装、卸载、回滚、日志位置齐全 | `scripts/portable/README.txt` + `KNOWN_ISSUES_0.1.0.md` | PASS |
| RH-44 | 安全说明 | 本地数据、日志、权限、外部请求边界说明清楚 | `06_SECURITY_DISTRIBUTION.md` 已补 0.1.0 实现与未实现边界 | PASS |
| RH-45 | 发布证据包 | 截图、日志、哈希、宿主 build、OS、运行时集中归档 | `m1/evidence/RELEASE_EVIDENCE_INDEX.md` | PASS |
| RH-46 | 兼容声明 | 未测版本保持 `NOT TESTED`；只有真实宿主通过才可写支持 | `03`/`07`/`KNOWN_ISSUES` 明确只声明 CDR 2024 `25.0.0.230` | PASS |

## 6.1 本轮执行记录（2026-11-20）

**已完成**

- RH-01–RH-08 发布卫生：失败注入移除；发布包不含 `security-resource-test.*`、PDB、workspace 备份；UI/程序集文案统一为 `DESIGN STUDIO 0.1.0`；无开发者绝对路径；WebView2 安全基线日志为 `devtools=off, permissions=deny, resources=local-only`；capabilities 仅业务命令；无第三方服务资产；DLL 元数据 `0.1.0.0 / DESIGN STUDIO / DESIGN STUDIO`。
- 便携包：`artifacts/releases/DesignStudio-0.1.0-portable.zip`，12 个载荷文件，ZIP 411141 bytes，SHA-256 `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74`；同名 `.sha256` 已生成。
- 临时目录：空 target 安装 PASS；manifest `version=0.1.0`，13 项（12 载荷 + ownership marker）；卸载 PASS，target 被移除。
- 真实 `Program Files`：`Install.cmd` 覆盖安装、`Uninstall.cmd` 卸载、`Install.cmd` 重装 PASS；安装目录无 workspace、PDB、测试页；manifest 13 项与磁盘一致。
- 真实宿主：CDR 2024 `25.0.0.230` 重启后打开 `窗口 > 泊坞窗 > DESIGN STUDIO 0.1.0`，面板显示 `DESIGN STUDIO · 0.1.0`、Bridge 已连接；创建矩形并选中，属性栏 `50.8 × 25.4 mm`。证据 `evidence/host-0.1.0-panel-20261120.png`、`evidence/host-0.1.0-panel-final-20261120.png`。
- 构建：Release x64 0 warning / 0 error。

**本轮修复的发布缺陷**

1. `Install.ps1` 第 27 行中文弯引号导致 PowerShell `Unexpected token`；改用单引号字符串，模板与 ZIP 内脚本均已修复并解析通过。
2. 覆盖安装会保留旧 `UI\security-resource-test.*`；安装器在复制前清空 `UI` 与 `runtimes`，确保安装结果等于 allowlist。
3. 宿主恢复布局时 Docker 只剩标题条；为 `DockerEntry` 增加 `MinWidth=320 / MinHeight=480`，真实宿主复测面板完整显示。
4. 安装清单会把旧 manifest 自身列入文件表；安装器在扫描前删除旧 manifest，manifest 固定为 13 项。
5. DLL 产品名/公司名原为程序集名；csproj 增加 `AssemblyTitle / Product / Company = DESIGN STUDIO`，文件属性与 manifest 一致。
6. `powershell.exe` 5.1 把无 BOM 的 UTF-8 PS1 当 ANSI，导致中文乱码与解析失败；便携 PS1 改为 UTF-8 BOM，`.cmd` 入口消息改为 ASCII，`Install.cmd` / `Uninstall.cmd` 真实执行 PASS。

**风险接受（2026-11-20，用户方案 A）**

- RH-09 / RH-10：真实鼠标人工验收未执行；已做 CU 刷新、创建矩形、字号拟合与撤销验证。风险、限定和撤回条件见 `RISK_ACCEPTANCE_0.1.0.md`，状态 `ACCEPTED`。
- RH-38：`PARTIAL_COMMIT` 未自然触发；代码路径存在，发布构建已移除故障注入。风险与撤回条件同上，状态 `ACCEPTED`。
- 其余非阻塞项 RH-11–RH-16、RH-19、RH-23、RH-25–RH-31、RH-34–RH-37、RH-39–RH-40 仍保留 `TODO`，不进入 `0.1.0` 内部预览的发布门禁，后续版本继续。

**2026-11-20 第二轮（安全回归）**

- RH-32 / RH-33 PASS：临时将 `security-resource-test.html/js` 放入真实安装目录，并用自动跳转方式进入测试页；外部图片探针产生 `Blocked external resource`，2 秒后外部导航产生 `Blocked navigation`，页面停留原页。截图 `evidence/security-regression-0.1.0-20261120.png`，日志 `evidence/security-regression-20261120.log`。
- 测试后已用 `artifacts/releases/DesignStudio-0.1.0-portable` 的 `Install.ps1` 恢复真实安装目录：manifest `version=0.1.0`、13 项，`UI` 下无测试页，目录无 workspace/PDB。发布 ZIP 未包含任何临时测试文件。
- `webview.lifecycle: Local UI navigation failed | OperationCanceled` 是阻断导航后的预期取消结果，不是页面崩溃；页面仍可用。

## 7. 阻塞项与发布判定

**阻塞发布**：无。RH-09、RH-10、RH-38 已由用户按方案 A 标记 `ACCEPTED`；RH-32/RH-33 已 PASS；RH-41/RH-46 已 PASS。

**发布判定**：`0.1.0` 内部技术预览发布候选可交付。交付口径严格限定为 CorelDRAW 2024 `25.0.0.230`、Windows 11 x64、本机管理员环境；不对外商业分发，不构成兼容认证。

**建议顺序**

1. 代码与配置清理（RH-01–RH-08）→ 重新构建 0 warning / 0 error。
2. 真实鼠标与 UI 验收（RH-09–RH-16）→ `0.1.0` 已接受 RH-09/RH-10 风险；其余 UI 项后续版本继续。
3. 安装/升级/卸载（RH-17–RH-24）→ 形成发布候选。
4. 长稳与安全回归（RH-25–RH-40）。
5. 证据与发布材料（RH-41–RH-46）→ 生成 SHA-256 与已知问题清单。

## 8. 本轮不执行

- 不启动 CDR 2025/2026；跨版本另见 `CDR_VERSION_SMOKE_CHECKLIST.md`。
- 不发布安装包，不做代码签名，不启用自动更新。
- 不把 POC 结果写成商业可用或兼容认证。
