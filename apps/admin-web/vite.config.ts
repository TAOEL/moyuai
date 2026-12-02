import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  // 生产环境由 Nest 同源托管在 /admin-next 下；开发时也沿用同一路径语义。
  base: "/admin-next/",
  plugins: [react()],
  build: {
    rollupOptions: {
      output: {
        // 只拆"改动频率极低、且启动就要用"的两族库：
        //   react 全家、refinedev/query 数据层。
        // 其余（antd、rc-*、dayjs 等）交给 Rollup 默认策略：
        // 只有少数页面才用到的重型组件（如 Table）会自动进异步包，首屏不必下载。
        // 反过来强行给 antd 指定 vendor 包会把异步页面的依赖也搬到首屏，实测首屏变大 590 KB。
        manualChunks(id: string) {
          if (!id.includes("node_modules")) return undefined;
          if (/[\\/]node_modules[\\/](react|react-dom|scheduler|react-router|react-router-dom)[\\/]/.test(id)) {
            return "vendor-react";
          }
          if (id.includes("@refinedev") || id.includes("@tanstack")) return "vendor-data";
          // 样式引擎 + 底层工具 + 日期库：它们互相依赖，必须同组（拆开实测会循环引用）；
          // 但它们都不反向依赖 antd 组件，整组拆出来是安全的。
          if (
            id.includes("@ant-design/cssinjs") ||
            /[\\/]node_modules[\\/](dayjs|rc-util)[\\/]/.test(id)
          ) {
            return "vendor-style";
          }
          return undefined;
        },
      },
    },
  },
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
