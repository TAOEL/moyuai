import type { ReactNode } from "react";
import { Icon } from "./Icon";

export function Card({
  children,
  className = "",
  padded = true,
}: {
  children: ReactNode;
  className?: string;
  padded?: boolean;
}) {
  return <div className={`card ${padded ? "card-pad" : ""} ${className}`}>{children}</div>;
}

export function Badge({
  children,
  tone = "muted",
}: {
  children: ReactNode;
  tone?: "muted" | "ok" | "warn" | "danger" | "accent";
}) {
  const cls = tone === "ok" ? "badge badge-ok" : tone === "warn" ? "badge badge-warn" : tone === "danger" ? "badge badge-danger" : tone === "accent" ? "badge badge-accent" : "badge";
  return <span className={cls}>{children}</span>;
}

export function Stat({
  label,
  value,
  hint,
  size = "lg",
}: {
  label: string;
  value: ReactNode;
  hint?: string;
  size?: "lg" | "sm";
}) {
  return (
    <div>
      <p className="stat-label">{label}</p>
      <p className={size === "lg" ? "stat-value" : "stat-value-sm"}>{value}</p>
      {hint ? <p className="meta" style={{ marginTop: 6 }}>{hint}</p> : null}
    </div>
  );
}

export function Alert({
  children,
  tone = "info",
}: {
  children: ReactNode;
  tone?: "info" | "warn" | "danger";
}) {
  return <div className={tone === "warn" ? "alert alert-warn" : tone === "danger" ? "alert alert-danger" : "alert"}>{children}</div>;
}

export function EmptyState({
  title,
  description,
  action,
  icon = "package",
}: {
  title: string;
  description?: string;
  action?: ReactNode;
  icon?: "package" | "search" | "message" | "credit" | "device";
}) {
  return (
    <div className="empty">
      <div className="feature-icon" style={{ margin: "0 auto 16px" }}>
        <Icon name={icon} size={18} />
      </div>
      <p style={{ color: "var(--text)", fontSize: 15, margin: "0 0 6px" }}>{title}</p>
      {description ? <p style={{ margin: "0 auto", maxWidth: 420 }}>{description}</p> : null}
      {action ? <div style={{ marginTop: 20 }}>{action}</div> : null}
    </div>
  );
}
