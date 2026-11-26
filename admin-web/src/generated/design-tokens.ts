// 由 scripts/design/generate-design-tokens.mjs 自动生成，请勿手改。
// 信息源：contracts/design-tokens.v1.json（T4-05）。
export const designTokens = {
  "brand": {
    "source": "clients/cdr/docs/UI_DESIGN_SYSTEM.md",
    "accentPrimary": "#07C160",
    "accentPrimaryHover": "#38CD7F",
    "accentPrimaryActive": "#059A4C",
    "neutral": {
      "light": {
        "bgBase": "#EDEDED",
        "bgSurface": "#FFFFFF",
        "bgElevated": "#F7F7F7",
        "bgInset": "#FFFFFF",
        "bgHover": "#ECECEC"
      },
      "dark": {
        "bgBase": "#111111",
        "bgSurface": "#1E1E1E",
        "bgElevated": "#191919",
        "bgInset": "#202020",
        "bgHover": "#2C2C2C"
      }
    },
    "density": "4px",
    "spacingCdr": [
      4,
      8,
      12,
      16,
      24
    ],
    "radiiCdr": {
      "sm": "4px",
      "md": "4px",
      "lg": "8px"
    }
  },
  "admin": {
    "colorPrimary": "#07C160",
    "colorPrimaryHover": "#38CD7F",
    "colorPrimaryActive": "#059A4C",
    "colorInfo": "#07C160",
    "colorSuccess": "#07C160",
    "shellBg": "#0b1220"
  }
} as const;
