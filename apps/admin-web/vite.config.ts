import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  // 生产环境由 Nest 同源托管在 /admin-next 下；开发时也沿用同一路径语义。
  base: "/admin-next/",
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      // 只代理 Admin API；Cookie 的 path 是 /admin，同源代理可保留 Origin 与 Set-Cookie。
      // ADMIN_API_TARGET 仅本地联调临时实例用（T-WEB-04 验收），默认常驻 3000。
      "/admin": {
        target: process.env.ADMIN_API_TARGET ?? "http://127.0.0.1:3000",
        changeOrigin: false,
      },
    },
  },
});
