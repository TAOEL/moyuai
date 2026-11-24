import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  test: {
    // 订阅页只做纯渲染与结构断言，不需要模拟浏览器 DOM。
    environment: "node",
    include: ["tests/**/*.test.tsx"],
  },
});
