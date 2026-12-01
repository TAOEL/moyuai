/*
 * 后台可配置开关的「注册表」。
 * 为什么要有这一层：功能开关不能散落在各处硬编码，新增一个开关只要在这里登记，
 * 后台「系统设置」页会自动出现一行，服务端按 key 读取即可，避免每个开关各写一套读写逻辑。
 */

export type SettingKind = "boolean";

export interface SettingDefinition {
  /** 数据库主键，也是服务端读取时的 key，命名约定 <领域>.<开关名> */
  key: string;
  /** 后台展示用中文名 */
  label: string;
  /** 一句话说明这个开关打开/关闭分别意味着什么 */
  description: string;
  kind: SettingKind;
  /** 数据库里没有这条记录时的兜底值（生产安全默认为「开启校验」） */
  defaultValue: boolean;
  /** 后台分组，仅用于页面分块展示 */
  group: string;
  /** 危险开关：开启代表收紧权限。后台在页面上会给出额外提醒 */
  tightenWhenOn: boolean;
}

export const SETTING_DEFINITIONS: readonly SettingDefinition[] = [
  {
    key: "admin.requireTotp",
    label: "管理员动态口令（TOTP）",
    description:
      "开启后，管理员登录与敏感操作必须输入 6 位动态验证码；关闭后仅校验密码。生产环境务必开启。",
    kind: "boolean",
    defaultValue: false,
    group: "账号与登录",
    tightenWhenOn: true,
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
  },
];

export const SETTING_MAP: ReadonlyMap<string, SettingDefinition> = new Map(
  SETTING_DEFINITIONS.map((definition) => [definition.key, definition]),
);

export function settingOrDefault(key: string, fallback: boolean): boolean {
  return SETTING_MAP.get(key)?.defaultValue ?? fallback;
}
