import { Injectable } from "@nestjs/common";

export type ContentSafetyVerdict = "allow" | "mask" | "reject";

export interface ContentSafetyResult {
  verdict: ContentSafetyVerdict;
  /** 需要入库的文本：mask 时是脱敏后的；allow / reject 时是原文。 */
  message: string;
  /** 只记录类别，不回显命中的违规词，避免把违规内容写进审计。 */
  reasons: string[];
}

// 本地规则版审核：只做「明显违规」的四类词 + 刷屏 + 外链密度，宁可少拦不乱拦。
// 换成云端内容审核时，替换这个服务的 check() 实现即可，调用方不用改。
const PROHIBITED: Array<{ reason: string; words: string[] }> = [
  { reason: "prohibited:fraud", words: ["刷单", "代开发票", "洗钱", "杀猪盘"] },
  { reason: "prohibited:gambling", words: ["网络赌博", "博彩平台", "六合彩"] },
  { reason: "prohibited:adult", words: ["约炮", "裸聊", "卖淫"] },
  { reason: "prohibited:contraband", words: ["冰毒", "枪支弹药", "办假证"] },
];

const URL_PATTERN = /\bhttps?:\/\/[^\s]+/gi;
const SPAM_RUN = /(.)\1{29,}/u;
const PHONE = /(?<!\d)1[3-9]\d{9}(?!\d)/g;
const ID_CARD = /(?<!\d)\d{17}[\dXx](?!\d)/g;

const MAX_LINKS = 3;

@Injectable()
export class ContentSafetyService {
  check(message: string): ContentSafetyResult {
    const reasons: string[] = [];

    for (const rule of PROHIBITED) {
      if (rule.words.some((word) => message.toLowerCase().includes(word.toLowerCase()))) {
        reasons.push(rule.reason);
      }
    }

    const links = message.match(URL_PATTERN)?.length ?? 0;
    // 反馈里贴三五个链接很正常（截图地址、日志地址），超过阈值才当广告处理。
    if (links > MAX_LINKS) reasons.push(`link-flood:${links}`);

    if (SPAM_RUN.test(message)) reasons.push("spam:repeated-characters");

    const rejectReasons = reasons.filter((item) => !item.startsWith("pii:"));
    if (rejectReasons.length > 0) {
      return { verdict: "reject", message, reasons: rejectReasons };
    }

    let masked = message;
    const maskReasons: string[] = [];
    if ((masked.match(PHONE)?.length ?? 0) > 0) {
      masked = masked.replace(PHONE, (value) => `${value.slice(0, 3)}****${value.slice(7)}`);
      maskReasons.push("pii:phone");
    }
    if ((masked.match(ID_CARD)?.length ?? 0) > 0) {
      masked = masked.replace(ID_CARD, (value) => `${value.slice(0, 6)}********${value.slice(-4)}`);
      maskReasons.push("pii:id-card");
    }

    if (maskReasons.length > 0) {
      return { verdict: "mask", message: masked, reasons: maskReasons };
    }

    return { verdict: "allow", message, reasons: [] };
  }
}
