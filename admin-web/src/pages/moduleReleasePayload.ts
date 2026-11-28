import type { AdminModuleReleaseInput } from "../api/types";

// T4-06：表单只产生服务端可重新验签的输入。这里集中收口，避免页面
// 继续夹带旧台账字段（sha256/sizeBytes/downloadUrl/signature）让测试误判。
export interface ModuleReleaseFormValues {
  moduleKey: string;
  host: string;
  channel: "stable" | "beta";
  version: string;
  artifactRef: string;
  manifestJson: string;
  notes?: string;
  reason: string;
}

export function buildModuleReleasePayload(values: ModuleReleaseFormValues): AdminModuleReleaseInput {
  return {
    moduleKey: values.moduleKey.trim(),
    host: values.host,
    channel: values.channel,
    version: values.version.trim(),
    artifactRef: values.artifactRef.trim(),
    manifestJson: values.manifestJson,
    notes: values.notes?.trim() || undefined,
    reason: values.reason.trim(),
  };
}
