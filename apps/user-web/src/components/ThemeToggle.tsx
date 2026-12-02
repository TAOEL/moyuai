"use client";

import { useEffect, useState } from "react";
import { Icon } from "./ui/Icon";

/*
 * 主题开关：把 data-theme 写到 <html> 并存 localStorage。
 * 首屏由 layout.tsx 的内联脚本先设一次，这里只负责切换，避免刷新闪白。
 */
export function ThemeToggle() {
  const [theme, setTheme] = useState<"dark" | "light">("dark");

  useEffect(() => {
    const current = document.documentElement.getAttribute("data-theme");
    setTheme(current === "light" ? "light" : "dark");
  }, []);

  function toggle() {
    const next = theme === "dark" ? "light" : "dark";
    setTheme(next);
    document.documentElement.setAttribute("data-theme", next);
    try {
      localStorage.setItem("moyu-theme", next);
    } catch {
      /* 隐私模式下写不了 localStorage，只影响下次记忆，不影响本次切换 */
    }
  }

  return (
    <button
      type="button"
      className="icon-btn"
      onClick={toggle}
      aria-label={theme === "dark" ? "切换到浅色" : "切换到深色"}
      title={theme === "dark" ? "切换到浅色" : "切换到深色"}
    >
      <Icon name={theme === "dark" ? "sun" : "moon"} size={16} />
    </button>
  );
}
