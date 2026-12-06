/*
 * 后台可配置项的「注册表」。
 * 为什么要有这一层：功能参数不能散落在各处硬编码，新增一项只要在这里登记，
 * 后台「系统设置」页会自动出现一行，服务端按 key 读取即可，避免每项各写一套读写逻辑。
 *
 * 约定：
 * 1) key 用 <领域>.<参数名>，页面中文名写"人话"，description 讲清"改了会发生什么"；
 * 2) 粒度细到一个最小计量单位（一天、一秒、一台、一次）都单独成项，不打包成"档位"；
 *    限流尤其如此：每个场景的「次数」和「统计窗口」是两条独立记录，可以只调其一；
 * 3) 登记了就必须已经接线，避免页面出现"改了不生效"的假开关。
 */

export type SettingKind = "boolean" | "number" | "string" | "enum";

export interface SettingOption {
  value: string;
  label: string;
}

export interface SettingDefinition {
  /** 数据库主键，也是服务端读取时的 key，命名约定 <领域>.<参数名> */
  key: string;
  /** 后台展示用中文名 */
  label: string;
  /** 一句话说明这个参数控制什么、改了会怎样 */
  description: string;
  kind: SettingKind;
  /** 数据库里没有这条记录时的兜底值（也是「恢复默认」写回的值） */
  defaultValue: boolean | number | string;
  /** 后台分组，仅用于页面分块展示 */
  group: string;
  /** 危险开关：开启代表收紧权限，后台会给额外提醒（仅 boolean 有意义） */
  tightenWhenOn?: boolean;
  /** 风险等级：high 的项保存前需要二次确认，避免手滑改坏线上 */
  risk?: "normal" | "high";
  /** number 专用：允许范围。超出范围后台直接拒绝保存 */
  min?: number;
  max?: number;
  /** number 专用：步长，默认 1 */
  step?: number;
  /** number 专用：显示单位，例如「天」「秒」「条」「台」 */
  unit?: string;
  /** number 专用：是否必须整数（默认 true） */
  integer?: boolean;
  /** enum 专用：可选项 */
  options?: SettingOption[];
  /** 生效范围说明，例如「只影响新签发的授权，存量授权不回溯」 */
  effectNote?: string;
  /**
   * 后台成对展示的分组标记：同一 pairKey 的项会并排渲染（例如「次数」与「窗口」）。
   * 只影响排版，不影响存储与读写。
   */
  pairKey?: string;
}

/** 一天有多少毫秒，避免各文件重复写魔法数字 */
export const MS_PER_DAY = 86_400_000;

// ── 限流场景清单 ────────────────────────────────────────────────
/*
 * 每个场景生成两条独立配置：「次数」与「统计窗口」。
 * 刻意不打包成一条（如 "5次/900秒"），因为运营经常只需要动其中一半：
 * 比如想把登录限制从 5 次放宽到 10 次，但窗口仍保持 15 分钟。
 */
interface RateLimitScope {
  /** 配置 key 中的场景段，使用 camelCase，避免再出现分隔点 */
  scope: string;
  /** 页面上的中文场景名 */
  label: string;
  group: string;
  /** 默认「窗口内允许次数」 */
  limit: number;
  /** 默认「统计窗口秒数」 */
  windowSeconds: number;
  /** 这条限制保护什么，写清楚避免误调 */
  note: string;
  /** 调松会削弱安全性的场景标 high，保存前二次确认 */
  risk?: "high";
}

export const RATE_LIMIT_SCOPES: readonly RateLimitScope[] = [
  // 账号与登录（用户端）
  {
    scope: "authRegister",
    label: "注册账号",
    group: "账号与登录",
    limit: 3,
    windowSeconds: 3_600,
    note: "同一个 IP 一小时内最多注册几个号，用于挡住批量注册。",
    risk: "high",
  },
  {
    scope: "authLogin",
    label: "账号密码登录",
    group: "账号与登录",
    limit: 5,
    windowSeconds: 900,
    note: "同一邮箱 + IP 组合的密码尝试次数，防止被暴力猜密码。",
    risk: "high",
  },
  {
    scope: "authRefresh",
    label: "登录状态续期",
    group: "账号与登录",
    limit: 10,
    windowSeconds: 60,
    note: "网页静默换令牌的频率上限，正常用户每分钟不会超过几次。",
  },
  {
    scope: "authVerifyEmail",
    label: "邮箱验证提交",
    group: "账号与登录",
    limit: 5,
    windowSeconds: 900,
    note: "点击验证链接的提交次数，防止拿验证码穷举。",
  },
  {
    scope: "authResendVerify",
    label: "重发验证邮件",
    group: "账号与登录",
    limit: 3,
    windowSeconds: 3_600,
    note: "限制重复点「重新发送」，避免把邮件服务打爆。",
  },
  {
    scope: "authPasswordResetRequest",
    label: "找回密码申请",
    group: "账号与登录",
    limit: 3,
    windowSeconds: 3_600,
    note: "发起「忘记密码」的次数，防止被当成短信/邮件轰炸器。",
    risk: "high",
  },
  {
    scope: "authPasswordResetConfirm",
    label: "重置密码提交",
    group: "账号与登录",
    limit: 5,
    windowSeconds: 900,
    note: "拿着重置链接提交新密码的次数。",
    risk: "high",
  },

  // 后台与安全（管理端）
  {
    scope: "adminLogin",
    label: "后台账号密码登录",
    group: "后台与安全",
    limit: 5,
    windowSeconds: 900,
    note: "管理员密码尝试次数，后台被爆破的代价最高，不建议放宽。",
    risk: "high",
  },
  {
    scope: "adminMfa",
    label: "后台动态口令校验",
    group: "后台与安全",
    limit: 5,
    windowSeconds: 300,
    note: "6 位动态码的尝试次数，放宽等于给爆破留空间。",
    risk: "high",
  },
  {
    scope: "adminRefresh",
    label: "后台登录状态续期",
    group: "后台与安全",
    limit: 10,
    windowSeconds: 60,
    note: "后台静默换令牌的频率上限。",
  },
  {
    scope: "adminStepUp",
    label: "后台敏感操作二次验证",
    group: "后台与安全",
    limit: 5,
    windowSeconds: 300,
    note: "改价格、改授权前输入动态码的次数。",
    risk: "high",
  },
  {
    scope: "adminSensitive",
    label: "后台敏感写入总闸",
    group: "后台与安全",
    limit: 5,
    windowSeconds: 60,
    note: "所有敏感写操作的总频率，防止脚本化批量改动。",
    risk: "high",
  },
  {
    scope: "adminSetup",
    label: "首次管理员初始化提交",
    group: "后台与安全",
    limit: 5,
    windowSeconds: 900,
    note: "浏览器首次引导页提交创建管理员的次数，防止拿着一次性 ticket 反复试密码。",
    risk: "high",
  },

  // 授权与设备
  {
    scope: "licenseActivate",
    label: "客户端激活授权",
    group: "授权与设备",
    limit: 10,
    windowSeconds: 60,
    note: "同一账号激活授权的频率，防止反复激活顶掉设备。",
  },
  {
    scope: "licenseEnsure",
    label: "授权状态校验",
    group: "授权与设备",
    limit: 20,
    windowSeconds: 60,
    note: "客户端定时校验授权的频率，调太小会让正常客户端被误拦。",
  },
  {
    scope: "licenseRefresh",
    label: "授权票据刷新",
    group: "授权与设备",
    limit: 10,
    windowSeconds: 60,
    note: "换新票据的频率上限。",
  },
  {
    scope: "deviceRegister",
    label: "绑定新设备",
    group: "授权与设备",
    limit: 5,
    windowSeconds: 3_600,
    note: "一小时内最多绑定几台设备，防止账号被批量共享。",
    risk: "high",
  },
  {
    scope: "deviceUnbind",
    label: "解绑设备",
    group: "授权与设备",
    limit: 5,
    windowSeconds: 3_600,
    note: "一小时内最多解绑几次，防止刷设备位。",
  },
  {
    scope: "deviceChallenge",
    label: "设备挑战应答",
    group: "授权与设备",
    limit: 10,
    windowSeconds: 60,
    note: "设备身份校验的握手频率。",
  },

  // 用户中心
  {
    scope: "webAccountByIp",
    label: "用户中心（按 IP）",
    group: "用户中心",
    limit: 120,
    windowSeconds: 60,
    note: "同一个 IP 访问账户接口的总频率，是防刷的第一道闸。",
  },
  {
    scope: "webAccountByUser",
    label: "用户中心（按账号）",
    group: "用户中心",
    limit: 60,
    windowSeconds: 60,
    note: "单个账号每分钟访问账户接口的次数。",
  },
  {
    scope: "opsAnnouncements",
    label: "拉取公告",
    group: "用户中心",
    limit: 30,
    windowSeconds: 60,
    note: "客户端轮询公告的频率。",
  },
  {
    scope: "opsFeedback",
    label: "提交反馈",
    group: "用户中心",
    limit: 5,
    windowSeconds: 60,
    note: "每分钟最多提交几条反馈，防止刷屏工单。",
  },

  // 营销前台
  {
    scope: "marketBrowse",
    label: "浏览市场",
    group: "营销前台",
    limit: 60,
    windowSeconds: 60,
    note: "未登录访客浏览插件市场的频率，是营销页的防爬闸。",
  },
  {
    scope: "publicNavigation",
    label: "拉取前台导航",
    group: "营销前台",
    limit: 60,
    windowSeconds: 60,
    note: "首页/页头导航配置的请求频率。",
  },

  // 版本与支付
  {
    scope: "releaseCheck",
    label: "检查版本更新",
    group: "版本与支付",
    limit: 30,
    windowSeconds: 60,
    note: "客户端查询新版本的频率。",
  },
  {
    scope: "releaseDownload",
    label: "下载安装包",
    group: "版本与支付",
    limit: 120,
    windowSeconds: 60,
    note: "安装包下载的请求频率，调太小会让多线程下载失败。",
  },
  {
    scope: "paymentWebhook",
    label: "支付回调",
    group: "版本与支付",
    limit: 120,
    windowSeconds: 60,
    note: "支付渠道回调本服务的频率，调太小会丢回调。",
  },
];

/** 把上面 28 个场景展开成 56 条独立配置（次数 + 窗口各一条）。 */
function buildRateLimitSettings(): SettingDefinition[] {
  const result: SettingDefinition[] = [];
  for (const item of RATE_LIMIT_SCOPES) {
    const pairKey = `ratelimit.${item.scope}`;
    result.push({
      key: `${pairKey}.limit`,
      label: `${item.label} · 次数`,
      description: `在「统计窗口」内最多允许几次${item.label}，超出直接拒绝。${item.note}`,
      kind: "number",
      defaultValue: item.limit,
      group: item.group,
      min: 1,
      max: 100_000,
      unit: "次",
      risk: item.risk,
      effectNote: "立即生效：下一个请求就按新阈值判定，不需要重启。",
      pairKey,
    });
    result.push({
      key: `${pairKey}.windowSeconds`,
      label: `${item.label} · 统计窗口`,
      description: `「${item.label}」的次数按多长时间累计。窗口越长，同样的次数限制越严格。`,
      kind: "number",
      defaultValue: item.windowSeconds,
      group: item.group,
      min: 1,
      max: 86_400,
      unit: "秒",
      effectNote: "立即生效：新窗口从下一个请求重新计算，不追溯已累计的次数。",
      pairKey,
    });
  }
  return result;
}

const CORE_SETTINGS: SettingDefinition[] = [
  // ── 账号与登录 ────────────────────────────────────────────────
  {
    key: "admin.requireTotp",
    label: "管理员动态口令（TOTP）",
    description:
      "开启后，管理员登录与敏感操作必须输入 6 位动态验证码；关闭后仅校验密码。生产环境务必开启。",
    kind: "boolean",
    defaultValue: false,
    group: "账号与登录",
    tightenWhenOn: true,
    risk: "high",
  },
  {
    key: "auth.requireEmailVerified",
    label: "邮箱验证拦截",
    description:
      "开启后，邮箱未验证的账号不能激活授权或使用产品；关闭后未验证账号也可正常使用。生产环境务必开启。",
    kind: "boolean",
    defaultValue: true,
    group: "账号与登录",
    tightenWhenOn: true,
    risk: "high",
  },
  {
    key: "auth.emailTokenTtlSeconds",
    label: "邮箱验证链接有效期",
    description: "「验证邮箱」邮件里链接多久后失效。太长不安全，太短用户来不及点。",
    kind: "number",
    defaultValue: 86_400,
    group: "账号与登录",
    min: 300,
    max: 604_800,
    unit: "秒",
    effectNote: "只影响新发出的验证邮件，已发出的按签发时的有效期走。",
  },
  {
    key: "auth.passwordResetTokenTtlSeconds",
    label: "重置密码链接有效期",
    description: "「忘记密码」邮件里链接的有效时长。越短越安全，建议 30 分钟到 2 小时。",
    kind: "number",
    defaultValue: 3_600,
    group: "账号与登录",
    min: 300,
    max: 86_400,
    unit: "秒",
  },
  {
    key: "auth.accessTokenTtlSeconds",
    label: "用户访问令牌有效期",
    description:
      "网页登录后这张「临时通行证」能用多久，过期由前端静默换新。调太短会让页面频繁刷新令牌，调太长被复制后可用时间更久。",
    kind: "number",
    defaultValue: 900,
    group: "账号与登录",
    min: 300,
    max: 7_200,
    unit: "秒",
    effectNote: "只影响之后新签发的令牌，已登录用户按签发时的有效期到期。",
  },
  {
    key: "auth.refreshTokenTtlSeconds",
    label: "用户免登录时长",
    description: "不重新输密码能保持登录多久。超过这个时长必须重新登录。",
    kind: "number",
    defaultValue: 2_592_000,
    group: "账号与登录",
    min: 3_600,
    max: 7_776_000,
    unit: "秒",
    risk: "high",
    effectNote: "只影响新登录签发的刷新令牌。",
  },
  {
    key: "auth.passwordMinLength",
    label: "密码最短位数",
    description: "注册和改密码时最少要几位。调到 6 位以下等于放开弱口令，不建议。",
    kind: "number",
    defaultValue: 8,
    group: "账号与登录",
    min: 6,
    max: 64,
    unit: "位",
    risk: "high",
    effectNote: "只校验新设置的密码，存量密码不受影响。",
  },
  {
    key: "auth.passwordMaxLength",
    label: "密码最长位数",
    description: "密码最多允许多少位，防止超长输入拖慢加密计算。",
    kind: "number",
    defaultValue: 128,
    group: "账号与登录",
    min: 32,
    max: 256,
    unit: "位",
  },

  // ── 后台与安全 ────────────────────────────────────────────────
  {
    key: "admin.accessTokenTtlSeconds",
    label: "管理员访问令牌有效期",
    description: "后台每张「临时通行证」能用多久，过期自动续。",
    kind: "number",
    defaultValue: 900,
    group: "后台与安全",
    min: 300,
    max: 7_200,
    unit: "秒",
  },
  {
    key: "admin.refreshTokenTtlSeconds",
    label: "管理员免登录时长",
    description: "后台不重新输密码能保持登录多久，仍受下面「最长登录时长」限制。",
    kind: "number",
    defaultValue: 28_800,
    group: "后台与安全",
    min: 1_800,
    max: 604_800,
    unit: "秒",
  },
  {
    key: "admin.idleTimeoutSeconds",
    label: "后台无操作自动退出",
    description: "后台多久没有任何操作就强制退出登录。设成 0 附近会让操作员频繁被踢。",
    kind: "number",
    defaultValue: 1_800,
    group: "后台与安全",
    min: 300,
    max: 86_400,
    unit: "秒",
    risk: "high",
    effectNote: "立即生效：已登录的会话下一次请求就按新阈值判定。",
  },
  {
    key: "admin.absoluteTimeoutSeconds",
    label: "后台最长登录时长",
    description: "不管有没有操作，登录满这么久必须重新验证一次。",
    kind: "number",
    defaultValue: 28_800,
    group: "后台与安全",
    min: 1_800,
    max: 259_200,
    unit: "秒",
    risk: "high",
    effectNote: "只影响新登录的会话，已建立的会话按建立时的期限到期。",
  },
  {
    key: "admin.stepUpWindowSeconds",
    label: "敏感操作免重复验证时长",
    description: "改价格、改授权这类敏感操作，验证一次动态码后多少秒内不用重复验证。",
    kind: "number",
    defaultValue: 300,
    group: "后台与安全",
    min: 60,
    max: 3_600,
    unit: "秒",
    risk: "high",
  },
  {
    key: "admin.bootstrapTokenTtlSeconds",
    label: "首个管理员令牌有效期",
    description: "初始化首个超级管理员时发的「一次性钥匙」多久失效。",
    kind: "number",
    defaultValue: 3_600,
    group: "后台与安全",
    min: 300,
    max: 86_400,
    unit: "秒",
  },
  {
    key: "admin.demoModeEnabled",
    label: "演示模式",
    description:
      "仅用于隔离的演示环境：开启后，在没有初始化管理员的新库里自动创建演示管理员，并在 3001 登录页明确提示。生产环境禁止开启（开启则服务直接拒绝启动）。",
    kind: "boolean",
    defaultValue: false,
    group: "后台与安全",
    risk: "high",
    effectNote: "立即生效：开关变化即时影响演示账号能否登录、续期与进入后台；演示账号只在启动时创建一次。",
  },
  {
    key: "admin.handoffTtlSeconds",
    label: "进后台交接码有效期",
    description: "从用户端跳进后台时那张一次性交接码多久失效（越短越安全，网络慢时可调大）。",
    kind: "number",
    defaultValue: 60,
    group: "后台与安全",
    min: 30,
    max: 600,
    unit: "秒",
  },
  {
    key: "ratelimit.enabled",
    label: "限流总开关",
    description:
      "关闭后所有接口都不再限流，只建议在压测或排障时临时关。平时务必开启。",
    kind: "boolean",
    defaultValue: true,
    group: "后台与安全",
    tightenWhenOn: true,
    risk: "high",
    effectNote: "立即生效：下一个请求就按新状态执行。",
  },

  // ── 市场展示（营销前台） ──────────────────────────────────────
  {
    key: "market.listDefaultPageSize",
    label: "市场列表默认每页条数",
    description: "客户端打开「市场」页第一屏显示几个模块，用户可自己翻页。",
    kind: "number",
    defaultValue: 12,
    group: "营销前台",
    min: 1,
    max: 50,
    unit: "条",
  },
  {
    key: "market.listMaxPageSize",
    label: "市场列表每页上限",
    description: "客户端最多能一次请求多少条，防止有人用超大 pageSize 拖垮数据库。",
    kind: "number",
    defaultValue: 50,
    group: "营销前台",
    min: 1,
    max: 100,
    unit: "条",
    risk: "high",
  },
  {
    key: "market.relatedDefaultLimit",
    label: "相关推荐默认条数",
    description: "模块详情页底部「相关推荐」默认显示几个。",
    kind: "number",
    defaultValue: 3,
    group: "营销前台",
    min: 0,
    max: 20,
    unit: "条",
  },
  {
    key: "market.relatedMaxLimit",
    label: "相关推荐条数上限",
    description: "客户端最多能索取多少条相关推荐，防止一次拉太多。",
    kind: "number",
    defaultValue: 6,
    group: "营销前台",
    min: 1,
    max: 20,
    unit: "条",
  },
  {
    key: "market.announcementLimit",
    label: "前台公告显示条数",
    description: "营销前台与用户中心「公告」区域最多列出几条。",
    kind: "number",
    defaultValue: 20,
    group: "营销前台",
    min: 1,
    max: 100,
    unit: "条",
  },
  {
    key: "market.publicReleaseListLimit",
    label: "官网版本列表条数",
    description: "官网上「版本更新」区域最多列出几版历史记录。",
    kind: "number",
    defaultValue: 20,
    group: "营销前台",
    min: 1,
    max: 100,
    unit: "条",
  },

  // ── 用户中心 ──────────────────────────────────────────────────
  {
    key: "web.creditLedgerPageSize",
    label: "积分流水默认条数",
    description: "用户中心「积分账户」页默认列几条流水记录。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 100,
    unit: "条",
  },
  {
    key: "web.creditLedgerPageMax",
    label: "积分流水条数上限",
    description: "单次最多能取多少条积分流水，防止一次拉全表。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 200,
    unit: "条",
  },
  {
    key: "web.orderPageSize",
    label: "订单列表默认条数",
    description: "用户中心「我的订单」每页默认显示几条。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 100,
    unit: "条",
  },
  {
    key: "web.orderPageMax",
    label: "订单列表条数上限",
    description: "用户中心「我的订单」单次最多能请求几条。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 200,
    unit: "条",
  },
  {
    key: "web.subscriptionPageSize",
    label: "订阅列表默认条数",
    description: "用户中心「我的订阅」每页默认显示几条。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 100,
    unit: "条",
  },
  {
    key: "web.subscriptionPageMax",
    label: "订阅列表条数上限",
    description: "用户中心「我的订阅」单次最多能请求几条。",
    kind: "number",
    defaultValue: 20,
    group: "用户中心",
    min: 1,
    max: 200,
    unit: "条",
  },
  {
    key: "web.deviceListLimit",
    label: "设备列表条数",
    description: "用户中心「设备管理」一次最多列出几台设备。",
    kind: "number",
    defaultValue: 50,
    group: "用户中心",
    min: 1,
    max: 200,
    unit: "台",
  },

  // ── 授权与设备 ────────────────────────────────────────────────
  {
    key: "license.validDays",
    label: "授权默认有效期",
    description: "开通授权时默认给多少天。套餐自带周期的按套餐算，这里是没有周期信息时的兜底。",
    kind: "number",
    defaultValue: 365,
    group: "授权与设备",
    min: 1,
    max: 3_650,
    unit: "天",
    risk: "high",
    effectNote: "只影响之后新签发的授权，已发出的授权到期日不变。",
  },
  {
    key: "license.tokenTtlSeconds",
    label: "授权票据有效期",
    description: "客户端拿到的「通行证」多久需要重新换一次。调太大会放大被复制的风险。",
    kind: "number",
    defaultValue: 86_400,
    group: "授权与设备",
    min: 300,
    max: 2_592_000,
    unit: "秒",
    effectNote: "只影响新签发的票据，客户端下次刷新时换用新有效期。",
  },
  {
    key: "license.maxDevicesPerProduct",
    label: "单产品最多绑定设备数",
    description: "同一账号在同一产品上最多能同时登录几台电脑，超出的要先解绑旧设备。",
    kind: "number",
    defaultValue: 3,
    group: "授权与设备",
    min: 1,
    max: 20,
    unit: "台",
    risk: "high",
    effectNote: "立即生效：超出上限的账号下次激活会被拦下。",
  },

  // ── 订阅与计费 ────────────────────────────────────────────────
  {
    key: "commerce.defaultPeriodDays",
    label: "套餐缺省周期",
    description: "套餐没有填写周期时按多少天算。正常情况下套餐自带周期，这里只是兜底。",
    kind: "number",
    defaultValue: 365,
    group: "订阅与计费",
    min: 1,
    max: 3_650,
    unit: "天",
  },
  {
    key: "commerce.expirySweepSeconds",
    label: "订阅到期扫描间隔",
    description:
      "后台多久检查一次「已到期但还没标记为过期」的订阅。调太大会让用户到期后还能多用一会儿，调太小会增加数据库负担。",
    kind: "number",
    defaultValue: 300,
    group: "订阅与计费",
    min: 30,
    max: 86_400,
    unit: "秒",
    effectNote: "最长约 30 秒后生效：定时器每 30 秒读一次新间隔。",
  },

  // ── 内容安全 ──────────────────────────────────────────────────
  {
    key: "content.maxLinks",
    label: "反馈里最多允许的链接数",
    description: "用户提交反馈时，正文里出现超过这个数量的网址就按广告刷屏拒绝。",
    kind: "number",
    defaultValue: 3,
    group: "内容安全",
    min: 0,
    max: 50,
    unit: "条",
    effectNote: "立即生效：下一次提交就按新阈值判定。",
  },
  {
    key: "content.spamRepeatThreshold",
    label: "刷屏判定：连续重复字符数",
    description:
      "同一字符连续出现这么多次就判为刷屏（例如「啊啊啊啊…」）。调太小会误伤正常吐槽，调太大就挡不住刷屏。",
    kind: "number",
    defaultValue: 30,
    group: "内容安全",
    min: 5,
    max: 500,
    unit: "个",
  },
  {
    key: "content.nicknameMaxLength",
    label: "昵称最长字数",
    description: "注册与修改资料时昵称最多允许几个字符。",
    kind: "number",
    defaultValue: 80,
    group: "内容安全",
    min: 2,
    max: 200,
    unit: "字",
  },

  // ── 后台表单 ──────────────────────────────────────────────────
  {
    key: "admin.marketMaxTags",
    label: "模块最多标签数",
    description: "后台编辑插件模块时，最多能填几个标签。",
    kind: "number",
    defaultValue: 8,
    group: "后台表单",
    min: 1,
    max: 30,
    unit: "个",
  },
  {
    key: "admin.marketMaxScreenshots",
    label: "模块最多截图数",
    description: "后台编辑插件模块时，最多能上传几张预览截图。",
    kind: "number",
    defaultValue: 6,
    group: "后台表单",
    min: 1,
    max: 20,
    unit: "张",
  },
  {
    key: "admin.listPageSize",
    label: "后台列表默认条数",
    description: "后台用户、授权、设备等列表页默认一次显示几条。",
    kind: "number",
    defaultValue: 50,
    group: "后台表单",
    min: 10,
    max: 200,
    unit: "条",
  },
  {
    key: "admin.listPageMax",
    label: "后台列表条数上限",
    description: "后台列表最多能一次拉多少条，防止误操作把大表全拉出来。",
    kind: "number",
    defaultValue: 100,
    group: "后台表单",
    min: 10,
    max: 500,
    unit: "条",
  },
  {
    key: "release.checkListLimit",
    label: "客户端版本列表条数",
    description: "客户端查询可用版本时，一次最多返回几版。",
    kind: "number",
    defaultValue: 50,
    group: "后台表单",
    min: 1,
    max: 200,
    unit: "条",
  },
  {
    key: "release.downloadPageSize",
    label: "下载列表默认条数",
    description: "公开下载列表默认列几版安装包。",
    kind: "number",
    defaultValue: 50,
    group: "后台表单",
    min: 1,
    max: 200,
    unit: "条",
  },
  {
    key: "release.downloadPageMax",
    label: "下载列表条数上限",
    description: "公开下载列表最多能一次拉几版安装包。",
    kind: "number",
    defaultValue: 200,
    group: "后台表单",
    min: 1,
    max: 500,
    unit: "条",
  },
  // 订阅与计费：自动扫描的总开关（间隔在 commerce.expirySweepSeconds）
  {
    key: "commerce.expirySweepEnabled",
    label: "自动扫描到期订阅",
    description:
      "打开后按「扫描间隔」自动把到期订阅置为已过期并回收模块授权；关掉只是停止自动扫描，手动续费与查询不受影响。",
    kind: "boolean",
    defaultValue: true,
    group: "订阅与计费",
    effectNote: "立即生效：最多 30 秒内按新开关决定是否继续扫描，不需要重启服务。",
  },
  // 版本与支付：沙箱渠道开关与回调时间容差
  {
    key: "payment.fakeSandboxEnabled",
    label: "测试支付渠道开关",
    description:
      "打开后仅用于联调的 fake_sandbox 回调渠道才可用；仍需在服务器环境变量里配置签名密钥。生产环境不要打开。",
    kind: "boolean",
    defaultValue: false,
    group: "版本与支付",
    risk: "high",
    effectNote: "立即生效：下一笔回调就按新开关判定，已支付订单不受影响。",
  },
  {
    key: "payment.webhookToleranceSeconds",
    label: "支付回调时间容差",
    description:
      "回调时间戳与服务器时间相差超过这么多秒就判为过期签名并拒绝，用于防重放；调太小会误杀网络慢的合法回调。",
    kind: "number",
    defaultValue: 300,
    group: "版本与支付",
    min: 30,
    max: 900,
    unit: "秒",
    effectNote: "立即生效：下一次回调校验就按新容差，不需要重启服务。",
  },
];

export const SETTING_DEFINITIONS: readonly SettingDefinition[] = [
  ...CORE_SETTINGS,
  ...buildRateLimitSettings(),
];

export const SETTING_MAP: ReadonlyMap<string, SettingDefinition> = new Map(
  SETTING_DEFINITIONS.map((definition) => [definition.key, definition]),
);

/** 取注册表里的默认值；key 未登记时抛错，避免拼错 key 静默拿到 undefined。 */
export function defaultOf(key: string): boolean | number | string {
  const definition = SETTING_MAP.get(key);
  if (!definition) throw new Error(`Unknown setting key: ${key}`);
  return definition.defaultValue;
}
