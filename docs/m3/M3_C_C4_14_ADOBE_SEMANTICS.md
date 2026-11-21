# DESIGN STUDIO・C4-14 跨宿主坐标 / 单位 / 结果语义（决策稿）

> 日期：2026-11-21
> 状态：
>
> **方案 A 已确认（2026-11-21）/ 三宿主实机探测 PASS（2026-11-21）/ 实施中（步骤 0-3 完成，4-6 待做）**
>
>  —— 契约已补语义（`node contracts/validate.mjs` PASS）；CDR 创建/修改/平移/撤销已实机复测；Adobe 面板只读语义已改（静态语法 PASS），门禁与写入待步骤 4-6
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

**探测证据存档（2026-11-21，pip 虚拟桌面实机）**：`docs/m3/evidence/c4-probe-ps-20261121.txt`、`c4-probe-ai-20261121.txt`、`c4-probe-cdr-20261121.txt`、`c4-probe-cdr-center-20261121.txt`、`c4-probe-cdr-anchor-20261121.txt`；脚本 `scripts/probes/probe-ps-semantics.jsx`、`probe-ai-semantics.jsx`、`probe-cdr-semantics.bas`（ProbeC4/b/c）。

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

剩余：步骤 4（CEP 三探针 + cloud UI + 授权模块）、步骤 5（Adobe 写命令与真实宿主证据）、步骤 6（全量回归与文档收尾）。本轮按约定不出安装包。