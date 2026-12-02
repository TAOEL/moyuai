# T-ADMIN-12 模块发布管理验收卡

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：模块发布台账、发布、撤回、Admin 页面与格式校验
- 契约：Admin **51 paths / 58 operations / 54 protected**；策略 v4 **19 个敏感操作**

## 一、交付内容

### 1. 后台接口

| 方法 | 路径 | 权限 | step-up | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| GET | `/admin/modules/releases` | `product.read` | 否 | 按 `moduleKey/channel/status/limit` 查询，最多 100 条 |
| POST | `/admin/modules/releases` | `product.write` | 是 | 发布或覆盖同版本记录，必须带 `reason` |
| POST | `/admin/modules/releases/:releaseId/withdraw` | `product.write` | 是 | 撤回发布，重复调用返回 `repeated=true` |

发布成功和撤回均写 `admin.sensitive_operation`：

- `operation=release.publish`，`actionName=release.publish|release.republish`；
- `operation=release.withdraw`，`actionName=release.withdraw`；
- metadata 带 `reason/moduleKey/host/channel/version/sha256/sizeBytes/signatureKeyId`（撤回不写哈希）。

### 2. 格式校验

服务端在写库前校验：

- 模块必须存在且 `status=active`；`host` 必须与 Module 的 host 一致。
- `channel` 仅 `stable|beta`。
- `version/minHostVersion/minBridgeVersion` 必须是 semver（允许 prerelease/build 后缀）。
- `sha256` 必须是 64 位小写十六进制。
- `sizeBytes` 为 1–512 MiB 的整数。
- `downloadUrl` 必须是 `https://` 且不超过 2048 字符。
- `signature` 为 40–8192 位 base64 字符。
- `signatureKeyId` 为 3–64 位字母、数字、点、下划线或连字符。
- `notes` 最多 4000 字；`reason` 2–256 字。

**签名只做正则格式校验，不做真实公钥验签。** 页面和验收文档都必须明确提示，避免运营误以为包内容已被密码学验证。

### 3. 公开目录行为

`/modules/catalog` 只取 `host + status=published + channel=stable` 中 `publishedAt` 最新的一条。撤回最新 stable 版本后，查询会自动回退到上一条仍为 published 的 stable 记录；beta 不进入公开目录。

### 4. Admin 页面

新增 `/admin-next/module-releases`：

- `product.read` 可查看台账；`product.write` 才显示“发布新版本”和“撤回”。
- 列表展示模块、渠道/版本、最低宿主/桥版本、包大小、SHA-256、下载地址、签名 Key、状态、发布时间。
- 发布抽屉包含全部字段与对应格式校验；撤回弹窗必须填写原因。
- 页面固定展示“签名只做格式校验，未做真实签名验签”警示。
- 服务端返回 step-up 时复用 TOTP 弹窗，验证成功后自动重试。

## 二、验收结果

| 项目 | 结果 |
| :--- | :--- |
| `server npm run build` | PASS |
| `admin.e2e-spec.ts` | **31/31 PASS** |
| `admin-web npm test` | **26/26 PASS** |
| `admin-web npm run build` | PASS |
| `validate-admin-api.mjs` | PASS，51/58/54 |
| `validate-admin-policy.mjs` | PASS，19 个敏感操作 |

admin e2e 新增用例覆盖：

1. owner 无 step-up 发布 403。
2. step-up 后发布 stable/beta 三个版本成功。
3. 列表可按 moduleKey/channel 过滤，stable 顺序正确。
4. 非法 SHA、非法签名、非 https 下载地址均 400。
5. auditor 有 `product.read` 可读，但发布 403。
6. 公开目录返回最新 stable `2.0.0`。
7. 撤回 `2.0.0` 后公开目录回退到 `1.0.0`，重复撤回 `repeated=true`。
8. 发布审计含 reason、moduleKey、version。

浏览器实测（owner，`local-admin@example.test`）：

- 列表显示真实模块 `module.ai.translate` 的 `stable 9.0.0` 与 `beta 9.1.0-beta.1`，两条均可撤回（图 #20）。
- “发布新版本”抽屉打开，模块 Key、宿 host、渠道、版本、最低宿主/桥、SHA-256、包大小、Key ID、下载地址、签名、说明、原因字段齐全（图 #21）。

## 三、边界与未做

- 签名只验格式，不验真实签名；没有接入发布流水线或对象存储上传。
- 同版本重复发布会覆盖原记录并重写 `publishedAt`，审计区分 `release.republish`；没有版本历史分支。
- 撤回只改 `ModuleRelease.status`，不删除记录，也不回滚用户已下载的包。
- `/modules/catalog` 只会回退到仍为 published 的 stable，不能自动选择“旧版本号最大”之外的策略。
- 页面不做模块下拉搜索；moduleKey 需手工精确输入，避免为发布页额外开放模块列表权限。
