# M3-C 部署密钥基线（单机 VPS + 宝塔）

> 版本：1.0
> 日期：2026-11-21
> 状态：**ACCEPTED FOR EARLY DEPLOYMENT / KMS-HSM DEFERRED**
> 适用：单台 VPS、单实例 NestJS、PostgreSQL、宝塔面板
> 关联：`M3_C_C2_ADMIN_IMPLEMENTATION.md`、`08_AI_AGENT_RULES_DECISIONS.md` D39

## 1. 决策

- C2 只验收 Admin 服务端控制面，**Admin UI 不纳入 C2**，转后续独立任务。
- 生产密钥托管采用**受管文件基线**：密钥放在 Web 根目录之外的受控目录，文件权限 600，目录 700，离线加密备份。
- **KMS/HSM/secret manager 明确 DEFERRED**：当前单机部署不引入。
- 本文基线只覆盖“单机、少量运维人员、无等保合规要求”的早期阶段，不等于生产级密钥托管完成。

## 2. 目录与权限

统一目录：

```bash
/www/server/designstudio-secrets/
```

目录内文件：

| 文件 | 内容 | 权限 |
|---|---|---|
| `admin.env` | `ADMIN_MFA_ENCRYPTION_KEY` / `ADMIN_MFA_ENCRYPTION_KEYS` / `ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID` | 600 |
| `license-online-private.pem` | 在线 LicenseToken 签名私钥 | 600 |
| `license-offline-private.pem` | OfflineGrant 签名私钥 | 600 |
| `backup/` | 本地临时备份，最终必须复制到异地 | 700 |

要求：

- 目录所有者必须是运行 NestJS 的专用用户，不要用 `root` 跑应用。宝塔默认常用 `www`，按实际运行用户调整。
- 目录和文件都不能位于 `/www/wwwroot` 网站根目录内，不能被 Nginx 静态目录访问。
- 不允许把密钥放进 Git、发布 zip、宝塔“网站备份”公开目录或聊天记录。

```bash
install -d -m 700 -o www -g www /www/server/designstudio-secrets
chmod 700 /www/server/designstudio-secrets
chmod 600 /www/server/designstudio-secrets/*
```

## 3. 注入方式

密钥不写进代码目录的 `.env`，由进程环境注入。systemd 示例：

```ini
[Service]
User=www
WorkingDirectory=/www/wwwroot/designstudio-cloud/server
EnvironmentFile=/www/server/designstudio-secrets/admin.env
ExecStart=/usr/bin/node dist/main.js
```

宝塔 Node 项目如果通过面板启动，优先在启动脚本里 `set -a; . /www/server/designstudio-secrets/admin.env; set +a` 后再启动；不要把私钥粘贴进面板的可视化环境变量表单。

同一次部署的所有实例必须使用同一套 MFA key ring 和同一对签名密钥。

## 4. 备份与恢复

必须同时备份：

1. PostgreSQL 数据库
2. `/www/server/designstudio-secrets/` 整个目录
3. 应用 `.env` 中的非密钥配置

备份要求：

- 密钥目录打包后加密，例如 `tar` + `openssl enc -aes-256-cbc -pbkdf2`，或使用 restic。
- 至少一份在异地，不要只留在这台 VPS。
- 每季度做一次恢复演练，确认能启动、能解密 MFA、能签发 License。

丢失 MFA 加密密钥的后果：所有 AdminPrincipal 的 MFA secret 无法解密，只能重新 bootstrap 管理员。
丢失 online 私钥：无法签发新的 LicenseToken。
丢失 offline 私钥：无法签发新的 OfflineGrant。

## 5. 轮换

### 5.1 MFA 密钥

1. 生成新 key，加入 `ADMIN_MFA_ENCRYPTION_KEYS`，设置 `ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID` 为新 id。
2. 重启服务。
3. 运行 `npm run admin:mfa-rekey`，确认 `rotated` 数量。运行前先注入同一份 `admin.env`，并确保 `DATABASE_URL` 指向目标库。
4. 再运行一次，确认 `rotated=0`。
5. 确认没有旧 key id 的密文后，再从环境移除旧 key。

### 5.2 License / Offline 签名私钥

走已有的双人审批：

```bash
npm run admin:key-rotate -- <approvalId> <privateKeyFile>
```

旧公钥按 KeyProvider 规则继续验签，直到旧 Token 过期。私钥文件用完不要留在临时目录。

### 5.3 密钥泄露

- 立即停止签发，撤下泄露密钥。
- 轮换 MFA key 并执行 rekey。
- 撤销所有 Admin session，强制重新登录。
- 评估已签发 Token 的影响，必要时缩短 TTL 或提前换 key。
- 记录事件、时间和处理人；不要删除日志。

## 6. 宝塔与主机加固

- 面板开启二次验证，修改默认端口，限制来源 IP。
- SSH 使用密钥登录，禁用密码登录。
- 防火墙只开放 80/443 和受限制的 SSH 端口；PostgreSQL 5432、Nest 3000 只监听 `127.0.0.1`。
- Nginx 只反代 API，开启 HTTPS，关闭目录浏览，禁止访问 `.env` 和密钥目录。
- 不使用 PHP 就关闭相关服务；面板、数据库、Node 依赖定期更新。
- 数据库使用独立账号和强密码，定期备份并验证恢复。

## 7. 验收清单

- [ ] `/www/server/designstudio-secrets` 目录 700，文件 600，所有者与运行用户一致。
- [ ] `curl https://<域名>/.env` 返回 404，密钥目录不可通过 HTTP 访问。
- [ ] 服务重启后 Admin MFA 可正常登录，`npm run admin:mfa-rekey` 可幂等执行。
- [ ] 数据库、密钥目录均已异地备份，且完成一次恢复演练。
- [ ] 面板二次验证、SSH 密钥登录、防火墙端口收敛已生效。
- [ ] 没有密钥出现在 Git、发布包、面板明文日志或聊天记录中。

## 8. 未覆盖 / 升级触发

本文不覆盖：KMS/HSM、密钥访问审计、双人密钥 custody、合规等保、多实例密钥分发。

出现以下任一情况，升级到云 KMS/HSM 或专业密钥托管：

- 多人长期运维，需要密钥访问审计
- 多台服务器或多实例部署
- 有合规、等保或客户审计要求
- 发生过密钥泄露或接近泄露事件
- 签发量增长到需要严格权限分离

升级前，本文基线仍是当前部署的唯一依据；不得把 KMS/HSM 写成已实现。
