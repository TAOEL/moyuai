/*
 * 后台可配置项的「注册表」。
 * 为什么要有这一层：功能参数不能散落在各处硬编码，新增一项只要在这里登记，
 * 后台「系统设置」页会自动出现一行，服务端按 key 读取即可，避免每项各写一套读写逻辑。
 *
 * 约定：
 * 1) key 用 <领域>.<参数名>，页面中文名写"人话"，description 讲清"改了会发生什么"；
 * 2) 粒度细到一个最小计量单位（一天、一秒、一台、一条）都单独成项，不打包成"档位"；
 * 3) 登记了就必须已经接线，避免页面出现"改了不生效"的假开关。
 *
 * 尚未登记的（下一批，需动登录核心或多文件）：限流各场景次数/窗口、会话令牌有效期、
 * 管理员空闲/绝对超时、密码长度、内容安全链接数。它们当前仍由 config/env 提供。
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
}

/** 一天有多少毫秒，避免各文件重复写魔法数字 */
export const MS_PER_DAY = 86_400_000;

export const SETTING_DEFINITIONS: readonly SettingDefinition[] = [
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

  // ── 市场展示 ──────────────────────────────────────────────────
  {
    key: "market.listDefaultPageSize",
    label: "市场列表默认每页条数",
    description: "客户端打开「市场」页第一屏显示几个模块，用户可自己翻页。",
    kind: "number",
    defaultValue: 12,
    group: "市场展示",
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
    group: "市场展示",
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
    group: "市场展示",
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
    group: "市场展示",
    min: 1,
    max: 20,
    unit: "条",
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
