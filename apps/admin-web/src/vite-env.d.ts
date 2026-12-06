/// <reference types="vite/client" />

/*
 * 后台前端可用的编译期变量。
 * 只放「部署地址」这类静态配置，不放任何开关或密钥：
 * 行为参数一律走后端 settings（数据库 + 后台可改），前端不持有开关。
 */
interface ImportMetaEnv {
  /** 统一登录所在的用户端地址，默认 http://127.0.0.1:3001 */
  readonly VITE_USER_WEB_ORIGIN?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
