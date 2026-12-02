import type { NextConfig } from "next";

/*
 * 开发期同源代理：/web/*、/public/* 转发到服务端，浏览器视角同源，Cookie 天然可用。
 * 生产目标为同源反代（网站与 API 同域名），具体部署配置按实际生产环境确定（D2/补充约束 4）。
 * API_PROXY_TARGET 仅用于本地验证时指向临时服务实例，默认常驻 3000。
 * 注意：rewrites 在 build 时固化进 routes-manifest，next start 不会重读本配置；
 * 本地用生产模式联调临时实例时，必须带 API_PROXY_TARGET 重新 build（T-WEB-03 实测结论）。
 */
const apiTarget = process.env.API_PROXY_TARGET ?? "http://127.0.0.1:3000";

const nextConfig: NextConfig = {
  poweredByHeader: false,
  async rewrites() {
    return [
      { source: "/web/:path*", destination: `${apiTarget}/web/:path*` },
      { source: "/public/:path*", destination: `${apiTarget}/public/:path*` },
    ];
  },
};

export default nextConfig;