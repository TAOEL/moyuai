import { MODULE_SEED } from "../catalog/module-catalog";

/**
 * 市场展示种子：只对现有真实 Module 建行，不创建 PS/AI 虚构商品。
 * 分类与市场资料独立于权益模型，避免展示数据影响授权计算。
 */
export const MARKET_CATEGORY_SEED = [
  { key: "layout", name: "版式设计", sortOrder: 10 },
  { key: "text", name: "文本处理", sortOrder: 20 },
  { key: "export", name: "导出交付", sortOrder: 30 },
  { key: "marketing", name: "营销物料", sortOrder: 40 },
  { key: "font", name: "字体管理", sortOrder: 50 },
  { key: "ai", name: "AI 能力", sortOrder: 60 },
] as const;

const CATEGORY_BY_MODULE: Record<string, string> = {
  "module.layout.basic": "layout",
  "module.layout.batch": "layout",
  "module.text.convert": "text",
  "module.export.batch": "export",
  "module.banner.batch": "marketing",
  "module.font.assistant": "font",
  "module.ai.translate": "ai",
};

const TAG_BY_MODULE: Record<string, string[]> = {
  "module.layout.basic": ["免费", "一键排版"],
  "module.layout.batch": ["模板", "批量"],
  "module.text.convert": ["转曲", "批量"],
  "module.export.batch": ["导出", "多格式"],
  "module.banner.batch": ["横幅", "尺寸组合"],
  "module.font.assistant": ["字体", "替换"],
  "module.ai.translate": ["OCR", "翻译"],
};

export interface MarketProfileSeed {
  moduleKey: string;
  categoryKey: string;
  summary: string;
  tags: string[];
  detailMarkdown: string;
  featured: boolean;
  sortOrder: number;
}

export const MARKET_PROFILE_SEED: MarketProfileSeed[] = MODULE_SEED.map((module, index) => ({
  moduleKey: module.key,
  categoryKey: CATEGORY_BY_MODULE[module.key] ?? "layout",
  summary: module.description,
  tags: TAG_BY_MODULE[module.key] ?? [],
  detailMarkdown: [
    `## ${module.name}`,
    "",
    module.description,
    "",
    `- 适用宿主：CorelDRAW`,
    `- 计费：${module.free ? "免费" : module.trialDays > 0 ? `可试用 ${module.trialDays} 天` : "按套餐开通"}`,
    "- 开通方式：登录后在账户页选择套餐；插件内会自动刷新权益，不需要重启宿主。",
  ].join("\n"),
  featured: module.key === "module.layout.basic" || module.key === "module.ai.translate",
  sortOrder: module.sortOrder ?? index * 10,
}));
