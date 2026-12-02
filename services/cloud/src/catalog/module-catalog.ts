// 用户可见的功能模块目录。这里是“售卖单位”的唯一来源：
// 内部 Bridge 命令可以有 21 个，但用户只看到 7 个可理解的工作场景。
// 客户端策略生成器、服务端种子和后台都必须引用同一组 key，避免三处漂移。
export interface ModuleSeed {
  key: string;
  name: string;
  host: string;
  description: string;
  free: boolean;
  trialDays: number;
  commands: string[];
  sortOrder: number;
}

export const MODULE_SEED: ModuleSeed[] = [
  {
    key: "module.layout.basic",
    name: "版式基础",
    host: "cdr",
    description: "一键居中、冗余清理、尺寸规整",
    free: true,
    trialDays: 0,
    commands: ["centerObjects", "cleanupRedundant", "normalizeSize"],
    sortOrder: 10,
  },
  {
    key: "module.text.convert",
    name: "批量转曲",
    host: "cdr",
    description: "批量检测文本并转为曲线",
    free: false,
    trialDays: 7,
    commands: ["detectConvertText", "convertText"],
    sortOrder: 20,
  },
  {
    key: "module.export.batch",
    name: "批量导出",
    host: "cdr",
    description: "按页面或对象批量导出文件",
    free: false,
    trialDays: 7,
    commands: ["batchExport", "batchExportReadDocumentInfo"],
    sortOrder: 30,
  },
  {
    key: "module.layout.batch",
    name: "批量排版",
    host: "cdr",
    description: "套模板批量排版、绑定选区、采集模板",
    free: false,
    trialDays: 7,
    commands: ["batchLayout", "batchLayoutBindSelection", "batchLayoutCaptureTemplate"],
    sortOrder: 40,
  },
  {
    key: "module.banner.batch",
    name: "横幅批量制作",
    host: "cdr",
    description: "按尺寸组合批量生成横幅",
    free: false,
    trialDays: 7,
    commands: ["bannerBatchMake"],
    sortOrder: 50,
  },
  {
    key: "module.font.assistant",
    name: "字体助手",
    host: "cdr",
    description: "字体列表、选区文字读取、批量替换字体",
    free: false,
    trialDays: 7,
    commands: [
      "fontManagerReadDocumentFonts",
      "fontManagerReadAvailableFonts",
      "fontManagerReadSelectionText",
      "fontManagerApplyFont",
      "batchReplaceFontCreateDocumentList",
    ],
    sortOrder: 60,
  },
  {
    key: "module.ai.translate",
    name: "AI 智能文字识别",
    host: "cdr",
    description: "选区文字识别、OCR、AI 翻译与回写",
    free: false,
    trialDays: 7,
    commands: [
      "smartTranslateReadSelectionText",
      "smartTranslateCaptureSelectionImage",
      "smartTranslateRun",
      "smartTranslateApplyText",
      "smartTranslateInsertText",
    ],
    sortOrder: 70,
  },
];

export interface PlanSeed {
  id: string;
  code: string;
  name: string;
  description: string;
  priceCents: number;
  currency: string;
  periodDays: number | null;
  permanent?: boolean;
  deviceLimit: number | null;
  modules: string[];
}

// 价格先全部为 0：当前没有支付渠道，购买动作由后台人工确认。
// 真正接支付时只改 Plan.priceCents 和支付 provider，不改权益模型。
export const PLAN_SEED: PlanSeed[] = [
  {
    id: "plan_free",
    code: "free",
    name: "免费版",
    description: "登录即可使用版式基础",
    priceCents: 0,
    currency: "CNY",
    periodDays: null,
    deviceLimit: 3,
    modules: ["module.layout.basic"],
  },
  {
    id: "plan_pro",
    code: "pro",
    name: "专业版",
    description: "CDR 本机功能模块（不含 AI 用量）",
    priceCents: 0,
    currency: "CNY",
    periodDays: 365,
    deviceLimit: 3,
    modules: [
      "module.layout.basic",
      "module.text.convert",
      "module.export.batch",
      "module.layout.batch",
      "module.banner.batch",
      "module.font.assistant",
    ],
  },
  {
    id: "plan_ai",
    code: "ai",
    name: "AI 增强包",
    description: "AI 文字识别与翻译模块",
    priceCents: 0,
    currency: "CNY",
    periodDays: 365,
    deviceLimit: 3,
    modules: ["module.ai.translate"],
  },
  {
    id: "plan_team",
    code: "team",
    name: "团队版",
    description: "全部模块与更高设备额度",
    priceCents: 0,
    currency: "CNY",
    periodDays: 365,
    deviceLimit: 10,
    modules: MODULE_SEED.map((module) => module.key),
  },
  // 以下 5 个“单模块周期套餐”用于把订阅按 月/季/半年/年 + 永久买断 这几种售卖口径跑通。
  // 价格是演示价（单位：分），正式售价由商务确认后只改这里，不动业务代码。
  {
    id: "plan_month_batch",
    code: "month_batch",
    name: "批量导出+批量排版 · 月付",
    description: "按月订阅，30 天有效",
    priceCents: 1900,
    currency: "CNY",
    periodDays: 30,
    deviceLimit: 1,
    modules: ["module.export.batch", "module.layout.batch"],
  },
  {
    id: "plan_quarter_font",
    code: "quarter_font",
    name: "字体助手 · 季付",
    description: "按季订阅，90 天有效",
    priceCents: 4900,
    currency: "CNY",
    periodDays: 90,
    deviceLimit: 1,
    modules: ["module.font.assistant"],
  },
  {
    id: "plan_halfyear_banner",
    code: "halfyear_banner",
    name: "横幅批量制作 · 半年付",
    description: "按半年订阅，180 天有效",
    priceCents: 8900,
    currency: "CNY",
    periodDays: 180,
    deviceLimit: 1,
    modules: ["module.banner.batch"],
  },
  {
    id: "plan_year_ai",
    code: "year_ai",
    name: "AI 智能文字识别 · 年付",
    description: "按年订阅，365 天有效",
    priceCents: 12900,
    currency: "CNY",
    periodDays: 365,
    deviceLimit: 1,
    modules: ["module.ai.translate"],
  },
  {
    id: "plan_convert_lifetime",
    code: "convert_lifetime",
    name: "批量转曲 · 永久买断",
    description: "一次买断，永久可用",
    priceCents: 29900,
    currency: "CNY",
    periodDays: null,
    permanent: true,
    deviceLimit: 1,
    modules: ["module.text.convert"],
  },
];
