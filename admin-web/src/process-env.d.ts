/*
 * admin-web 没有引入 @types/node（浏览器工程不需要 Node 全局类型），
 * 但 vite.config.ts 需要读 ADMIN_API_TARGET 环境变量做本地联调。
 * 这里只声明用到的 process.env 形状，避免为一行配置安装整套 Node 类型。
 */
declare const process: {
  env: Record<string, string | undefined>;
};
