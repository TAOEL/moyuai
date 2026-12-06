import { Injectable } from "@nestjs/common";
import { config } from "../config";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SETTING_DEFINITIONS, SETTING_MAP, SettingDefinition } from "./settings.registry";

/** 后台列表里的单行，既有当前值也带渲染所需的元数据（单位、范围、说明）。 */
export interface SettingView {
  key: string;
  label: string;
  description: string;
  kind: SettingDefinition["kind"];
  group: string;
  tightenWhenOn: boolean;
  risk: "normal" | "high";
  unit: string | null;
  min: number | null;
  max: number | null;
  step: number | null;
  effectNote: string | null;
  /** 同一 pairKey 的两项在后台并排显示（典型是「次数 + 统计窗口」），只影响排版 */
  pairKey: string | null;
  options: { value: string; label: string }[] | null;
  value: boolean | number | string;
  defaultValue: boolean | number | string;
  updatedAt: string | null;
  updatedBy: string | null;
}

const CACHE_TTL_MS = 3000;

@Injectable()
export class SettingsService {
  /*
   * 设置读取会出现在每次登录/授权校验的热路径上，所以加一层短缓存（3 秒）。
   * 后台改完会主动清掉对应 key 的缓存，因此本实例是「改完立即生效」；
   * 多实例部署时其他实例最多延迟 3 秒，属于可接受的最终一致。
   */
  private readonly cache = new Map<string, { value: string | null; at: number }>();

  constructor(private readonly prisma: PrismaService) {}

  /** 读取布尔开关；数据库没有记录时用注册表里的默认值。 */
  async getBoolean(key: string): Promise<boolean> {
    const definition = this.requireDefinition(key, "boolean");
    const raw = await this.readRaw(key);
    if (raw === null) return definition.defaultValue as boolean;
    return raw === "true";
  }

  /** 读取数字参数（天数、秒数、条数…）；库里的值非法时退回默认值并修正为默认。 */
  async getNumber(key: string): Promise<number> {
    const definition = this.requireDefinition(key, "number");
    const fallback = definition.defaultValue as number;
    const raw = await this.readRaw(key);
    if (raw === null) return fallback;
    const parsed = Number(raw);
    if (!Number.isFinite(parsed)) return fallback;
    return parsed;
  }

  /** 后台列表：注册表里的每一项都返回，附带当前库里的值与渲染元数据。 */
  async list(): Promise<SettingView[]> {
    const rows = await this.prisma.systemSetting.findMany();
    const byKey = new Map(rows.map((row) => [row.key, row]));
    return SETTING_DEFINITIONS.map((definition) => {
      const row = byKey.get(definition.key);
      return {
        key: definition.key,
        label: definition.label,
        description: definition.description,
        kind: definition.kind,
        group: definition.group,
        tightenWhenOn: definition.tightenWhenOn ?? false,
        risk: definition.risk ?? "normal",
        unit: definition.unit ?? null,
        min: definition.min ?? null,
        max: definition.max ?? null,
        step: definition.step ?? null,
        effectNote: definition.effectNote ?? null,
        pairKey: definition.pairKey ?? null,
        options: definition.options ?? null,
        value: row ? this.decode(definition, row.value) : definition.defaultValue,
        defaultValue: definition.defaultValue,
        updatedAt: row ? row.updatedAt.toISOString() : null,
        updatedBy: row?.updatedBy ?? null,
      };
    });
  }

  /** 写入一项；按注册表的类型与范围校验，不合法直接拒绝（不让脏值进库）。 */
  async setValue(
    key: string,
    input: boolean | number | string,
    updatedBy: string,
  ): Promise<SettingView> {
    const definition = SETTING_MAP.get(key);
    if (!definition) throw new AppError("INVALID_ARGUMENT", `Unknown setting key: ${key}`);
    this.assertWritable(key, definition, input);
    const raw = this.encode(definition, input);
    await this.prisma.systemSetting.upsert({
      where: { key },
      create: { key, value: raw, valueType: definition.kind, updatedBy },
      update: { value: raw, updatedBy },
    });
    this.cache.delete(key);
    return this.readBack(key);
  }

  /** 恢复默认：直接删掉这条记录，读取时自然回落到注册表默认值。 */
  async reset(key: string, updatedBy: string): Promise<SettingView> {
    const definition = SETTING_MAP.get(key);
    if (!definition) throw new AppError("INVALID_ARGUMENT", `Unknown setting key: ${key}`);
    await this.prisma.systemSetting.deleteMany({ where: { key } });
    this.cache.delete(key);
    const view = await this.readBack(key);
    return { ...view, updatedBy };
  }

  /**
   * 写入前的业务防线：演示模式在生产环境永远不能打开。
   * 为什么后台也要拦：启动检查只能拦住「已写库的脏值」，拦不住「人在后台手滑点开关」；
   * 两层都保留——后台拦写入，启动拦历史数据与人工 SQL。
   */
  private assertWritable(
    key: string,
    definition: SettingDefinition,
    input: boolean | number | string,
  ): void {
    if (key !== "admin.demoModeEnabled") return;
    const enabled = definition.kind === "boolean" ? input === true : String(input) === "true";
    const env = (config.nodeEnv ?? "").trim().toLowerCase();
    const productionLike = !["development", "test", "local"].includes(env);
    if (enabled && productionLike) {
      throw new AppError("FORBIDDEN", "生产环境禁止开启演示模式");
    }
  }

  private requireDefinition(key: string, kind: SettingDefinition["kind"]): SettingDefinition {    const definition = SETTING_MAP.get(key);
    if (!definition) throw new AppError("INVALID_ARGUMENT", `Unknown setting key: ${key}`);
    if (definition.kind !== kind) {
      throw new AppError(
        "INVALID_ARGUMENT",
        `Setting ${key} is ${definition.kind}, not ${kind}`,
      );
    }
    return definition;
  }

  /** 把库里的字符串还原成强类型值；脏数据按默认值处理，避免线上被一个坏值拖死。 */
  private decode(definition: SettingDefinition, raw: string): boolean | number | string {
    if (definition.kind === "boolean") return raw === "true";
    if (definition.kind === "number") {
      const parsed = Number(raw);
      return Number.isFinite(parsed) ? parsed : definition.defaultValue;
    }
    return raw;
  }

  /** 把后台传进来的值转成库里存的字符串，同时做类型/范围校验。 */
  private encode(definition: SettingDefinition, input: boolean | number | string): string {
    if (definition.kind === "boolean") {
      if (typeof input !== "boolean") {
        throw new AppError("INVALID_ARGUMENT", `${definition.key} 只接受 true / false`);
      }
      return input ? "true" : "false";
    }

    if (definition.kind === "number") {
      const value = typeof input === "number" ? input : Number(input);
      if (!Number.isFinite(value)) {
        throw new AppError("INVALID_ARGUMENT", `${definition.key} 必须是数字`);
      }
      if ((definition.integer ?? true) && !Number.isInteger(value)) {
        throw new AppError("INVALID_ARGUMENT", `${definition.key} 必须是整数`);
      }
      if (definition.min !== undefined && value < definition.min) {
        throw new AppError(
          "INVALID_ARGUMENT",
          `${definition.label}不能小于 ${definition.min}${definition.unit ?? ""}`,
        );
      }
      if (definition.max !== undefined && value > definition.max) {
        throw new AppError(
          "INVALID_ARGUMENT",
          `${definition.label}不能大于 ${definition.max}${definition.unit ?? ""}`,
        );
      }
      return String(value);
    }

    if (definition.kind === "enum") {
      const value = String(input);
      const allowed = (definition.options ?? []).map((option) => option.value);
      if (!allowed.includes(value)) {
        throw new AppError("INVALID_ARGUMENT", `${definition.key} 只能取 ${allowed.join(" / ")}`);
      }
      return value;
    }

    const text = String(input).trim();
    if (!text) throw new AppError("INVALID_ARGUMENT", `${definition.key} 不能为空`);
    return text;
  }

  private async readBack(key: string): Promise<SettingView> {
    const rows = await this.list();
    const view = rows.find((item) => item.key === key);
    if (!view) throw new AppError("INTERNAL_ERROR", "Setting write succeeded but read back failed");
    return view;
  }

  private async readRaw(key: string): Promise<string | null> {
    const cached = this.cache.get(key);
    const now = Date.now();
    if (cached && now - cached.at < CACHE_TTL_MS) return cached.value;
    const row = await this.prisma.systemSetting.findUnique({ where: { key } });
    const value = row?.value ?? null;
    this.cache.set(key, { value, at: now });
    return value;
  }
}
