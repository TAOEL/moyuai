# DESIGN STUDIO・C4-14 跨宿主坐标 / 单位 / 结果语义（决策稿）

> 日期：2026-11-21
> 状态：
>
> **方案 A 已确认（2026-11-21）/ 三宿主实机探测 PASS（2026-11-21）/ 实施完成（步骤 0-6 已提交 `612cd5e`；步骤 7 AI 实机三步通过）**
>
>  —— 契约已补语义（`node contracts/validate.mjs` PASS）；CDR 创建/修改/平移/撤销已实机复测；Adobe 面板从只读扩到受控写入；PS 2026 与 AI 2026 内门禁闭环 + 建矩形/改宽/平移三步实机同值通过
> 上游：
>
> `M3_C_BASELINE_AUDIT.md`
>
>  §5/§8（C4-14 Pending）；
>
> `M3_C_TASK_STATUS.md`
>
>  v2.1
> 下游：规则确认 + 实机探测通过后，才进入 C4 受控写入实现（另行批准）

## 1. 要解决什么问题（人话）

同一个命令「在 (x,y) 画一个宽 w 高 h 的矩形」，CDR、PS、AI 三家软件的 “尺子” 和 “方向标” 不一样：



* 尺子（单位）：CDR 跟文档设置走（英寸 / 毫米…）；PS 跟标尺设置走（像素 / 厘米…）；AI 的脚本接口固定用 “点”（1 英寸 = 72 点）。

* 原点与方向：CDR 从左下角算、y 向上；PS 从左上角算、y 向下；AI 从画板参考点算、y 向上。

* 报位置的方式：CDR 的 PositionX/Y 报 “左上角”、CenterX/Y 才是中心（探测证实，原稿误记为中心）；PS/AI 脚本给的是 “四条边”。

不定一套 “普通话”，同一条命令在三个软件里画出来的东西对不上，验收也没有判据。

## 2. 现状盘点（事实，含证据来源）



| 项              | CDR 2024（已实现并验收）                        | PS 2026（M2 只读面板）                | AI 2026（M2 只读面板）                             |
| -------------- | --------------------------------------- | ------------------------------- | -------------------------------------------- |
| 创建命令           | `CreateRectangle2(x,y,w,h)` 直传，文档单位     | 未实现（返回 UNSUPPORTED\_CAPABILITY） | 未实现                                          |
| 输入 x/y 实际含义    | **左下角**（见下方证据）                          | —                               | —                                            |
| 快照 PositionX/Y | `shape.PositionX/Y` = **左上角**（探测推翻原假设）；中心须取 `CenterX/CenterY` | 选区 left/top = **左上角**，y 向下      | 代码取 geometricBounds \[1]/\[0]，**探测证实读序写反**（见 §4） |
| 单位             | 文档单位（快照 DocumentUnit）                   | 标尺单位（UnitValue 数值）              | geometricBounds 固定为**点**，与标尺单位无关             |
| 修改命令           | width/height 绝对尺寸；**探测：SizeWidth/Height 赋值锚定左缘/顶缘**，中心锚定需改尺寸后回写 CenterX/Y；deltaX/Y 平移 | 未实现                             | 未实现                                          |

**CDR 输入是左下角的证据**：验收时输入 x=1, y=1, w=2, h=1（文档单位 cdrInch），属性栏显示对象中心 X=50.8mm、Y=38.1mm（= 2in, 1.5in），尺寸 50.8×25.4mm。中心 = (x+w/2, y+h/2)，反推输入 (x,y) 落在左下角。若输入是中心，属性栏应显示 25.4/25.4mm。

**⚠️ 文档矛盾（已由探测裁决）**：基线审计 §5 推荐 “保持 CDR 现有行为并声明 x/y 为矩形中心”，但验收证据表明 CDR **输入**是左下角。探测进一步证实：`PositionX/Y` = 左上角、`CenterX/CenterY` = 中心 —— 基线审计说的 “中心” 实为 CenterX/Y 口径，与 PositionX/Y 不是一回事。方案 A 统一取中心（快照改读 CenterX/CenterY），矛盾消除。

**探测证据存档（2026-11-21，pip 虚拟桌面实机）**：`docs/archive/m3/evidence/c4-probe-ps-20261121.txt`、`c4-probe-ai-20261121.txt`、`c4-probe-cdr-20261121.txt`、`c4-probe-cdr-center-20261121.txt`、`c4-probe-cdr-anchor-20261121.txt`；脚本 `scripts/probes/probe-ps-semantics.jsx`、`probe-ai-semantics.jsx`、`probe-cdr-semantics.bas`（ProbeC4/b/c）。

## 3. 统一语义方案对比



| 方案                         | 内容                                              | 优点                                          | 缺点                                         | 适合                |
| -------------------------- | ----------------------------------------------- | ------------------------------------------- | ------------------------------------------ | ----------------- |
| **A（推荐）中心点 + y 向上 + 文档单位** | x/y = 矩形中心；快照 PositionX/Y 也报中心；缩放锚定中心；delta 为平移 | 与 CDR 输出 / 属性栏一致，用户直觉 “摆在哪儿”；PS/AI 换算公式简单对称 | CDR 创建输入要加一步换算（中心→左下角），属已验收行为的小变更，需复测一次    | 想三宿主 “同一条命令同一个意思” |
| B 左下角 + y 向上 + 文档单位        | x/y = 左下角；快照 PositionX/Y 改报左下角                  | CDR 创建输入零改动                                 | CDR 快照输出要改（中心→左下角），面板显示和既有证据口径跟着变；PS 换算多一步 | 想保住 CDR 输入行为      |
| C 各宿主原生语义                  | 不统一，契约按宿主分别写明                                   | 零代码改动                                       | “普通话” 问题原样保留，跨宿主结果不可比，C4 验收判据难写            | 只做单宿主、放弃跨宿主一致性    |

**推荐 A 的理由**：CDR 的输出和用户在属性栏看到的本来就是中心点，把输入也统一到中心，改动最小（一处换算）、语义最直观；B 要动输出，牵连面板显示和历史证据口径；C 等于没决策。

### 方案 A 的完整规则（待确认）



1. **单位**：命令输入与快照输出均用 “当前文档单位”（快照 `DocumentUnit` 字段已有）。v1 **不做跨单位自动换算**：数字 2 在英寸文档里是 2 英寸、在像素文档里是 2 像素。AI 脚本内部负责 “点 ↔ 文档标尺单位” 换算（1in=72pt、1mm=72/25.4pt、1cm=72/2.54pt、1px 按 72ppi=1pt）。

2. **坐标**：x/y = 矩形中心；逻辑坐标 y 向上；原点 = 各宿主文档原点（CDR 页面原点 / PS 画布左上换算 / AI 画板参考点），快照需补充报告原点口径（新增字段或文档说明，实现时定）。

3. **创建**：`host.createRectangle(x,y,width,height)` → 中心定位；width/height > 0。

4. **修改**：`host.modifySelection` 的 width/height 为绝对尺寸、**中心锚定**缩放；deltaX/deltaY 为整体平移（y 向上为正）。

5. **结果**：`ShapeSnapshot.PositionX/Y` = 中心点（文档单位、y 向上）；Width/Height = 尺寸。契约补写上述语义说明（字段不变，validator 兼容）。

6. **换算公式**（JSX 内实现，示意）：

* PS（画布高 H，y 向下）：left = x − w/2；top = H − y − h/2。**探测修正：`selection.select()` 纯数字按像素解释**，故传值前须把文档单位换算成像素（72ppi 下 mm×72/25.4），或改用带单位的 UnitValue 字符串。

* AI（y 向上，点）：bounds = \[x − w/2, y + h/2, x + w/2, y − h/2]（left, top, right, bottom）。**探测修正：geometricBounds 固定为点**，须先把文档单位换算成点再赋值。

* CDR 创建：CreateRectangle2(x − w/2, y − h/2, w, h)（探测证实输入=左下角+宽高，文档单位直传）。

* CDR 修改（中心锚定，探测证实的实现路径）：先记 cX=CenterX、cY=CenterY → 赋 SizeWidth=w、SizeHeight=h（锚定左缘/顶缘）→ 回写 CenterX=cX、CenterY=cY（探测证实可写且整体移动）。deltaX/deltaY 平移用 PositionX/Y += delta，与锚无关、不受影响。

* CDR 快照：x/y 改取 CenterX/CenterY（现 `ShapeSnapshot.FromShape` 直取 PositionX/Y=左上角，属已验收行为变更，实现时须复测）。

* AI 快照读序修复：left=gb\[0]、top=gb\[1]、right=gb\[2]、bottom=gb\[3]；取 geometricBounds 而非 visibleBounds（后者含描边外扩 ±0.5）。

## 4. 疑似问题 → 探测结论（2026-11-21 实机证实）



1. **AI 快照 bounds 读序写反：证实**。探测矩形 geometricBounds=\[20,50,60,30]（left=20, top=50, right=60, bottom=30），顺序 \[left,top,right,bottom]、y 向上；现有 JSX 把 \[0] 当 top、\[1] 当 left、\[3] 当 right、\[2] 当 bottom，y 向上时 `aiRight(=bottom) <= aiLeft(=top)` 恒成立，**选区快照恒为 null**（与 M2 当时文档里有矩形却显示 0 对象互证），不是"宽高互换错值"。另证实 visibleBounds 含描边外扩 ±0.5，快照应取 geometricBounds；AI 脚本坐标固定为点（artboardRect=\[0,792,612,0] 亦为点）。

2. **PS 快照单位：证实**。`selection.select()` 纯数字=像素；bounds 的 UnitValue 数值随标尺单位；顺序 \[left,top,right,bottom]、y 向下；`documents.add` 尊重标尺单位但整数像素取整（200mm→200.025mm）；72ppi 下 mm↔px = ×72/25.4。与 DocumentUnit 报告口径一致。

3. **CDR 输入/输出口径：证实并修正原假设**。CreateRectangle2(1,1,2,1)（cdrInch）→ PositionX/Y=(1,2)=**左上角**（LeftX=1, TopY=2, RightX=3, BottomY=1）；CenterX/Y=(2,1.5)=中心；SizeWidth/Height=2/1。即输入=左下角+宽高，PositionX/Y≠中心。

4. **CDR 修改锚定点与中心可写性：新增证实**（c4-probe-cdr-anchor）。SizeWidth=4 后 LeftX/PositionX 不变（**左缘锚定**）；SizeHeight=3 后 TopY/PositionY 不变（**顶缘锚定**，y 向上即向下扩展）；CenterX=5 / CenterY=5 赋值成功且整体移动（LeftX=3 / TopY=6.5，算术闭合）。→ 方案 A 的中心锚定缩放 = 记中心→改尺寸→回写中心，路径可行。

## 5. 实机探测计划（已于 2026-11-21 执行完毕）

原则：只读优先；确需写入时，一律在**新建空白临时文档**里画测试矩形，不碰你的任何现有文件；每步截图留证。



1. CDR：新建临时文档 → 创建已知参数矩形 → 读快照 PositionX/Y 与属性栏对照，确认输入 / 输出口径。**已完成**（ProbeC4/b/c；因主桌面实例占用 WebView2 报 0x800700AA，改走 VBA 脚本编辑器执行；临时文档已关闭不保存）。

2. PS：新建临时文档 → 读标尺单位 / 画布尺寸 → 手动画一个已知矩形 → 读选区 bounds，确认顺序 / 单位 /y 方向。**已完成**（文件>脚本>浏览 载入 probe-ps-semantics.jsx；第三方插件更新弹窗已取消，不更新不登录）。

3. AI：同 PS；重点验证 §4.1 的 bounds 顺序与 y 方向。**已完成**（文件>脚本>其它脚本 载入 probe-ai-semantics.jsx；启动时崩溃恢复框点确定保留用户恢复文档，未碰未关）。

4. 探测结论回写本稿 §4，若推翻 §3 假设，先修订再进入实现。**已完成**：§2/§3/§4 已按实机修订（CDR 快照口径、修改锚定、PS 像素解释、AI 点单位与读序）。

## 6. 决策通过的判据



* [x] 用户确认方案（A/B/C 之一）与 §3 规则。（2026-11-21 选 A）

* [x] 三宿主探测完成，§4 疑似问题全部证实或排除，证据存档。（2026-11-21，五份证据 txt + 三份脚本）

* [x] `bridge.v1.json` 补语义说明，validator PASS，`--check` 类漂移检查通过。（步骤 0 完成，16 commands / 28 fixtures / 26 error codes）

* [x] 之后 C4 实现（JSX 受控写入 + 授权门禁 + 测试 + 真实宿主验收）另行立项批准。（2026-11-21 已批准，步骤 1-3 完成，步骤 4-6 进行中）

## 7. 风险与回退



* 方案 A 会改变 CDR 创建命令的输入含义（左下角→中心）：属 0.1.x 早期阶段的可接受变更，但必须复测 CDR 创建 / 修改并更新证据；回退 = 撤销该处换算即可。

* **CDR 快照改读 CenterX/CenterY 属已验收行为变更**（现 FromShape 报左上角）：面板显示与历史证据口径跟着变，实现时须复测并更新 M1/M2 相关证据说明。

* **AI JSX 读序修复会改变 M2 只读快照数值**（此前选区快照恒为 null）：M2 “面板能加载” 的验收结论不变，但数值正确性证据需重出。

* AI/PS 换算若探测发现与假设不符，以实机为准修订公式，不硬套 API 文档。

* 本稿阶段零代码改动，无回退负担。

## 8. 实施记录（2026-11-21，分支 feat/c4-semantics）

步骤 0 — 契约漂移修复：`node contracts/validate.mjs` 实跑发现 C3-B 遗留 FAILED(7)（`cloud.status/login/activate/logout` 未登记、`ONLINE_REQUIRED`/`ENTITLEMENT_REQUIRED`/`CLOUD_NOT_CONFIGURED` 三错误码缺失）。已补登四命令与 payload、新增 `CloudStatusResult`、补三错误码；复跑 PASS：16 commands / 28 fixtures / 26 error codes。

步骤 1 — CDR 语义落地：`HostModels.FromShape` 改取 `CenterX/CenterY`；`CdrHostAdapter` 创建改 `CreateRectangle2(x - width/2, y - height/2, width, height)`；修改改为「记 CenterX/CenterY → 赋 SizeWidth/SizeHeight → 回写中心 → 再叠加 delta」。`dotnet build -c Release -p:Platform=x64` 0 警告 0 错误；`Test-Cdr2024ManagedLoad.ps1`（Windows PowerShell 5.1）21 项全 PASS。

步骤 2 — CDR 实机复测（CDR 25.0.0.230，文档单位 cdrInch，页面 mm）：创建 2/1.5 → 属性栏 X 50.8 / Y 38.1 mm、W 50.8 / H 25.4 mm；只改宽 3 in → 中心不变、W 76.2 mm；ΔX 0.5 in → X 63.5 mm 且尺寸不变；画布焦点一次 Ctrl+Z 回退平移、保留前一次改宽。证据见 `evidence/c4-cdr-host-verify-20261121.txt` 与 4 张截图。

步骤 3 — Adobe 只读语义：AI 读序改 `left=gb[0] top=gb[1] right=gb[2] bottom=gb[3]`、校验改 `right>left && top>bottom`；快照改报中心并按 `rulerUnitFactor` 点→标尺单位换算；PS 改 `PositionX=(l+r)/2`、`PositionY=doc.height-(t+b)/2`。`node --check` 语法 PASS，契约 validate PASS。真机数值待步骤 4 门禁阶段一并复测。

授权侧回归：`DesignStudio.LicensingProbe --cloud` 30 项全 PASS（先把 `server/.local` 探针配置密码由过期的 16 位同步为当前 8 位，并补发未使用激活码 `ACT-PROBE-20261121D`），证明 C4 坐标改动未影响在线-only 门禁、RS256 验签与 DPAPI 会话。证据 `evidence/c4-license-probe-20261121.txt`。

步骤 4 — Adobe 门禁闭环（2026-11-22，PS 2026 27.9.1）：CEP 内三探针 PASS（`origin=file://`、`storage=ok previous=2026-11-21T12:11:11.932Z` 跨重启持久、`subtle=present rsa2048-pkcs1-sign-verify=true`、`fetch=ok status=200 acao=none`）。新增 `js/cloud.js` 授权客户端（login / 设备注册 / challenge / 签名 / 激活 / status / LicenseToken RS256 验签 / ensureAccess），`index.html` 加"在线授权"卡片与"环境探针"。

四处工程修正（均为实测暴露）：
- 信任集 `fetch("keys/license-keys.json")` 在 `file://` 下失败 → 新增 `keys/license-keys.js` 内联 `window.DesignStudioTrustKeys`，客户端优先内联、XHR 回退、最后 fetch。
- 面板 GUI 在本机不可脚本驱动（多次点击/键盘/滚轮/滚动条均无日志新增；`--remote-debugging-port` 被 CEP 忽略；`--enable-nodejs` 未生效）→ 改用 `js/diag.js` 落盘：Node 优先、失败降级 ExtendScript（`DS_DIAG_APPEND`），日志写 `%APPDATA%\DesignStudioCep\panel-diag.log`；ExtendScript 必须 `file.write(text + "\n")`（`writeline` 写 UTF-8 得 0 字节）。
- 服务端未监听 3000（面板报 `Failed to fetch`）→ `server/src/main.ts` 加 `enableCors`（本机 PoC 全放开，注释标明正式需收紧），`npm run build` 后 `node dist/main.js` 启动。
- 设备上限：撤销 3 台测试设备（`dev_c19c0f52…`、`dev_90b5fb87…`、`dev_beefa311…`），保留用户真实 CDR 设备 `dev_8ecdebf6…`；新激活消耗一次性开发码 `ACT-CEP-20261122A`。

方案 A（本地开发凭据 + 启动自动自检）：`%APPDATA%\DesignStudioCep\dev-session.json`（email/password/activationCode，不进仓库、不进安装包）→ `devBootstrap()` 自动登录；若带激活码且未授权，继续注册设备并激活，随后自动刷新快照。

闭环证据（`panel-diag.log`，全文见 `evidence/c4-cep-gate-ok-20261122.txt`）：

```
panel boot node=off href=file://…/com.designstudio.cep/index.html
bridge.hello host=Adobe Photoshop 2026 version=27.9.1
capabilities=host.getSnapshot
refresh: gate check start
refresh: gate ok, request snapshot
host.getSnapshot doc=c4-cdr-modify-center-20261121.png page=Canvas layer=图层 1 selection=0
file=C:\…\docs\archive\m3\evidence\c4-cdr-modify-center-20261121.png
```

截图 `evidence/c4-cep-gate-ok-20261122.png` 显示面板"账号 local-admin@example.test / 已授权 lic_4434b5a2…"（同一屏另有一第三方扩展 xmxr 的 JavaScript Confirm 遮挡左侧，与本扩展无关）。同时证明：LicenseToken 验签与 entitlement+capability 双重门禁在 CEP 内生效、授权后可正常读取宿主快照（含文档/页面/图层/选区数与文件路径）。

步骤 5 — Adobe 受控写入（2026-11-22，同一 PS 2026 实例）：JSX 实现 `host.createRectangle` 与 `host.modifySelection`，capabilities 由 `["host.getSnapshot"]` 扩为三项。

- 单位：写入前按 `doc.resolution` 把文档单位换算成像素（C4 探测结论：`selection.select()` 纯数字按像素解释），换算式 `pxPerUnit` 覆盖 mm/cm/in/pt/pc，其余按 1:1。
- 坐标：契约“中心 + 宽高、y 向上” ↔ PS“左上原点、y 向下”，`top = H − y − h/2`、`bottom = H − y + h/2`。
- 选区：两点矩形在 PS 2026 会被当成空选区（首次实测 `EMPTY_SELECTION` 即此因），改传四角点顺时针序列；`SelectionType.REPLACE` 不接受时退回单参调用。
- 修改：`modifySelection` 先读当前中心与尺寸，改宽高/叠 delta 后再按中心重算，等价 CDR 的“记中心→改尺寸→回写中心”。
- 错误码复用契约已有：`NO_DOCUMENT` / `NO_SELECTION` / `EMPTY_SELECTION` / `INVALID_ARGUMENT` / `HOST_DISPATCH_FAILED`。
- 面板侧 `ALLOWED_COMMANDS` 白名单登记三条命令；新增 `%APPDATA%\DesignStudioCep\selftest.json` 自动流程（`auto=true` 时启动即跑一遍建矩形→改宽→平移，正式包不带）。

顺带修掉两个真缺陷（都是本轮门禁/自检实测暴露，不是新需求）：
1. `POST /auth/refresh` 漏带 `Idempotency-Key` → token 过期后整条门禁报 `INVALID_ARGUMENT`（面板日志 `cloud.status failed code=INVALID_ARGUMENT msg=Idempotency-Key header is required`）。已补 `newIdempotencyKey()`。
2. `devBootstrap` 对“已注册设备”仍重试激活码 → 已消耗的码反复撞服务端并顺带清空本地权益，表现为 `ENTITLEMENT_REQUIRED`。改为仅在没有 `deviceId` 时才激活。

实机结果（`evidence/c4-cep-write-selftest-20261122.txt`，面板日志原文）：

```
selftest start
selftest: gate ok
selftest create ok: x=300 y=200 w=200 h=120 type=selection
selftest modify ok: x=300 y=200 w=320 h=120 type=selection
selftest translate ok: x=350 y=170 w=320 h=120 type=selection
host.getSnapshot doc=c4-cdr-modify-center-20261121.png page=Canvas layer=图层 1 selection=1
```

判据全部满足：只改宽→中心与高不变；`deltaX=+50 / deltaY=-30`→位置平移、尺寸不变；写入后快照 `selection=1`。截图 `evidence/c4-cep-write-selftest-20261122.png`（面板：PS 2026 / .png / 图层 1 / 1 个对象 / px / 已授权 `lic_4434b5a2…`），画布侧截图 `evidence/c4-cep-write-canvas-20261122.png`。

步骤 6 — 全量回归（2026-11-22）：

- `node contracts/validate.mjs` → `PASS: 16 commands, 28 fixtures, 26 error codes`
- `npm test`（server）→ `Test Suites: 4 passed, 4 total; Tests: 16 passed, 16 total`
- `dotnet build -c Release -p:Platform=x64`（CDR 插件）→ 0 警告 0 错误
- CEP 三个 js + JSX 语法检查 → PASS

剩余：正式包需移除 `--enable-nodejs`/`--mixed-context`、`js/diag.js`、`devBootstrap`、`dev-session.json`、`selftest.json` 流程与 `main.ts` 的全放行 CORS。本轮按约定不出安装包。（步骤 4-6 已提交 `612cd5e`。）

步骤 7 — AI 2026 实机三步（2026-11-22，追加项②，Illustrator 30.0.0）：复用同一套 selftest 取证流程，在真实 AI 内跑通建矩形→只改宽（中心锚定）→Δ 平移。

- 设备与门禁：AI 面板首启注册为第 3 台设备 `dev_5da37cb7…`（先撤销旧 PS 探针设备 `dev_6e1f4607…` 腾名额，未动真实 CDR 设备），用补发激活码 `ACT-CEP-20261122B` 激活；license `lic_ea3e3a0f…` active，entitlement 含 `host.illustrator`。启动时 access token 已过期（`accessLeftMs=-295463`），refresh 自动续期成功——顺带复验了步骤 5 的 Idempotency-Key 修复。
- 目标文档控制：AI 启动时崩溃恢复文档会抢活动窗口，selftest 新增 `activate` 字段按文档名切到测试画布（`selftest activate ok: c4-cdr-modify-center-20261121.png`），找不到即中止，避免写进用户恢复文档。恢复文档里首轮误落的测试矩形已按 bounds 签名核对后移除，复查 0 残留。
- **本文档标尺为 mm**（factor=72/25.4≠1），比 PS 的 px 文档更严格地验证了单位换算。

实机结果（`evidence/c4-cep-ai-selftest-20261122.txt`，面板日志原文）：

```
selftest activate ok: c4-cdr-modify-center-20261121.png
selftest create ok: x=300 y=200 w=200 h=120 type=selection
selftest modify ok: x=300 y=200 w=320 h=120 type=selection
selftest translate ok: x=350 y=170 w=320 h=120 type=selection
host.getSnapshot doc=c4-cdr-modify-center-20261121.png page=画板 1 layer=图层 1 selection=1
```

与 PS / CDR 判据完全同值：只改宽→中心与高不变；Δ(50,−30)→位置平移、尺寸不变；快照 selection=1。截图 `evidence/c4-cep-ai-panel-20261122.png`（面板：AI 2026 / 30.0.0 / .png / 画板 1 / 图层 1 / 1 个对象 / mm / 已授权 `lic_ea3e3a0f…`）、`evidence/c4-cep-ai-canvas-20261122.png`（控制栏 W=320mm H=120mm + 选中矩形；同屏有 CorelDRAW 窗口遮挡中部，属环境遮挡不影响判读）。

本轮在 AI 侧又修掉两个真缺陷（COM 直注只读/受控探针证实，探针只动我们自建对象）：

1. **快照换算方向写反**：`geometricBounds` 恒为点、`rulerUnitFactor` 返回"每文档单位多少点"，故点→文档单位应**除** factor，旧代码乘 factor。mm 文档下 200mm 被报成 1607.043mm（=200×factor²）。步骤 3 探针文档是 px/pt（factor=1）乘除同值，所以此前未暴露。已改除。
2. **AI 2026 的 `geometricBounds` 赋值静默无效**：不报错但值不变（COM 实测 set=ok 而 before==after），导致改宽/平移"成功但没写进去"。改用 `width`/`height` 赋值（锚定左上）+ `position=[left,top]` 回写（精确；不用 left/top 单赋值，pixelAligned 对象会被吸附半像素 +0.5）。净效果等价中心锚定、保留对象身份。另加"写后读回与请求比对（容差 0.05 文档单位）"闸，静默无效今后会报 `HOST_DISPATCH_FAILED` 而不是假成功。

补充证实（COM 探针 + 撤销探针）：

- **撤销粒度**：每条 modify 命令恰为 1 个撤销步（undo1 回退平移得 300/200/320/120，undo2 回退改宽得 300/200/200/120），redo 复原 350/170/320/120。"一次撤销"声明成立（AI 按脚本调用归组）。
- **原点口径**：`geometricBounds`/`position` 以**标尺原点**为参考（本文档 `rulerOrigin=(663,119)`pt，即标尺原点曾被移动）；AI 控制栏 X/Y 则以**画板左上、y 向下**报数（本例 583.892/169.019mm），两者差一个原点偏移。桥的读写在标尺原点系内自洽（create→读回精确闭合），与契约"原点=各宿主文档原点"一致；对照控制栏数字时须先换算原点，勿误判为缺陷。
- 对象真实 bounds 复核：`gb=[538.5827,651.9685,1445.6693,311.8110]`pt ÷ factor = 中心 (350,170)mm、320×120mm，与日志一致。

回归：`node contracts/validate.mjs` PASS（16/28/26）；JSX 与 app.js 语法检查 PASS。PS 分支逻辑本轮未改动（换算/写入修复均在 AI 分支），PS 不重测。

取证完成后已把 `%APPDATA%\DesignStudioCep\selftest.json` 的 `auto` 置 `false` 关掉自动三步（改回 `true` 可复跑；面板每次启动/手动刷新时现读该文件，无需重启）。该文件属本机取证配置，不入库。

步骤 8 — 正式交付包剥离与运行验收（2026-11-22）：

目标是把"能跑通取证"的开发形态与"可以交付"的正式形态分开：源码不删能力，构建时按下述开关收口。

- 运行形态开关：`js/product-mode.js`，开发源默认 `window.__DS_PRODUCT_MODE = false`；`index.html` 在 CSInterface 之前加载它。
- `js/app.js` 三处守卫：`runSelftest()` 直接返回 null（不再读 `selftest.json`）；未授权分支不再调用 `devBootstrap`；`init()` 隐藏 `#envProbe` 按钮且不绑定点击；`diag` 那行自检日志只在开发形态输出。
- `jsx/DesignStudioBridge.jsx` 的 `DS_DIAG_*`/`DS_READ_TEXT` 取证段用 `// DEV-TOOLS-BEGIN`、`// DEV-TOOLS-END` 包住，构建时整段正则剥离。
- 构建脚本 `scripts/Build-AdobeCepRelease.ps1`：只复制 `CSXS/js/jsx/keys/index.html/styles.css` → 删 `js/diag.js` → 剥离 JSX 取证段 → 写 `product-mode.js` 为 true → 删 `index.html` 的 diag 引用 → 删 manifest 的 `CEFCommandLine`（`--enable-nodejs`/`--mixed-context`）与 PoC 注释 → 跑产物断言 → 打 zip。
- 产物断言 `contracts/test-adobe-cep-release.mjs`：解压目录必须无 `CEFCommandLine`、无 node/mixed 参数、`product-mode=true`、无 `diag.js`、无 DEV-TOOLS 标记、JSX 无 `File`/`Socket`、对外 URL 只允许 `127.0.0.1`/`localhost`。源码级 `contracts/test-adobe-cep.mjs` 同步改为"回环白名单 + JSX 分核心/取证两段判"，不是删断言。

产物：`artifacts/releases/DesignStudio-CEP-0.1.0.zip`，11 个根级条目，25630 bytes，SHA-256 `5bacfb7995b61dec644e1342c98d76eeeed47a28d993e240229a6bda72c3f09d`，同名 `.sha256` 随附。两次静态校验均 PASS（源码 13 文件；产物 11 文件）。

**服务端地址与版本口径**：新增 `js/runtime-config.js`（开发源默认 `http://127.0.0.1:3000` + `0.1.3-c4`），`js/cloud.js` 改为读 `window.__DS_CLOUD_BASE_URL` / `window.__DS_APP_VERSION`，只留回环兜底，不再写死业务地址。构建脚本新增 `-ApiBaseUrl`、`-AppVersion`（`-AppVersion` 留空跟随 `-BundleVersion`），重写产物里的 `runtime-config.js`，并强制 manifest 的 `ExtensionBundleVersion`、`Extension Version`、zip 名与上报版本同源，不一致直接拒绝打包。实测：`-BundleVersion 0.1.1 -ApiBaseUrl https://api.example.test` 能产出并通过产物校验；`-AppVersion 0.1.2` 与 `-BundleVersion 0.1.1` 不一致时被 `version mismatch` 拦下。

**踩到的真缺陷（打包层级）**：`Compress-Archive -Path $bundleDir` 会把 `com.designstudio.cep` 当一层目录写进 zip；解压到 `%APPDATA%\Adobe\CEP\extensions\com.designstudio.cep` 后就变成 `com.designstudio.cep\com.designstudio.cep\CSXS\manifest.xml`，CEP 找不到 manifest，面板直接不加载，且菜单项仍会出现（极易误判为"运行时问题"）。修复：改用 `ZipFile.CreateFromDirectory(..., $false)` 不写基目录，并在打包后回读 zip 条目断言无 `com.designstudio.cep/` 前缀、必需文件在根级。

**运行验收（AI）**：正式包装入扩展目录后，AI 2026 从 `窗口 > 扩展功能 > DESIGN STUDIO M2` 打开面板，显示宿主 `Adobe Illustrator 2026 / 30.0.0 / c4-cdr-modify-center-20261121.png / 画板 1 / 图层 1 / 0 个对象 / mm`、`已授权 lic_ea3e3a0f…`、权益 `core.app, host.bridge, host.cdr, host.photoshop, host.illustrator, max.objects`；面板上**没有**"环境探针"按钮；未自动执行 selftest；`panel-diag.log` 长度保持 2221 bytes（正式包不写诊断日志）。证据 `evidence/c5-cep-release-panel-20261122.png`。

**运行验收（PS，2026-11-22 追加）**：PS 2026 `27.9.1` 启动后正式包面板自动出现（PS 记住了上次的面板打开状态），显示宿主 `Adobe Photoshop 2026 / 27.9.1`；打开 `c4-cdr-modify-center-20261121.png` 后点"刷新快照"，文档名、页面/图层 `Canvas / 图层 1`、选区 `0 个对象`、单位 `px` 均正确；在线授权 `local-admin@example.test` / `已授权 lic_4434b5a2…`；同样没有"环境探针"按钮。证据 `evidence/c5-cep-ps-release-panel-20261122.png`。环境说明：这台机器的 PS 在同一位置还装了"星玛渲染工具箱"CEP 面板，会叠在上面遮住我们的面板，需从 `窗口 > 扩展（旧版）` 取消勾选它才能露出；与我们插件无关，不是缺陷。

注意：面板重启后**不会自动弹出**，需从菜单手动打开——这是 CEP 记住"面板关闭"状态，不是缺陷；开发版此前"自动出现"是会话记忆，不是代码行为。

未在本步骤处理（已更新）：`server/src/main.ts` 的 CORS 已由"全放行"收窄为"空 Origin / `null`（CEP `file://`）/ 本机 `127.0.0.1`·`localhost` 放行，其余域名拒绝"，并用 OPTIONS 预检实测（`Origin: null` 与 `http://127.0.0.1:8080` 都返回对应 ACAO，`https://evil.example` 被拒且无 ACAO）；CEP 面板刷新后授权与权益显示正常。真实鼠标人工验收、CDR 2025/2026 隔离冒烟、`tsc --noEmit` 仍未执行。

步骤 9 — hostVersion 三段口径核对（2026-11-23，只读结论，不改代码）：

背景：PS 2026 面板实测显示版本 `27.9.1`（三段），安装包自身版本是 `27.9.1.1`（四段）。此前把它记成 C4 遗留，怀疑"上报少了 build 位"。

结论：**三段上报是正确取舍，不是缺陷**，本轮不修改任何代码。

依据（全部为只读核对）：

- 客户端上报源：`src/DesignStudio.AdobeCep/jsx/DesignStudioBridge.jsx:120` 用 `HostVersion: String(app.version)`，而 Photoshop 的 `app.version` 本身只给三段（`27.9.1`），第四段只存在于安装包/构建号，宿主 API 不暴露。
- 同一口径的第二处：`js/app.js:131` `window.__dsHostVersion = String(info.version || "")`，供 `js/cloud.js:564`/`:594` 在查询发布清单时随请求带上 `hostVersion`。两处同源，不存在"一个三一个四"的不一致。
- 服务端契约：`server/src/admin/admin-ops.dto.ts` 对 `minHostVersion` 使用 `@Matches(/^\d+\.\d+\.\d+$/)`，**只接受三段**。
- 服务端比较：`server/src/ops/releases.service.ts` 的 `compareVersions` 按 `.` 分段、逐段 `Number.parseInt`、缺位补 0，因此 `27.9.1` 可安全与 `27.9.1`/`27.9.2` 比较。

推导：若把上报改成四段（`27.9.1.1`），`minHostVersion` 会因三段正则无法表达同构阈值，发布过滤（`compareVersions(row.minHostVersion, query.hostVersion) <= 0`）反而失去可配置性。

后续若真需要按 build 区分灰度，正确做法是**扩大契约**：先放开 `minHostVersion` 到 1–4 段并同步 `compareVersions`、DTO 校验与 `server/test/admin-ops.e2e-spec.ts` 的用例，再改上报；不要单改客户端。

已知限制（记录，不修）：同一主版本内不同 build（如 `27.9.1` 与 `27.9.1.1`）在当前口径下不可区分。本次真机证据见 `evidence/c3-13-ps-panel-authorized-20261123.png`（面板显示 `Adobe Photoshop 2026 / 27.9.1`）。