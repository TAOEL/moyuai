# 横幅批量制作器验收

## 自动化

- `dotnet build Moyu.Cdr.sln --no-restore`
- `dotnet test tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj --no-build --verbosity minimal`
- `powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError`

## 单元测试覆盖

- `bannerBatchMake` 可由 `BridgeDispatcher` 分发并进入 adapter。
- 合法 payload 保留行数、数量和毫米尺寸。
- 无文档返回 `NO_DOCUMENT`。
- 空数据、非法尺寸、非法颜色和非法数量返回 `INVALID_PAYLOAD`，不进入 adapter。
- WPF 面板中文表头映射为英文标准字段。
- 功能文档门禁包含 `banner-batch-maker`。
- 缺省颜色/样式字段自动套用数据模型默认值，不会把省略可选字段的合法行判为非法。
- `showNote` 缺省为 `false`、`cutMarkMm` 缺省为 `10` 并正确透传到 adapter。
- `cutMarkMm` 越界（如 500）返回 `INVALID_PAYLOAD`。
- 样式分行：`默认` / `单行` 保持单行，`双行` 在语义断点处折成两行且内容无丢失。
- 字号换算与硬边界（`4-160 pt`）正确。
- 开启 `exportAfterMake` 时调用一次批量导出，且只导出本次新增页（`Mode=page`、`PageFrom=原页数+1`、`PageTo=新总页数`）。
- `exportDpi` 越界返回 `INVALID_PAYLOAD`。

## 真实宿主

部署状态（2026-09-26）：

- 已部署到 CorelDRAW 26：`C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\Addons\Moyu.Cdr`。
- `CorelDrw.addon` 已启用，部署 DLL 与 Release 输出 SHA-256 一致。
- CorelDRAW 27 不挂载、不注册、不参与本功能验收，可继续作为日常工作环境运行。

在 CorelDRAW 26 中验证：

- 打开“横幅批量制作器”。
- 粘贴 2-3 行样例数据。
- 执行后每份横幅追加到当前文档新页。
- 页面尺寸按毫米正确设置。
- 布料色、字色、横竖方向和落款位置正确。
- 默认转曲成功，且整个任务可通过 CorelDRAW 撤销。
- 长内容（如 20 字以上）不横向溢出页面左右边界。
- `样式=双行` 生成两行且整体居中，不与落款重叠。
- 规格备注在未勾选时不出现在成品页上。
- 裁切线长度随参数变化，设为 0 时完全不绘制。

## 真实宿主验收记录

| 日期 | 宿主 | 验收项 | 结果 | 证据 |
| --- | --- | --- | --- | --- |
| 2026-11-19 | CorelDRAW 26 (26.2.0.170) | 主文字居中于布料（底色矩形）内 | 已通过 | 用户实机复测：重跑截图同组数据后，内容文字居中在布料内。配套 COM 实测：页面 `5000×700`、底色 `B=0/T=700`、主文字中心 `2500,350`、`textInCloth=True`。 |
| 2026-11-19 | CorelDRAW 26 | 页面尺寸按毫米生效 | 已通过 | COM 回读 `Page.SizeWidth=5000 / SizeHeight=700`，此前缺陷版本停留在 A4 `210×297`。 |
| 待验证 | CorelDRAW 26 | 长内容不横向溢出 / 双行折行 / 备注默认关闭 / 裁切线随参数 | 待验证 | 本次仅确认主文字居中，未逐项复测以上边界。 |

## 未验收边界

- 本功能不启用真实 Docker adapter。
- 本功能不在 CorelDRAW 27 中做写入型验收。
- PLT 拼接、X4 另存和直接批量导出不属于首版验收。
