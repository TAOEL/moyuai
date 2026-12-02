import Link from "next/link";
import type { ReactNode } from "react";
import { Icon } from "./Icon";

/*
 * 按钮只有三档（主 / 次 / 幽灵）+ 危险态，对应 DESIGN.md §4。
 * 需要跳转时渲染 Link，需要动作时渲染 button，样式同一套 class，避免页面各写各的。
 */
export function Button({
  children,
  href,
  variant = "secondary",
  size = "md",
  block = false,
  icon,
  type = "button",
  onClick,
  disabled,
  className = "",
}: {
  children: ReactNode;
  href?: string;
  variant?: "primary" | "secondary" | "ghost" | "danger";
  size?: "sm" | "md" | "lg";
  block?: boolean;
  icon?: ReactNode;
  type?: "button" | "submit";
  onClick?: () => void;
  disabled?: boolean;
  className?: string;
}) {
  const classes = [
    "btn",
    variant === "primary" ? "btn-primary" : "",
    variant === "ghost" ? "btn-ghost" : "",
    variant === "danger" ? "btn-danger" : "",
    size === "sm" ? "btn-sm" : size === "lg" ? "btn-lg" : "",
    block ? "btn-block" : "",
    className,
  ]
    .filter(Boolean)
    .join(" ");

  if (href) {
    return (
      <Link href={href} className={classes}>
        {children}
        {icon}
      </Link>
    );
  }

  return (
    <button type={type} className={classes} onClick={onClick} disabled={disabled}>
      {children}
      {icon}
    </button>
  );
}

export function ArrowIcon() {
  return <Icon name="arrow-right" size={15} />;
}
