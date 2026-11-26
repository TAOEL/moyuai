# 批量排版跳第1行语义修正记录

## 症状

用户指出“模板本体直接使用第一行数据”的表述不完整：模板本体本身应归入排版范围，但 `跳第1行` 勾选时，模板本体应使用第二条数据；未勾选时才使用第一条数据。

## 根因

`DynamicCorelDocumentAdapter` / `TypedCorelDocumentAdapter` 的排版循环已经把 index 0 作为模板本体、index 1 起复制，但 Core 服务层没有根据 `skipFirstRow` 生成有效数据行；同时 WPF 导入曾把 `跳第1行` 同时用于“第一行作为表头”，导致导入语义和生成语义混在一起。

## 修复

- `BatchLayoutService` 在构建 `BatchLayoutOptions` 时先按 `skipFirstRow` 裁剪有效数据行，adapter 接收的 `Rows[0]` 即模板本体应使用的数据。
- `DetectToolRuntimeService` 按同一规则计算有效 `rowCount`，避免状态栏和执行层口径不一致。
- `BatchLayoutPanel` 文件/多行粘贴导入固定第一行作为表头，`跳第1行` 只影响生成；执行进度起始总数改为有效数据行数。
- 单元测试新增勾选跳行、不勾选跳行、跳行后无可排版数据三类场景。
- 同步 `CHANGELOG.md`、`docs/BRIDGE_API_CONTRACT.md`、`docs/features/batch-layout/CONTRACT.md`、`docs/features/batch-layout/FLOW.md`。

## 验证

- `dotnet build QiTuCDR.sln --no-restore` 通过，0 警告，0 错误。
- `dotnet test QiTuCDR.sln --no-build` 通过，143 个测试全部通过。
- `dotnet build QiTuCDR.sln -c Release --no-restore` 通过，0 警告，0 错误。
- `dotnet test QiTuCDR.sln -c Release --no-build` 通过，143 个测试全部通过。

## 部署状态

未部署到 CDRv26，因为检测到 CorelDRAW 26 仍在运行：

- PID 1260: `C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\CorelDrw.exe`

需用户关闭 v26 后再执行 Addons 部署，避免 DLL 占用和宿主稳定性问题。
