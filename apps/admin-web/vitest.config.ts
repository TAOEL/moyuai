import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  test: {
    // 页面测试只做纯渲染与结构断言；dataProvider 测试是普通 TS，同一套 node 环境跑。
    environment: "node",
    include: ["tests/**/*.test.{ts,tsx}"],
  },
});
