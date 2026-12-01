"use client";

import type { ReactNode } from "react";

/**
 * 表单共用件：规格照 DESIGN.md §4（输入 input-bg/line 边/7px 圆角/标签在上 11px muted；
 * 主按钮最小高 36px、进行中禁用+wait；状态行单行落地不用 toast）。
 * 为什么共用：登录/注册两表单规格必须一致，避免各写一套漂移。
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
    <label className="block">
      <span className="mb-1 block text-[11px] text-muted">{label}</span>
      {children}
      {hint ? <span className="mt-1 block text-[11px] text-muted">{hint}</span> : null}
    </label>
  );
}

export const inputClass =
  "w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text transition-colors placeholder:text-muted/60";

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
    <button
      type="submit"
      disabled={busy}
      className="min-h-9 w-full rounded-control bg-accent px-4 py-2 text-[13px] font-bold text-accent-ink transition-colors hover:bg-accent/90 disabled:cursor-wait disabled:opacity-45"
    >
      {busy ? busyText : children}
    </button>
  );
}

/** 状态行：失败带原因（人话），成功/提示各一色；永远配文字不只靠颜色（DESIGN.md §2.1）。 */
export function StateRow({
  tone,
  children,
}: {
  tone: "error" | "success" | "info";
  children: ReactNode;
}) {
  return (
    <p
      role={tone === "error" ? "alert" : "status"}
      className={`rounded-control border px-3 py-2 text-[12px] leading-relaxed ${
        tone === "error"
          ? "border-danger/40 bg-danger/10 text-danger"
          : tone === "success"
            ? "border-accent-dark bg-accent-dark/20 text-accent"
            : "border-line bg-card text-muted"
      }`}
    >
      {children}
    </p>
  );
}