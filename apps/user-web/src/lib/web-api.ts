/**
 * T-WEB-03：网页会话 API 的类型与错误翻译层。
 * 为什么单独一层：界面只认"人话"，错误码/关联 ID 只进控制台日志（DESIGN.md §5.7），
 * 拒收类别中文标签与 CEP/CDR 端同一套语义（DESIGN.md §5.3，只给类别不回显命中词）。
 */

export interface UserProfile {
  userId: string;
  email: string;
  displayName: string;
  // 头像外链；为空时页面用昵称首字做占位。
  avatarUrl?: string | null;
  status: "active" | "disabled";
  emailVerified: boolean;
  emailVerifiedAt?: string;
}

export interface WebAuthResponse {
  user: UserProfile;
  /** 能力位：只控制「入口显示」，真正的准入由服务端交接接口再判一次 */
  capabilities?: WebCapabilities;
  csrfToken: string;
  correlationId: string;
}

export interface WebCapabilities {
  canAccessAdmin: boolean;
}

export interface WebMeResponse {
  user: UserProfile;
  capabilities?: WebCapabilities;
  correlationId: string;
}

/** GET /web/setup/status：公开探测，只回展示用字段，不含任何敏感信息 */
export interface SetupStatus {
  setupRequired: boolean;
  demoMode: boolean;
  demoLoginHint: { email: string; password: string } | null;
}

export class WebApiError extends Error {
  constructor(
    public readonly code: string,
    public readonly status: number,
    public readonly retryable: boolean,
    public readonly correlationId: string,
    public readonly reasons: string[] = [],
    serverMessage = "",
  ) {
    super(serverMessage || code);
    this.name = "WebApiError";
  }
}

/** 与 clients/adobe-cep/js/app.js 的 REJECT_REASON_LABELS 同语义，另补昵称专属类别。 */
const REASON_LABELS: Record<string, string> = {
  "prohibited:fraud": "疑似欺诈/刷单类内容",
  "prohibited:gambling": "疑似博彩类内容",
  "prohibited:adult": "疑似色情类内容",
  "prohibited:contraband": "疑似违禁品交易内容",
  "spam:repeated-characters": "内容重复刷屏",
  empty: "昵称不能为空",
  "control-character": "含不可见控制字符",
  "symbols-only": "纯符号或表情，缺少可读文字",
  "nickname-pii:phone": "含手机号等个人信息",
  "nickname-pii:id-card": "含身份证号等个人信息",
};

function reasonLabels(reasons: string[]): string[] {
  const labels: string[] = [];
  for (const reason of reasons) {
    if (reason.startsWith("link-flood")) labels.push("链接过多");
    else if (REASON_LABELS[reason]) labels.push(REASON_LABELS[reason]);
  }
  return labels;
}

const CODE_COPY: Record<string, string> = {
  INVALID_CREDENTIALS: "邮箱或密码不对，请检查后重试（密码区分大小写）。",
  EMAIL_TAKEN: "这个邮箱已经注册过了，请直接登录。",
  RATE_LIMITED: "尝试太频繁了，请稍等几分钟再试。",
  ACCOUNT_LOCKED: "账号暂时被锁定，请稍后再试。",
  UNAUTHORIZED: "登录态已失效，请重新登录。",
  TOKEN_EXPIRED: "登录态已失效，请重新登录。",
  TOKEN_REVOKED: "登录态已失效，请重新登录。",
  SESSION_REUSE_DETECTED: "登录态已失效，请重新登录。",
  CREDENTIAL_REPLAY_REJECTED: "登录态已失效，请重新登录。",
  FORBIDDEN: "当前登录态不允许这个操作，请重新登录后再试。",
  INVALID_ARGUMENT: "填写内容没通过校验：密码需 8–128 位且不能太常见，邮箱格式需正确。请修改后重试。",
  IDEMPOTENCY_CONFLICT: "这次提交与之前一次重复了，请刷新页面确认结果后再操作。",
  VERIFICATION_INVALID: "验证链接已失效或过期，请重新申请一封邮件。",
  SETUP_ALREADY_COMPLETED: "管理员已经初始化过了，请直接用管理员账号登录。",
  SETUP_TICKET_INVALID: "初始化链接无效、过期或已被使用，请在服务器上用 CLI 重新生成一条。",
  INTERNAL_ERROR: "服务器开了个小差，请稍后重试。",
  NETWORK: "连不上服务器，请检查网络后重试。",
};

/** 界面主文案：出了什么事 + 下一步怎么办；未知错误给通用兜底，不暴露错误码。 */
export function humanCopy(error: unknown): string {
  if (!(error instanceof WebApiError)) return CODE_COPY.NETWORK;
  if (error.code === "INVALID_ARGUMENT" && error.reasons.length > 0) {
    const labels = reasonLabels(error.reasons);
    if (labels.length > 0) return `提交失败：${labels.join("、")}，请修改后再试`;
  }
  return CODE_COPY[error.code] ?? "操作没成功，请稍后重试；若反复出现，请把控制台里的关联 ID 反馈给维护者。";
}