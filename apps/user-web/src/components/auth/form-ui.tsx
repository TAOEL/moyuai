"use client";

import type { ReactNode } from "react";

/**
 * 表单共用件：规格来自 DESIGN.md §9（输入 8px 圆角、标签在上、错误行不用 toast）。
 * 为什么共用：登录/注册/重置密码的规格必须一致，避免各写一套漂移。
 */

export function Field({
  label,
  hint,
  children,
}: {
  label: string;
  hint?: string;
  children: ReactNode;
}) {
  return (
    <label className="field">
      <span className="field-label">{label}</span>
      {children}
      {hint ? <span className="hint">{hint}</span> : null}
    </label>
  );
}

export const inputClass = "input";

export function PrimaryButton({
  busy,
  busyText,
  children,
}: {
  busy: boolean;
  busyText: string;
  children: ReactNode;
}) {
  return (
    <button type="submit" disabled={busy} className="btn btn-primary btn-block">
      {busy ? busyText : children}
    </button>
  );
}

/** 状态行：失败带原因（人话），成功/提示各一色；永远配文字不只靠颜色。 */
export function StateRow({
  tone,
  children,
}: {
  tone: "error" | "success" | "info";
  children: ReactNode;
}) {
  const cls =
    tone === "error" ? "alert alert-danger" : tone === "success" ? "alert" : "alert alert-warn";
  return (
    <p role={tone === "error" ? "alert" : "status"} className={cls} style={{ margin: 0 }}>
      {children}
    </p>
  );
}
