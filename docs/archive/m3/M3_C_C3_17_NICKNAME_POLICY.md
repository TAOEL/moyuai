# C3-17 昵称内容校验（displayName）

> 2026-11-23。昵称此前只校验长度 1–80，纯 emoji、控制符、违禁词、手机号都能直接注册或改名；本次补上内容校验，注册与改昵称共用同一套规则。

## 1. 交付内容

| 项 | 位置 |
| :--- | :--- |
| 校验规则 | `server/src/content-safety/content-safety.service.ts` → `validateNickname()` |
| 注册接入 | `server/src/auth/auth.service.ts` → `register()`（限流之后、幂等之前） |
| 改名接入 | `server/src/auth/auth.service.ts` → `patchMe()`（upsert 之前） |
| 请求契约 | `server/src/auth/auth.dto.ts` → 新增 `PatchProfileDto`（`displayName` 可选，`@Length(1,80)`） |
| 控制器 | `server/src/auth/auth.controller.ts` → `MeController.patchMe` 改用 `PatchProfileDto` |
| 模块依赖 | `server/src/auth/auth.module.ts` → `imports: [ContentSafetyModule]` |
| 单测 | `server/test/unit/nickname-policy.spec.ts`（10 用例） |
| e2e | `server/test/app.e2e-spec.ts` → 注册 4 类违规 + 1 条正常、`PATCH /me` 违规 400 与正常 200 |

## 2. 规则与判定顺序

| 顺序 | 规则 | 命中原因码 |
| :--- | :--- | :--- |
| 1 | 去首尾空白（含全角空格 U+3000） | —（清洗后继续判定） |
| 2 | 清洗后为空 | `empty` |
| 3 | 含 C0/C1 控制符、零宽字符（U+200B–200D、U+2060、U+FEFF） | `control-character` |
| 4 | 不含任何汉字/字母/数字（`\p{L}`、`\p{N}`） | `symbols-only`（纯 emoji、纯标点都落这里） |
| 5 | 复用内容安全：违禁词四类 | `prohibited:fraud` / `prohibited:gambling` / `prohibited:adult` / `prohibited:contraband` |
| 6 | 复用内容安全：链接超 3 条 / 单字符重复 30 次以上 | `link-flood:N` / `spam:repeated-characters` |
| 7 | 复用内容安全：命中手机号 / 身份证 | `nickname-pii:phone` / `nickname-pii:id-card`（**昵称场景升级为拒绝**） |
| 8 | 长度 1–80（DTO `@Length`，按 UTF-16 计长，emoji 算 2） | `INVALID_ARGUMENT`（DTO 层先拦） |

`reasons` 非空即拒绝：抛 `AppError("INVALID_ARGUMENT", "Nickname rejected by content policy", { reasons })`；`details.reasons` **只给类别，不回显违规词**，避免把违禁词原样回给客户端。

## 3. 三条产品口径

**纯 emoji 昵称拒绝（用户拍板）。** 昵称是面板上要被人念、被人搜的标识，"🐱🎉"这类无文字信息的名字在客户列表里等于无名氏，因此第 4 条要求至少一个文字类字符。

**手机号/身份证在昵称里直接拒绝，不打码。** 反馈正文采用"打码入库"（存 `138****0000`），因为原文有价值；昵称打码后既难看也失去意义，还等于对外宣告"这人拿手机号当名字"，所以走拒绝。

**存量旧昵称不回溯。** 校验只作用于新注册与新改名，历史数据保持原样——回溯清洗要动线上数据、且会突然改掉用户已习惯的展示名，风险大于收益。

## 4. 错误契约

| 场景 | 状态码 | code | details |
| :--- | :--- | :--- | :--- |
| 长度 0 或 >80 | 400 | `INVALID_ARGUMENT` | 字段校验信息（DTO 层） |
| 内容规则命中 | 400 | `INVALID_ARGUMENT` | `{ reasons: [...] }` |
| 合法昵称 | 201 / 200 | — | `user.displayName` 为**清洗后**的值 |

注册链路把校验放在限流之后、幂等之前：违规请求不占用幂等键，用户改个合法名字用同一个 `Idempotency-Key` 重试不会撞"键已使用"。

## 5. 测试与验证

| 项 | 命令 | 结果 |
| :--- | :--- | :--- |
| 编译 | `npm run build` | 通过 |
| 单测 | `npx jest test/unit --runInBand` | 6 suites / 30 tests PASS（新增 10） |
| e2e | `npx jest --config ./test/jest-e2e.json --runInBand` | 6 suites / 66 tests PASS（新增 2） |
| 运行实例 | `POST /auth/register`（`🐱` / `刷单王`，主服务 pid 57324） | 均 400 `INVALID_ARGUMENT`，reasons 分别为 `symbols-only` / `prohibited:fraud` |

e2e 覆盖的具体断言见 `docs/archive/m3/evidence/c3-17-nickname-20261123.txt`。

## 6. 边界与遗留

- 只做本地规则版：违禁词表、URL 计数、刷屏阈值与反馈共用一份，不引入云端审核；词表扩充会自动作用于昵称。
- 长度仍按 UTF-16 计（沿用现契约），emoji 重的名字实际可用字符数更少；如需按"字"计长需单独改 DTO 与前端提示。
- 前端面板尚未做昵称输入的即时预校验，提交后按 `INVALID_ARGUMENT` 提示；如需输入框即时反馈，另开前端项。
- 未做昵称唯一性/敏感词拼音变体（如全角字母、谐音）识别；`check()` 的 `toLowerCase` 只处理大小写。
