import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SETTING_DEFINITIONS, SETTING_MAP, SettingDefinition } from "./settings.registry";

export interface SettingView {
  key: string;
  label: string;
  description: string;
  kind: SettingDefinition["kind"];
  group: string;
  tightenWhenOn: boolean;
  value: boolean;
  defaultValue: boolean;
  updatedAt: string | null;
  updatedBy: string | null;
}

const CACHE_TTL_MS = 3000;

@Injectable()
export class SettingsService {
  /*
   * 开关读取会出现在每次登录/授权校验的热路径上，所以加一层短缓存（3 秒）。
   * 后台改完会主动清掉对应 key 的缓存，因此本实例是「改完立即生效」；
   * 多实例部署时其他实例最多延迟 3 秒，属于可接受的最终一致。
   */
  private readonly cache = new Map<string, { value: string | null; at: number }>();

  constructor(private readonly prisma: PrismaService) {}

  /** 读取布尔开关；数据库没有记录时用注册表里的默认值。 */
  async getBoolean(key: string): Promise<boolean> {
    const definition = SETTING_MAP.get(key);
    if (!definition) throw new AppError("INVALID_ARGUMENT", `Unknown setting key: ${key}`);
    const raw = await this.readRaw(key);
    if (raw === null) return definition.defaultValue;
    return raw === "true";
  }

  /** 后台列表：注册表里的每一项都返回，附带当前库里的值。 */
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
        tightenWhenOn: definition.tightenWhenOn,
        value: row ? row.value === "true" : definition.defaultValue,
        defaultValue: definition.defaultValue,
        updatedAt: row ? row.updatedAt.toISOString() : null,
        updatedBy: row?.updatedBy ?? null,
      };
    });
  }

  /** 写入开关；不存在则插入。写入后清缓存，保证下一次读取立刻拿到新值。 */
  async setBoolean(key: string, value: boolean, updatedBy: string): Promise<SettingView> {
    const definition = SETTING_MAP.get(key);
    if (!definition) throw new AppError("INVALID_ARGUMENT", `Unknown setting key: ${key}`);
    const raw = value ? "true" : "false";
    await this.prisma.systemSetting.upsert({
      where: { key },
      create: { key, value: raw, valueType: definition.kind, updatedBy },
      update: { value: raw, updatedBy },
    });
    this.cache.delete(key);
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
