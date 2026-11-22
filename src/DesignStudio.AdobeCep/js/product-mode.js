/*
 * 运行形态开关（构建期唯一需要替换的一行）。
 * false = 开发/取证形态：允许 devBootstrap 自动登录、selftest 自动三步、diag 落盘。
 * true  = 正式包形态：由 scripts/Build-AdobeCepRelease.ps1 写入，关闭以上全部取证行为。
 * 之所以做成“开关 + 构建时改写”而不是在源码里删函数：源码保留可复跑的取证能力，
 * 正式包只是把它关掉，二者互不污染，回退也只需重装开发版。
 */
window.__DS_PRODUCT_MODE = false;
