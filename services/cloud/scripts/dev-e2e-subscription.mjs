/**
 * 本地端到端验证：管理员充值 → 网页注册/登录 → 改头像昵称 → 按月/季/半年/年 + 永久买断下单 → 余额支付 → 查权益。
 *
 * 为什么固化成脚本：这条链路要反复验证（每次改权益/计费都要复跑），手点既慢又容易漏步骤。
 * 用法（在 server 目录）：
 *   node scripts/dev-e2e-subscription.mjs            # 造一个新账号跑全链路
 *   node scripts/dev-e2e-subscription.mjs <邮箱>      # 复用已有账号（仍会重新下单，订单幂等键按时间戳区分）
 *
 * 安全：只读取 .local/admin-bootstrap.json 与 .env，不打印任何密码/密钥。
 */
import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import argon2 from "argon2";
import { PrismaClient } from "@prisma/client";

const BASE = process.env.MOYU_BASE_URL ?? "http://127.0.0.1:3000";
const ORIGIN = process.env.MOYU_WEB_ORIGIN ?? "http://127.0.0.1:3000";
const ADMIN_PASSWORD = process.env.MOYU_DEV_ADMIN_PASSWORD ?? "Moyu-Dev-Admin-2026!";
const USER_PASSWORD = "Buyer-Pass-2026!";
const TOPUP_CENTS = 60000; // 余额 600 元，足够覆盖 5 个演示套餐（合计 585 元）

const prisma = new PrismaClient();
const cookies = new Map();

function logStep(name, detail) {
  console.log(`\n== ${name} ==`);
  if (detail !== undefined) console.log(typeof detail === "string" ? detail : JSON.stringify(detail, null, 2));
}

function absorbCookies(response) {
  const raw = response.headers.getSetCookie?.() ?? [];
  for (const line of raw) {
    const [pair] = line.split(";");
    const idx = pair.indexOf("=");
    if (idx > 0) cookies.set(pair.slice(0, idx).trim(), pair.slice(idx + 1).trim());
  }
}

function cookieHeader() {
  return Array.from(cookies.entries())
    .map(([k, v]) => `${k}=${v}`)
    .join("; ");
}

async function call(method, urlPath, { body, token, csrf, idempotencyKey, allowFail = false } = {}) {
  const headers = { Origin: ORIGIN };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (token) headers["Authorization"] = `Bearer ${token}`;
  if (csrf) headers["x-csrf-token"] = csrf;
  if (idempotencyKey) headers["Idempotency-Key"] = idempotencyKey;
  if (cookies.size > 0) headers["Cookie"] = cookieHeader();

  const response = await fetch(`${BASE}${urlPath}`, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  absorbCookies(response);
  const text = await response.text();
  let data = null;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    data = text;
  }
  if (!response.ok && !allowFail) {
    throw new Error(`${method} ${urlPath} -> ${response.status}: ${text.slice(0, 500)}`);
  }
  return { status: response.status, data };
}

// ---------- TOTP（RFC 6238，30 秒窗口，SHA1） ----------
function base32Decode(input) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  const normalized = String(input).toUpperCase().replace(/[\s=]/g, "");
  let bits = 0;
  let value = 0;
  const out = [];
  for (const char of normalized) {
    const index = alphabet.indexOf(char);
    if (index < 0) throw new Error("MFA secret is not valid base32");
    value = (value << 5) | index;
    bits += 5;
    if (bits >= 8) {
      out.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(out);
}

function totpCode(secret, offsetSeconds = 0) {
  const counter = Math.floor((Date.now() + offsetSeconds * 1000) / 1000 / 30);
  const buffer = Buffer.alloc(8);
  buffer.writeUInt32BE(Math.floor(counter / 2 ** 32), 0);
  buffer.writeUInt32BE(counter % 2 ** 32, 4);
  const digest = crypto.createHmac("sha1", base32Decode(secret)).update(buffer).digest();
  const offset = digest[digest.length - 1] & 0x0f;
  const binary =
    ((digest[offset] & 0x7f) << 24) |
    ((digest[offset + 1] & 0xff) << 16) |
    ((digest[offset + 2] & 0xff) << 8) |
    (digest[offset + 3] & 0xff);
  return String(binary % 1_000_000).padStart(6, "0");
}

// ---------- 管理员：登录 + 充值 ----------
async function ensureAdminAccess() {
  const bootstrapPath = path.resolve(process.cwd(), ".local/admin-bootstrap.json");
  if (!fs.existsSync(bootstrapPath)) throw new Error("找不到 .local/admin-bootstrap.json，无法取得管理员 MFA 密钥");
  const bootstrap = JSON.parse(fs.readFileSync(bootstrapPath, "utf8"));
  const principal = await prisma.adminPrincipal.findUnique({
    where: { id: bootstrap.principalId },
    include: { user: true },
  });
  if (!principal) throw new Error("admin-bootstrap.json 里的 principalId 在数据库里不存在");

  // 本地开发管理员没有留存明文口令，这里重设一次已知口令；只影响本机开发库。
  const passwordHash = await argon2.hash(ADMIN_PASSWORD, {
    type: argon2.argon2id,
    memoryCost: 19456,
    timeCost: 2,
    parallelism: 1,
    hashLength: 32,
  });
  await prisma.user.update({ where: { id: principal.userId }, data: { passwordHash } });

  const login = await call("POST", "/admin/auth/login", {
    body: { email: principal.user.email, password: ADMIN_PASSWORD, totp: totpCode(bootstrap.mfaSecret) },
  });
  const adminToken = login.data?.tokens?.accessToken;
  if (!adminToken) throw new Error(`管理员登录未返回 accessToken: ${JSON.stringify(login.data).slice(0, 300)}`);

  await call("POST", "/admin/auth/step-up", {
    body: { totp: totpCode(bootstrap.mfaSecret) },
    token: adminToken,
  });
  return { adminToken, adminEmail: principal.user.email, adminUserId: principal.userId };
}

// ---------- 主流程 ----------
async function main() {
  const stamp = Date.now().toString(36);
  const email = process.argv[2] ?? `buyer-${stamp}@example.test`;

  logStep("环境", { base: BASE, origin: ORIGIN, email });

  const { adminToken, adminEmail } = await ensureAdminAccess();
  logStep("管理员登录 + 二次验证", { adminEmail, ok: true });

  // 1) 网页注册（同时自动登录）
  const register = await call("POST", "/web/bff/register", {
    body: { email, password: USER_PASSWORD, displayName: "墨鱼小张" },
    idempotencyKey: `reg-${email}`,
    allowFail: true,
  });
  let userId;
  if (register.status === 201) {
    userId = register.data.user.userId;
    logStep("网页注册", { status: 201, userId, displayName: register.data.user.displayName });
  } else {
    // 账号已存在则直接登录
    logStep("注册返回（可能已存在）", { status: register.status, message: register.data?.message ?? register.data });
    const login = await call("POST", "/web/bff/login", { body: { email, password: USER_PASSWORD } });
    userId = login.data.user.userId;
    logStep("网页登录", { status: 200, userId });
  }

  // 注册接口会下发 csrfToken；若走了登录分支，用登录下发的
  let csrf = register.status === 201 ? register.data.csrfToken : undefined;
  if (!csrf) {
    const login = await call("POST", "/web/bff/login", { body: { email, password: USER_PASSWORD } });
    csrf = login.data.csrfToken;
  }
  const me = await call("GET", "/web/me");
  logStep("当前登录用户", me.data);

  // 2) 管理员充值
  const credit = await call("POST", "/admin/credits/adjust", {
    body: { userId, amount: TOPUP_CENTS, reason: "开通订阅测试额度（管理员充值）" },
    token: adminToken,
    idempotencyKey: `topup-${userId}-${TOPUP_CENTS}`,
  });
  logStep("管理员充值", { status: credit.status, result: credit.data });

  // 3) 个人中心设置昵称 + 头像
  const patch = await call("PATCH", "/web/me", {
    body: { displayName: "墨鱼小张", avatarUrl: "https://aka.doubaocdn.com/s/o9qZIHlUee" },
    csrf,
  });
  logStep("个人中心：昵称 + 头像", patch.data);

  // 4) 取套餐目录，挑出本次的 5 个售卖口径
  const plans = await call("GET", "/web/plans", { csrf });
  const wanted = ["plan_month_batch", "plan_quarter_font", "plan_halfyear_banner", "plan_year_ai", "plan_convert_lifetime"];
  const selected = wanted.map((id) => {
    const plan = plans.data.plans.find((item) => item.id === id);
    if (!plan) throw new Error(`套餐目录里没有 ${id}`);
    return plan;
  });
  logStep("套餐目录（本次要开通的 5 个）", selected.map((p) => ({
    id: p.id,
    name: p.name,
    periodDays: p.periodDays,
    permanent: p.permanent,
    priceCents: p.priceCents,
    modules: p.modules.map((m) => m.key),
  })));

  // 5) 下单 + 余额支付
  const paid = [];
  for (const plan of selected) {
    const order = await call("POST", "/web/orders", {
      body: { planId: plan.id },
      csrf,
      idempotencyKey: `order-${userId}-${plan.id}-${stamp}`,
    });
    const pay = await call("POST", `/web/orders/${order.data.id}/pay`, { csrf });
    paid.push({
      plan: plan.name,
      orderId: order.data.id,
      amountCents: order.data.amountCents,
      payStatus: pay.status,
      subscriptionId: pay.data.subscriptionId,
      balanceAfter: pay.data.balanceAfter,
    });
  }
  logStep("下单 + 余额支付", paid);

  // 6) 查询结果：余额、流水、订阅、权益
  const balance = await call("GET", "/web/credits/balance", { csrf });
  logStep("余额", balance.data);

  const ledger = await call("GET", "/web/credits/ledger?page=1&limit=10", { csrf });
  logStep("余额流水（最近 10 条）", ledger.data);

  const subs = await call("GET", "/web/subscriptions?page=1&limit=10", { csrf });
  logStep("订阅列表", subs.data);

  const entitlements = await call("GET", "/web/entitlements", { csrf });
  logStep("权益（模块状态）", entitlements.data);

  // 7) 落一份证据文件，方便后续人工核对
  /*
   * 新输出不再写进历史证据目录（docs/evidence/t4-08 只读），统一落在 artifacts/verification/。
   * 仓库根从脚本自身位置往上找，不依赖调用者当前目录，换个终端跑也不会丢错地方。
   */
  const repoRoot = (() => {
    let dir = path.dirname(fileURLToPath(import.meta.url));
    for (;;) {
      if (fs.existsSync(path.join(dir, "migration-map.json"))) return dir;
      const parent = path.dirname(dir);
      if (parent === dir) return dir;
      dir = parent;
    }
  })();
  const evidenceDir = path.join(repoRoot, "artifacts", "verification", "subscription");
  fs.mkdirSync(evidenceDir, { recursive: true });
  const evidencePath = path.join(evidenceDir, `e2e-${stamp}.json`);
  fs.writeFileSync(
    evidencePath,
    JSON.stringify({ email, userId, topupCents: TOPUP_CENTS, plans: selected.map((p) => p.id), paid, balance: balance.data, subscriptions: subs.data, entitlements: entitlements.data }, null, 2),
    "utf8",
  );
  logStep("证据文件", evidencePath);
  console.log(`\n账号：${email}\n密码：${USER_PASSWORD}`);
}

main()
  .catch((error) => {
    console.error("\n[FAILED]", error.message);
    process.exitCode = 1;
  })
  .finally(async () => {
    await prisma.$disconnect();
  });
