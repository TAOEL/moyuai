import { Injectable } from "@nestjs/common";
import { SettingsService } from "../settings/settings.service";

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
const PHONE = /(?<!\d)1[3-9]\d{9}(?!\d)/g;
const ID_CARD = /(?<!\d)\d{17}[\dXx](?!\d)/g;

export interface NicknameValidation {
  /** 去掉首尾空白后、准备入库的昵称 */
  value: string;
  /** 命中类别；空数组表示通过。只给类别，不回显命中的违规词。 */
  reasons: string[];
}

// 昵称至少要有一个"读得出"的字符：汉字 / 字母 / 数字。
// 纯 emoji 或纯标点一律拒绝：Admin 台看反馈、日志时认不出人（产品口径 2026-11-23 已确认）。
const NICKNAME_TEXT = /[\p{L}\p{N}]/u;
// C0/C1 控制字符 + 零宽字符：会破坏渲染，也能用来伪造"看起来一样"的昵称。
const NICKNAME_CONTROL = /[\u0000-\u001F\u007F-\u009F\u200B-\u200D\u2060\uFEFF]/u;
// 首尾空白含全角空格：统一去掉，避免" 张三"和"张三 "被当成两个昵称。
const EDGE_SPACE = /^[\s\u3000]+|[\s\u3000]+$/gu;

@Injectable()
export class ContentSafetyService {
  /*
   * 阈值全部走后台配置：外链条数、刷屏判定的重复字符数、昵称最长字数。
   * 这些是会随运营打法调整的「旋钮」，写死在代码里每次都要发版。
   */
  constructor(private readonly settings: SettingsService) {}

  /**
   * 昵称校验：先清洗，再走与反馈同一套本地内容规则。
   *
   * 与反馈的差异：反馈命中手机号/身份证是"打码入库"，昵称直接拒绝——
   * "138****0000"当昵称既难看也失去意义。
   *
   * 改成 async 的原因：长度与内容阈值都要读数据库配置。
   */
  async validateNickname(raw: string): Promise<NicknameValidation> {
    const value = raw.replace(EDGE_SPACE, "");
    const reasons: string[] = [];
    if (value.length === 0) return { value, reasons: ["empty"] };

    const maxLength = await this.settings.getNumber("content.nicknameMaxLength");
    if (value.length > maxLength) reasons.push("too-long");

    if (NICKNAME_CONTROL.test(value)) reasons.push("control-character");
    if (!NICKNAME_TEXT.test(value)) reasons.push("symbols-only");

    // 复用同一套内容规则：违禁词、链接洪水、刷屏。
    const safety = await this.check(value);
    if (safety.verdict === "reject") reasons.push(...safety.reasons);
    if (safety.verdict === "mask") {
      reasons.push(...safety.reasons.map((reason) => `nickname-${reason}`));
    }

    return { value, reasons };
  }

  async check(message: string): Promise<ContentSafetyResult> {
    const reasons: string[] = [];

    for (const rule of PROHIBITED) {
      if (rule.words.some((word) => message.toLowerCase().includes(word.toLowerCase()))) {
        reasons.push(rule.reason);
      }
    }

    const maxLinks = await this.settings.getNumber("content.maxLinks");
    const links = message.match(URL_PATTERN)?.length ?? 0;
    // 反馈里贴三五个链接很正常（截图地址、日志地址），超过阈值才当广告处理。
    if (links > maxLinks) reasons.push(`link-flood:${links}`);

    // 连续重复字符的正则按配置动态生成：阈值 30 表示同一个字符连打 30 次才算刷屏。
    const spamThreshold = await this.settings.getNumber("content.spamRepeatThreshold");
    const spamRun = new RegExp(`(.)\\1{${Math.max(spamThreshold - 1, 1)},}`, "u");
    if (spamRun.test(message)) reasons.push("spam:repeated-characters");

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
