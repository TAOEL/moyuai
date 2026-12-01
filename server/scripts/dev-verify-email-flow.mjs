/**
 * 邮箱验证闭环自检脚本（本地开发用）。
 *
 * 为什么要有它：CDR 登录后要同步权益，服务端要求邮箱已验证（EMAIL_NOT_VERIFIED）。
 * 本地没有真实发信通道，必须确认“重发验证 → 拿到验证码 → 完成验证 → 权益可同步”这条链路真的通。
 *
 * 用法：
 *   node scripts/dev-verify-email-flow.mjs                # 随机新建一个未验证账号跑全流程
 *   node scripts/dev-verify-email-flow.mjs a@b.test       # 用已有未验证账号跑（跳过注册，避开注册限流）
 *
 * 前置：服务端在 http://127.0.0.1:3000 运行，且 .env 里 DEV_EXPOSE_EMAIL_TOKENS=true。
 */
import { randomBytes } from "node:crypto";

const base = process.env.MOYU_BASE ?? "http://127.0.0.1:3000";
const existingEmail = process.argv.slice(2).find((item) => !item.startsWith("--"));
const password = process.env.MOYU_TEST_PASSWORD ?? "Verify-Pass-2026!";
const email = existingEmail ?? `verify-${randomBytes(4).toString("hex")}@example.test`;

async function call(path, body, extraHeaders = {}) {
  const response = await fetch(`${base}${path}`, {
    method: "POST",
    headers: { "content-type": "application/json", ...extraHeaders },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = text;
  }
  return { status: response.status, json };
}

function assert(condition, message) {
  if (!condition) {
    console.error(`FAIL  ${message}`);
    process.exitCode = 1;
    throw new Error(message);
  }
  console.log(`OK    ${message}`);
}

async function main() {
  if (existingEmail) {
    console.log(`[1] 使用已有账号 ${email}（跳过注册，密码未知时不影响重发与验证）`);
  } else {
    console.log(`[1] 注册未验证账号 ${email}`);
    const register = await call(
      "/auth/register",
      { email, password, displayName: "验证测试" },
      { "idempotency-key": `dev-verify-${randomBytes(8).toString("hex")}` },
    );
    assert(register.status === 201 || register.status === 200, `注册返回 ${register.status}`);
  }

  console.log("[2] 重发验证邮件，应返回开发用验证码");
  const resend = await call("/auth/resend-verification", { email });
  assert(resend.status === 202, `重发返回 ${resend.status}`);
  const devToken = resend.json?.devToken;
  assert(typeof devToken === "string" && devToken.length >= 32, "拿到 devToken（DEV_EXPOSE_EMAIL_TOKENS=true）");

  console.log("[3] 用验证码完成邮箱验证");
  const verify = await call("/auth/verify-email", { token: devToken });
  assert(verify.status === 204, `验证返回 ${verify.status}`);

  console.log("[4] 再次重发应不再发码（已验账号直接跳过，devToken 为空）");
  const resendAgain = await call("/auth/resend-verification", { email });
  assert(resendAgain.status === 202 && !resendAgain.json?.devToken, "已验证账号不再返回 devToken");

  if (existingEmail) {
    console.log("[5] 跳过登录检查（已有账号密码未知，验证结果已由步骤 3/4 证明）");
  } else {
    console.log("[5] 登录检查");
    const login = await call("/auth/login", { email, password });
    assert(login.status === 200 || login.status === 201, `登录返回 ${login.status}`);
  }

  console.log(`\n完成。账号 ${email} 已通过邮箱验证。`);
}

main().catch((error) => {
  console.error("脚本失败：", error.message);
  process.exitCode = 1;
});
