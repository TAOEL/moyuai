// 由 scripts/design/generate-design-tokens.mjs 自动生成，请勿手改。
// 信息源：contracts/design-tokens.v1.json（T4-05）+ contracts/web-tokens.v2.json（设计系统 v2）。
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
export const webTokens = {
  "brand": {
    "accent": "#FF6B35",
    "accentHover": "#FF8A5C",
    "accentActive": "#E5531F"
  },
  "themes": {
    "dark": {
      "bg": "#0A0A0A",
      "surface": "#111111",
      "elevated": "#161616",
      "input": "#141414",
      "line": "#262626",
      "lineStrong": "#333333",
      "text": "#EDEDED",
      "muted": "#8A8A8A",
      "accent": "#FF6B35",
      "accentInk": "#1F0D06",
      "danger": "#F87171",
      "warning": "#FBBF24",
      "success": "#FF6B35"
    },
    "light": {
      "bg": "#FAFAFA",
      "surface": "#FFFFFF",
      "elevated": "#F4F4F5",
      "input": "#FFFFFF",
      "line": "#E5E5E5",
      "lineStrong": "#D4D4D4",
      "text": "#171717",
      "muted": "#737373",
      "accent": "#FF6B35",
      "accentInk": "#1F0D06",
      "danger": "#DC2626",
      "warning": "#B45309",
      "success": "#FF6B35"
    }
  },
  "radii": {
    "control": "8px",
    "card": "12px",
    "badge": "999px"
  },
  "layout": {
    "marketing": "1200px",
    "account": "1120px",
    "admin": "1440px"
  },
  "typography": {
    "bodySize": "14px",
    "bodyLineHeight": "1.7",
    "h1Size": "clamp(32px, 5vw, 56px)",
    "h1Weight": 600,
    "h1LetterSpacing": "-0.03em",
    "h2Size": "clamp(22px, 2.4vw, 30px)",
    "h3Size": "17px",
    "metaSize": "12px"
  }
} as const;
export type WebThemeName = keyof typeof webTokens.themes;
