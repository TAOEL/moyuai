/*
 * T4-05 设计令牌映射表。
 *
 * 为什么单独放这里：contracts/design-tokens.v1.json 是数值唯一源，但“哪个
 * 消费端用哪个 token、哪个 token 不适用”必须显式可读，不能靠 validator 里
 * 零散的字符串断言。值全部从契约读取，映射只描述消费关系。
 */

export const NOT_APPLICABLE = {
  cdr: [
    "colors.*（Web/Admin 的深色页面板，不属于 CDR 品牌层）",
    "typography.*（CDR 使用自身排版体系）",
    "spacing/radii/card/focusRing/transition/icons（Web 组件规格；CDR 只校验 brand.spacingCdr/radiiCdr）",
  ],
  "user-web": [
    "brand.neutral.*（CDR 微信黑白灰中性色，不是 Web 页面色）",
    "brand.density（Web 不继承 CDR 的 4px 组件密度）",
    "brand.spacingCdr / brand.radiiCdr（Web 使用自身 spacing/radii）",
  ],
  "admin-web": [
    "brand.neutral.*（CDR 微信黑白灰中性色，不是 Admin 页面色）",
    "brand.density（Admin 不继承 CDR 的 4px 组件密度）",
    "brand.spacingCdr / brand.radiiCdr（Admin 使用自身 spacing/radii）",
  ],
};

export function userCssMap(tokens) {
  const map = {};
  for (const [name, value] of Object.entries(tokens.colors)) {
    map[`--${name}`] = value;
  }
  map["--font-body"] = tokens.typography.body.family;
  return map;
}

export function adminCssMap(tokens) {
  return {
    "--brand-green": tokens.brand.accentPrimary,
    "--brand-green-hover": tokens.brand.accentPrimaryHover,
    "--brand-green-active": tokens.brand.accentPrimaryActive,
    "--teal-700": "var(--brand-green)",
    "--teal-600": "var(--brand-green-hover)",
  };
}

export function cdrThemeMap(tokens, theme) {
  const neutral = tokens.brand.neutral[theme];
  const map = {
    MoyuAccentPrimary: { value: tokens.brand.accentPrimary, kind: "color" },
    MoyuAccentPrimaryHover: { value: tokens.brand.accentPrimaryHover, kind: "color" },
    MoyuAccentPrimaryActive: { value: tokens.brand.accentPrimaryActive, kind: "color" },
    MoyuBorderFocus: { value: tokens.brand.accentPrimary, kind: "color" },
    MoyuBgBase: { value: neutral.bgBase, kind: "color" },
    MoyuBgSurface: { value: neutral.bgSurface, kind: "color" },
    MoyuBgElevated: { value: neutral.bgElevated, kind: "color" },
    MoyuBgInset: { value: neutral.bgInset, kind: "color" },
    MoyuBgHover: { value: neutral.bgHover, kind: "color" },
  };
  tokens.brand.spacingCdr.forEach((value, index) => {
    map[`MoyuSpace${index + 1}`] = { value: String(value), kind: "number" };
  });
  for (const [key, value] of Object.entries(tokens.brand.radiiCdr)) {
    map[`MoyuRadius${key[0].toUpperCase()}${key.slice(1)}`] = {
      value: String(value).replace(/px$/, ""),
      kind: "number",
    };
  }
  return map;
}

/**
 * WebUI 是 CDR 的第二个视觉入口：它使用自己的 CSS 变量命名，不等同于 WPF
 * 的 Moyu* 资源键。这里的映射值来自契约的 cdr.webui.themes，validator 会
 * 按 :root（暗色）和 :root[data-theme=light]（亮色）分别逐项比较。
 */
export function cdrWebCssMap(tokens, theme) {
  const themes = tokens.consumers.cdr.webui?.themes;
  if (!themes || !themes[theme]) return null;
  return { ...themes[theme] };
}

export function adminGeneratedExpected(tokens) {
  return {
    brand: tokens.brand,
    admin: {
      colorPrimary: tokens.brand.accentPrimary,
      colorPrimaryHover: tokens.brand.accentPrimaryHover,
      colorPrimaryActive: tokens.brand.accentPrimaryActive,
      colorInfo: tokens.brand.accentPrimary,
      colorSuccess: tokens.brand.accentPrimary,
      shellBg: tokens.colors.bg,
    },
  };
}

export const ADMIN_THEME_REFS = {
  /* 主色跟 v2 双主题走（Web/Admin 换色不动 CDR 的 v1 品牌层），active 态取 v2 brand。 */
  colorPrimary: "c.accent",
  colorPrimaryActive: "webTokens.brand.accentActive",
  colorInfo: "c.accent",
  // 成功/错误等状态色跟当前主题走，v2 由 webTokens 提供，不能再写死品牌色。
  colorSuccess: "c.success",
  siderBg: "c.surface",
};
