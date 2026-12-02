/*
 * 三条产品线的官网口径（唯一事实源）。
 * 页面只读这张表：改产品文案不需要翻 6 个页面，也不会出现"这页说已上线、那页说内测"。
 */
export interface ProductLine {
  host: string;
  /** 服务端 Product.code，用于匹配发布记录 */
  productCode: string;
  name: string;
  app: string;
  status: "live" | "beta" | "planned";
  statusLabel: string;
  tagline: string;
  summary: string;
  features: { title: string; description: string }[];
  requirements: string[];
  /** 功能市场里对应的 host 值；没有市场内容的留空 */
  marketHost: string | null;
}

export const PRODUCT_LINES: ProductLine[] = [
  {
    host: "cdr",
    productCode: "moyu",
    name: "墨鱼 for CDR",
    app: "CorelDRAW",
    status: "live",
    statusLabel: "已上线",
    tagline: "把 CorelDRAW 里重复的活，交给墨鱼",
    summary:
      "面向广告制作与印前场景的 CorelDRAW 面板：批量转曲导出、OCR 取字、条幅排版、编号流水，全部在熟悉的界面里完成。",
    features: [
      { title: "批量处理", description: "一次选中多个文件，统一转曲、导出、改尺寸，不用逐个点。" },
      { title: "OCR 取字", description: "图片里的文字直接识别成可编辑文本，省去手动重打。" },
      { title: "条幅与编号", description: "常用尺寸、流水号、日期变量按模板生成，减少重复劳动。" },
      { title: "账号与授权", description: "登录墨鱼账号即可使用，订阅、设备与更新在网页端统一管理。" },
    ],
    requirements: ["Windows 10 / 11（64 位）", "CorelDRAW 2020 及以上", "首次安装需联网激活"],
    marketHost: "cdr",
  },
  {
    host: "ps",
    productCode: "moyu-ps",
    name: "墨鱼 for PS",
    app: "Photoshop",
    status: "beta",
    statusLabel: "内测",
    tagline: "把 Photoshop 的重复动作，收进一个面板",
    summary:
      "面向电商与社媒出图场景的 Photoshop 面板：批量导出、尺寸套版、文字替换与素材归档，按宿主能力逐步开放。",
    features: [
      { title: "批量导出", description: "按预设尺寸与命名规则一次导出多套图片。" },
      { title: "套版替换", description: "模板里的文字、图片按表格批量替换。" },
      { title: "素材归档", description: "按项目归档源文件与导出结果，减少找文件的时间。" },
      { title: "统一账号", description: "与 CDR 端共用墨鱼账号、订阅与设备额度。" },
    ],
    requirements: ["Windows 10 / 11（64 位）", "Photoshop 2022 及以上", "内测资格需在账户中心申请"],
    marketHost: null,
  },
  {
    host: "ai",
    productCode: "moyu-ai",
    name: "墨鱼 for AI",
    app: "Illustrator",
    status: "planned",
    statusLabel: "筹备中",
    tagline: "矢量文件的批量整理，正在路上",
    summary:
      "面向矢量稿件交付的 Illustrator 面板：画板批量导出、图层整理、字体检查与出血校验，计划与 CDR 端共用同一套账号体系。",
    features: [
      { title: "画板导出", description: "按画板批量导出 PDF / PNG，命名规则可配置。" },
      { title: "图层整理", description: "统一图层命名与顺序，交付前自动检查空图层。" },
      { title: "字体检查", description: "列出缺失字体与未转曲文本，避免印前返工。" },
      { title: "统一账号", description: "与 CDR / PS 端共用墨鱼账号与订阅。" },
    ],
    requirements: ["Windows 10 / 11（64 位）", "Illustrator 2022 及以上", "开放时间以公告为准"],
    marketHost: null,
  },
];

export function getProductLine(host: string): ProductLine | undefined {
  return PRODUCT_LINES.find((line) => line.host === host);
}

export function productStatusTone(status: ProductLine["status"]): "ok" | "warn" | "muted" {
  if (status === "live") return "ok";
  if (status === "beta") return "warn";
  return "muted";
}
