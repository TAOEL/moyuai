/*
 * 运行时配置：面板要连的服务端地址，以及上报给服务端的版本号。
 *
 * 为什么单独一个文件：CEP 面板里地址不能写死，换正式服务器时不该再改源码重新打包。
 * 开发源默认指向本机回环；scripts/Build-AdobeCepRelease.ps1 会用 -ApiBaseUrl / -AppVersion
 * 重写本文件，让 manifest 版本、zip 名、上报版本三者一致。
 *
 * 加载顺序要求：必须在 cloud.js 之前（cloud.js 读取这两个全局值）。
 */
window.__DS_CLOUD_BASE_URL = "http://127.0.0.1:3000";
window.__DS_APP_VERSION = "0.1.3-c4";
