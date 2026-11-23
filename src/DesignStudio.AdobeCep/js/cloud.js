// C4 步骤 4：CEP 面板的在线授权客户端。
// 与服务端 CDR 云客户端保持同一套协议：登录 -> 设备注册 -> 挑战签名 -> 激活 -> 状态校验。
// CEP 没有 DPAPI，设备私钥以 JWK 形式存 localStorage；这比 CDR 的 DPAPI 弱，
// 属于 CEP 运行时的既有约束，后续如需更强保护要改用宿主侧密钥容器。
(function () {
  "use strict";

  /*
   * 地址与版本来自 js/runtime-config.js（由构建脚本按发布环境重写），
   * 这里只留兜底值：开发时忘了加载配置文件也能跑到本机服务端。
   * 末尾斜杠统一去掉，避免拼出 //v1/... 这样的路径被服务端判错。
   */
  var BASE_URL = String(window.__DS_CLOUD_BASE_URL || "http://127.0.0.1:3000").replace(/\/+$/, "");
  var PRODUCT_ID = "prod_designstudio";
  var APP_VERSION = String(window.__DS_APP_VERSION || "0.1.3-c4");
  var DEVICE_NAME = "Adobe CEP / " + navigator.platform;
  var SESSION_KEY = "ds.cloud.session.v1";
  var DEVICE_KEY_KEY = "ds.cloud.devicekey.v1";
  var INSTALL_ID_KEY = "ds.cloud.installid.v1";
  var TRUST_PATH = "keys/license-keys.json";

  function cloudError(code, message, details) {
    var error = new Error(message || code);
    error.code = code;
    // 服务端只在拒收时给 details.reasons（原因类别，不含命中词），原样带给 UI 翻译。
    error.details = details || null;
    return error;
  }

  function readStorage(key) {
    try {
      var raw = window.localStorage.getItem(key);
      return raw ? JSON.parse(raw) : null;
    } catch (error) {
      return null;
    }
  }

  function writeStorage(key, value) {
    try {
      if (value === null) {
        window.localStorage.removeItem(key);
      } else {
        window.localStorage.setItem(key, JSON.stringify(value));
      }
    } catch (error) {
      // 本地存储不可用时仍然允许本次会话工作，只是重启后需要重新登录。
    }
  }

  function bytesToBase64(buffer) {
    var bytes = new Uint8Array(buffer);
    var chunk = "";
    for (var i = 0; i < bytes.length; i += 1) {
      chunk += String.fromCharCode(bytes[i]);
    }
    return window.btoa(chunk);
  }

  function base64ToBytes(base64) {
    var binary = window.atob(base64);
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i += 1) {
      bytes[i] = binary.charCodeAt(i);
    }
    return bytes;
  }

  function base64UrlToBytes(value) {
    var text = value.replace(/-/g, "+").replace(/_/g, "/");
    while (text.length % 4 !== 0) {
      text += "=";
    }
    return base64ToBytes(text);
  }

  function utf8(text) {
    return new window.TextEncoder().encode(text);
  }

  async function sha256Hex(text) {
    var digest = await window.crypto.subtle.digest("SHA-256", utf8(text));
    return Array.prototype.map
      .call(new Uint8Array(digest), function (b) {
        return ("0" + b.toString(16)).slice(-2);
      })
      .join("");
  }

  function pemToDer(pem) {
    var body = String(pem)
      .replace(/-----BEGIN PUBLIC KEY-----/, "")
      .replace(/-----END PUBLIC KEY-----/, "")
      .replace(/\s+/g, "");
    return base64ToBytes(body);
  }

  function decodeJwtPart(part) {
    return JSON.parse(new window.TextDecoder("utf-8").decode(base64UrlToBytes(part)));
  }

  function newIdempotencyKey() {
    return "cep-" + Date.now() + "-" + Math.random().toString(16).slice(2, 10);
  }

  // 服务端只接受 cdr / photoshop / illustrator 三个宿主值，这里按真实宿主映射。
  function hostKey() {
    var name = String(window.__dsHostName || navigator.userAgent || "").toLowerCase();
    if (name.indexOf("illustrator") >= 0) return "illustrator";
    return "photoshop";
  }

  async function request(method, path, body, accessToken, idempotencyKey) {
    var headers = { "Content-Type": "application/json; charset=utf-8" };
    headers["X-Correlation-Id"] = "cep-" + Date.now() + "-" + Math.random().toString(16).slice(2, 8);
    if (accessToken) headers.Authorization = "Bearer " + accessToken;
    if (idempotencyKey) headers["Idempotency-Key"] = idempotencyKey;
    var response;
    try {
      response = await fetch(BASE_URL + path, {
        method: method,
        headers: headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        cache: "no-store"
      });
    } catch (error) {
      throw cloudError("CLOUD_UNAVAILABLE", "无法连接本地授权服务（" + BASE_URL + "）：" + (error && error.message));
    }
    var text = await response.text();
    var document = null;
    try {
      document = text ? JSON.parse(text) : null;
    } catch (error) {
      throw cloudError("INVALID_RESPONSE", "授权服务返回了非 JSON 内容。");
    }
    if (!response.ok) {
      var info = (document && document.error) || {};
      throw cloudError(
        String(info.code || "HTTP_" + response.status),
        String(info.message || response.statusText),
        info.details || null
      );
    }
    return document || {};
  }

  function session() {
    return readStorage(SESSION_KEY) || {};
  }

  function saveSession(next) {
    writeStorage(SESSION_KEY, next);
  }

  function clearSession() {
    writeStorage(SESSION_KEY, null);
  }

  function installId() {
    var existing = readStorage(INSTALL_ID_KEY);
    if (existing && existing.id) return existing.id;
    var id = "cep-install-" + Date.now() + "-" + Math.random().toString(16).slice(2, 10);
    writeStorage(INSTALL_ID_KEY, { id: id });
    return id;
  }

  async function deviceKey() {
    var stored = readStorage(DEVICE_KEY_KEY);
    if (stored && stored.jwk) {
      var imported = await window.crypto.subtle.importKey(
        "jwk",
        stored.jwk,
        { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" },
        true,
        ["sign"]
      );
      return { privateKey: imported, publicBase64: stored.publicBase64 };
    }
    var pair = await window.crypto.subtle.generateKey(
      { name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" },
      true,
      ["sign", "verify"]
    );
    var jwk = await window.crypto.subtle.exportKey("jwk", pair.privateKey);
    var spki = await window.crypto.subtle.exportKey("spki", pair.publicKey);
    var record = { jwk: jwk, publicBase64: bytesToBase64(spki) };
    writeStorage(DEVICE_KEY_KEY, record);
    return { privateKey: pair.privateKey, publicBase64: record.publicBase64 };
  }

  async function signCanonical(privateKey, canonical) {
    var signature = await window.crypto.subtle.sign("RSASSA-PKCS1-v1_5", privateKey, utf8(canonical));
    return bytesToBase64(signature);
  }

  /*
   * 续期是一次性凭证轮换：服务端换发新 refreshToken 后旧令牌立刻作废，
   * 再拿旧令牌来一次（哪怕只是并发重试）就会被判成令牌盗用，整个会话族被撤销，
   * 表现为面板一重启就退回“待激活”。面板启动时公告加载与快照刷新会同时触发续期，
   * 所以这里做两件事：单飞（同一时刻只发一次）+ 幂等键由 refreshToken 派生，
   * 万一还是撞上，服务端按“已知重复”返回 CREDENTIAL_REPLAY_REJECTED，不会撤会话。
   */
  var refreshInFlight = null;

  // 与服务端幂等键长度口径对齐：前缀 + 24 位十六进制摘要。
  async function refreshIdempotencyKey(refreshToken) {
    var digest = await sha256Hex(String(refreshToken));
    return "cep-refresh-" + digest.slice(0, 24);
  }

  // 只把令牌字段合并进最新会话再落盘，避免两个调用方各持旧副本互相覆盖。
  function persistTokens(tokens) {
    var latest = session();
    latest.accessToken = tokens.accessToken;
    if (tokens.refreshToken) latest.refreshToken = tokens.refreshToken;
    latest.accessExpiresAt = Date.now() + Number(tokens.expiresIn || 0) * 1000;
    saveSession(latest);
    return latest;
  }

  async function refreshOnce(refreshToken) {
    var document = await request(
      "POST",
      "/auth/refresh",
      { refreshToken: refreshToken },
      undefined,
      await refreshIdempotencyKey(refreshToken)
    );
    var tokens = document.tokens || {};
    if (!tokens.accessToken) throw cloudError("INVALID_RESPONSE", "续期响应缺少 accessToken。");
    persistTokens(tokens);
    return tokens;
  }

  async function ensureAccessToken(state) {
    if (state.accessToken && state.accessExpiresAt && Date.now() < state.accessExpiresAt - 60000) {
      return state;
    }
    if (!state.refreshToken) {
      throw cloudError("SESSION_EXPIRED", "登录已过期，请重新登录。");
    }
    if (!refreshInFlight) {
      refreshInFlight = refreshOnce(state.refreshToken);
      // 成功和失败都要清标志，否则下一次过期会一直等一个已经结束的 promise。
      refreshInFlight.then(
        function () { refreshInFlight = null; },
        function () { refreshInFlight = null; }
      );
    }
    var tokens;
    try {
      tokens = await refreshInFlight;
    } catch (error) {
      if (error && error.code === "CREDENTIAL_REPLAY_REJECTED") {
        // 这次续期其实已经成功过（同键同请求），只是本地没拿到写入结果；用最新令牌继续。
        var latest = session();
        if (latest.accessToken && latest.refreshToken && latest.refreshToken !== state.refreshToken) {
          state.accessToken = latest.accessToken;
          state.refreshToken = latest.refreshToken;
          state.accessExpiresAt = Number(latest.accessExpiresAt || 0);
          return state;
        }
        throw cloudError("SESSION_EXPIRED", "登录已过期，请重新登录。");
      }
      throw error;
    }
    state.accessToken = tokens.accessToken;
    if (tokens.refreshToken) state.refreshToken = tokens.refreshToken;
    state.accessExpiresAt = Date.now() + Number(tokens.expiresIn || 0) * 1000;
    return state;
  }

  async function login(email, password) {
    var document = await request("POST", "/auth/login", { email: email, password: password });
    var tokens = document.tokens || {};
    var user = document.user || {};
    var previous = session();
    var state = {
      userId: user.userId,
      email: user.email,
      displayName: user.displayName,
      emailVerified: Boolean(user.emailVerified),
      accessToken: tokens.accessToken,
      refreshToken: tokens.refreshToken,
      accessExpiresAt: Date.now() + Number(tokens.expiresIn || 0) * 1000,
      deviceId: previous && previous.userId === user.userId ? previous.deviceId : null,
      deviceName: previous && previous.userId === user.userId ? previous.deviceName : null,
      licenseId: null,
      licenseToken: null,
      revocationEpoch: 0,
      entitlements: [],
      lastError: null,
      onlineVerifiedAt: null
    };
    saveSession(state);
    return state;
  }

  async function registerDevice(state) {
    var keys = await deviceKey();
    var document = await request(
      "POST",
      "/devices/register",
      {
        installId: installId(),
        deviceName: DEVICE_NAME,
        platform: "windows",
        host: hostKey(),
        appVersion: APP_VERSION,
        keyAlgorithm: "RS256",
        publicKey: keys.publicBase64
      },
      state.accessToken,
      newIdempotencyKey()
    );
    var device = document.device || {};
    state.deviceId = device.deviceId;
    state.deviceName = device.deviceName;
    saveSession(state);
    return state;
  }

  async function ensureDevice(state) {
    await ensureAccessToken(state);
    if (state.deviceId) return state;
    return registerDevice(state);
  }

  async function challenge(state, operation) {
    var document = await request(
      "POST",
      "/devices/" + encodeURIComponent(state.deviceId) + "/challenge?operation=" + encodeURIComponent(operation),
      {},
      state.accessToken,
      newIdempotencyKey()
    );
    var value = document.challenge || {};
    if (!value.challengeId || !value.nonce) {
      throw cloudError("INVALID_RESPONSE", "挑战响应缺少 challengeId 或 nonce。");
    }
    return value;
  }

  async function activate(activationCode) {
    var state = session();
    if (!state.accessToken) throw cloudError("LOGIN_REQUIRED", "请先登录。");
    var code = String(activationCode || "").trim();
    if (!code) throw cloudError("INVALID_ARGUMENT", "请输入激活码。");
    await ensureDevice(state);
    var keys = await deviceKey();
    var value = await challenge(state, "license.activate");
    var canonical = [
      "DESIGNSTUDIO-DEVICE-PROOF-V1",
      "license.activate",
      value.challengeId,
      value.nonce,
      state.deviceId,
      PRODUCT_ID,
      await sha256Hex(code)
    ].join("\n");
    var signature = await signCanonical(keys.privateKey, canonical);
    var document = await request(
      "POST",
      "/licenses/activate",
      {
        productId: PRODUCT_ID,
        deviceId: state.deviceId,
        challengeId: value.challengeId,
        signature: signature,
        authorizationSource: "activationCode",
        activationCode: code
      },
      state.accessToken,
      newIdempotencyKey()
    );
    var license = document.license || {};
    state.licenseId = license.licenseId;
    state.licenseToken = license.licenseToken;
    state.revocationEpoch = Number(license.revocationEpoch || 0);
    state.entitlements = Array.isArray(license.entitlements) ? license.entitlements : [];
    state.tokenExpiresAt = license.tokenExpiresAt;
    state.lastError = null;
    saveSession(state);
    return state;
  }

  async function trustKeys() {
    var cached = window.__dsTrustKeys;
    if (cached) return cached;
    // CEP 面板运行在 file:// 下，fetch 相对路径会直接抛 TypeError（Failed to fetch），
    // 因此优先使用随包脚本内联的信任集；外部 JSON 只作为回退。
    var inline = window.DesignStudioTrustKeys;
    var document = inline;
    if (!document) {
      if (window.XMLHttpRequest) {
        document = await new Promise(function (resolve, reject) {
          var xhr = new window.XMLHttpRequest();
          xhr.open("GET", TRUST_PATH, true);
          xhr.onload = function () {
            if (xhr.status && xhr.status !== 200) {
              reject(cloudError("LICENSE_TRUST_MISSING", "随包公钥文件读取失败：" + TRUST_PATH));
              return;
            }
            try {
              resolve(JSON.parse(xhr.responseText));
            } catch (error) {
              reject(cloudError("LICENSE_TRUST_MISSING", "随包公钥文件不是合法 JSON。"));
            }
          };
          xhr.onerror = function () {
            reject(cloudError("LICENSE_TRUST_MISSING", "随包公钥文件读取失败：" + TRUST_PATH));
          };
          xhr.send();
        });
      } else {
        var response = await fetch(TRUST_PATH, { cache: "no-store" });
        if (!response.ok) throw cloudError("LICENSE_TRUST_MISSING", "随包公钥文件读取失败：" + TRUST_PATH);
        document = await response.json();
      }
    }
    var map = {};
    (document.keys || []).forEach(function (entry) {
      if (entry && entry.kid && entry.publicKeyPem) map[entry.kid] = entry.publicKeyPem;
    });
    window.__dsTrustKeys = map;
    return map;
  }

  async function verifyLicenseToken(state, revocationEpoch) {
    var token = state.licenseToken;
    if (!token) throw cloudError("ONLINE_REQUIRED", "本地没有 LicenseToken，请重新激活。");
    var parts = token.split(".");
    if (parts.length !== 3) throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 结构不完整。");
    var header = decodeJwtPart(parts[0]);
    var claims = decodeJwtPart(parts[1]);
    if (header.alg !== "RS256") throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 必须使用 RS256。");
    var keys = await trustKeys();
    var pem = keys[header.kid];
    if (!pem) throw cloudError("LICENSE_TRUST_MISSING", "信任集中没有 kid=" + header.kid);
    var publicKey = await window.crypto.subtle.importKey(
      "spki",
      pemToDer(pem),
      { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" },
      false,
      ["verify"]
    );
    var signed = utf8(parts[0] + "." + parts[1]);
    var ok = await window.crypto.subtle.verify("RSASSA-PKCS1-v1_5", publicKey, base64UrlToBytes(parts[2]), signed);
    if (!ok) throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 签名校验失败。");
    var now = Math.floor(Date.now() / 1000);
    if (claims.iss !== "designstudio-cloud") throw cloudError("LICENSE_TOKEN_INVALID", "iss 不匹配。");
    if (claims.aud !== "designstudio-plugin") throw cloudError("LICENSE_TOKEN_INVALID", "aud 不匹配。");
    if (claims.productId !== PRODUCT_ID) throw cloudError("LICENSE_TOKEN_INVALID", "productId 不匹配。");
    if (claims.deviceId !== state.deviceId) throw cloudError("LICENSE_TOKEN_INVALID", "deviceId 不匹配。");
    if (typeof claims.exp === "number" && now > claims.exp + 60) throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 已过期。");
    if (typeof claims.nbf === "number" && now < claims.nbf - 60) throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 尚未生效。");
    if (Number(claims.revocationEpoch || 0) !== Number(revocationEpoch || 0)) {
      throw cloudError("LICENSE_TOKEN_INVALID", "LicenseToken 与在线撤销版本不一致。");
    }
    return claims;
  }

  function hasEntitlement(entitlements, key) {
    var found = false;
    (entitlements || []).forEach(function (item) {
      if (item && item.key === key && item.value !== false) found = true;
    });
    return found;
  }

  async function status() {
    var state = session();
    // 取证：门禁失败时必须能看出是“没设备”“token 过期”还是“某次请求被服务端拒”，
    // 否则日志里只剩一个 CLOUD_UNAVAILABLE，排查只能靠猜。
    if (window.DesignStudioDiag) {
      window.DesignStudioDiag.append(
        "cloud.status pre device=" + (state.deviceId || "none") +
        " hasAccess=" + Boolean(state.accessToken) +
        " hasRefresh=" + Boolean(state.refreshToken) +
        " accessLeftMs=" + (state.accessExpiresAt ? Number(state.accessExpiresAt) - Date.now() : -1)
      );
    }
    try {
      if (!state.accessToken) throw cloudError("LOGIN_REQUIRED", "请先登录。");
      if (!state.deviceId) throw cloudError("DEVICE_NOT_REGISTERED", "请先注册设备。");
      await ensureAccessToken(state);
      var document = await request(
        "GET",
        "/licenses/status?productId=" + encodeURIComponent(PRODUCT_ID) + "&deviceId=" + encodeURIComponent(state.deviceId),
        undefined,
        state.accessToken
      );
      var license = document.license || {};
      state.licenseId = license.licenseId;
      state.revocationEpoch = Number(license.revocationEpoch || 0);
      state.entitlements = Array.isArray(license.entitlements) ? license.entitlements : [];
      state.onlineVerifiedAt = Date.now();
      state.lastError = null;
      saveSession(state);
      if (window.DesignStudioDiag) {
        window.DesignStudioDiag.append(
          "cloud.status ok license=" + String(license.licenseId || "-") +
          " status=" + String(license.status || "-") +
          " epoch=" + Number(license.revocationEpoch || 0) +
          " ent=" + JSON.stringify(state.entitlements)
        );
      }
      return license;
    } catch (error) {
      if (window.DesignStudioDiag) {
        window.DesignStudioDiag.append(
          "cloud.status failed code=" + (error && error.code ? error.code : "?") +
          " msg=" + (error && error.message ? String(error.message).slice(0, 200) : "-")
        );
      }
      throw error;
    }
  }

  // 所有需要授权的面板命令先走这里：在线校验 status，激活态与权益缺一不可。
  async function ensureAccess(entitlementKey) {
    var license;
    try {
      license = await status();
    } catch (error) {
      var stale = session();
      stale.entitlements = [];
      stale.onlineVerifiedAt = null;
      stale.lastError = error.code || "CLOUD_UNAVAILABLE";
      saveSession(stale);
      throw cloudError("CLOUD_UNAVAILABLE", "在线授权校验失败；离线使用已禁用（" + (error.code || "NETWORK") + "）。");
    }
    // 为什么这里必须重新读一次会话：status() 只把最新的 token/撤销版本/权益写进本地存储，
    // 手上这份还是调用 status() 之前的旧快照。拿旧快照判权益，会把“本次刚拿到 core.app”
    // 判成“缺少权益 core.app”，表现为首次刷新/首次提交必失败、再点一次才通过。
    var state = session();
    if (String(license.status) !== "active") {
      state.entitlements = [];
      saveSession(state);
      throw cloudError("LICENSE_INACTIVE", "授权未激活或已被撤销，请重新激活。");
    }
    await verifyLicenseToken(state, state.revocationEpoch);
    if (entitlementKey && !hasEntitlement(state.entitlements, entitlementKey)) {
      throw cloudError("ENTITLEMENT_REQUIRED", "缺少权益：" + entitlementKey);
    }
    return state;
  }

  function requireSession(state) {
    if (!state.accessToken) throw cloudError("LOGIN_REQUIRED", "请先登录。");
    if (!state.deviceId) throw cloudError("DEVICE_NOT_REGISTERED", "请先注册设备。");
  }

  // C3-A2：公告只返回服务端当前生效的条目，产品级与全局公告已合并。
  async function announcements() {
    var state = session();
    requireSession(state);
    await ensureAccessToken(state);
    var document = await request(
      "GET",
      "/announcements?productId=" + encodeURIComponent(PRODUCT_ID),
      undefined,
      state.accessToken
    );
    return Array.isArray(document.announcements) ? document.announcements : [];
  }

  // C3-A2：发布清单。hostVersion 让服务端滤掉当前宿主装不上的版本；
  // 撤回版本仍会返回，只带 withdrawn 标记，面板据此只提示不推荐升级。
  async function releases() {
    var state = session();
    requireSession(state);
    await ensureAccessToken(state);
    var hostVersion = String(window.__dsHostVersion || "");
    var path = "/releases?productId=" + encodeURIComponent(PRODUCT_ID) +
      "&host=" + encodeURIComponent(hostKey());
    if (hostVersion) path += "&hostVersion=" + encodeURIComponent(hostVersion);
    if (APP_VERSION) path += "&appVersion=" + encodeURIComponent(APP_VERSION);
    var document = await request("GET", path, undefined, state.accessToken);
    return {
      releases: Array.isArray(document.releases) ? document.releases : [],
      hostVersion: hostVersion || null
    };
  }

  // C3-A2：反馈只发文本。幂等键按内容派生，用户重复点提交不会写两条。
  // host 用服务端 feedback 枚举（cdr/ps/ai），与设备注册的 photoshop/illustrator 不同。
  async function feedback(category, message) {
    var state = session();
    requireSession(state);
    await ensureAccessToken(state);
    var text = String(message || "").trim();
    if (text.length < 10) throw cloudError("INVALID_ARGUMENT", "反馈内容至少 10 个字。");
    var host = hostKey() === "illustrator" ? "ai" : "ps";
    var idempotencyKey = "cep-fb-" + (await sha256Hex(String(category) + "|" + text));
    return request(
      "POST",
      "/feedback",
      {
        category: String(category),
        message: text,
        host: host,
        appVersion: APP_VERSION,
        hostVersion: String(window.__dsHostVersion || "") || undefined
      },
      state.accessToken,
      idempotencyKey
    );
  }

  async function logout() {
    var state = session();
    if (state.accessToken) {
      try {
        await request("POST", "/auth/logout", {}, state.accessToken);
      } catch (error) {
        // 服务端不可达也要清本地会话，避免留下可复用的令牌。
      }
    }
    clearSession();
  }

  function view() {
    var state = session();
    var active = Boolean(state.licenseToken) && Array.isArray(state.entitlements) && state.entitlements.length > 0;
    return {
      loggedIn: Boolean(state.accessToken),
      email: state.email || null,
      deviceRegistered: Boolean(state.deviceId),
      deviceId: state.deviceId || null,
      licenseId: state.licenseId || null,
      licenseActive: active,
      revocationEpoch: Number(state.revocationEpoch || 0),
      entitlements: active ? state.entitlements : [],
      lastError: state.lastError || null,
      onlineVerifiedAt: state.onlineVerifiedAt || null
    };
  }

  /*
   * PoC 自动化登录：面板启动时若本机存在开发会话文件，则自动完成登录。
   * 为什么需要：这台机器的 CEP 面板鼠标/键盘输入通道不可用，验收只能靠自动流程；
   * 文件放在 AppData（不进仓库、不打进安装包），正式环境不会有它，因此不会误触发。
   */
  var DEV_SESSION_FILE = "dev-session.json";

  function readLocalText(name) {
    return new Promise(function (resolve) {
      if (!window.__adobe_cep__ || !window.CSInterface) {
        resolve("");
        return;
      }
      try {
        var bridge = new window.CSInterface();
        bridge.evalScript("DS_READ_TEXT(" + JSON.stringify(name) + ")", function (result) {
          if (!result || result === "EvalScript error.") {
            resolve("");
            return;
          }
          resolve(String(result));
        });
      } catch (error) {
        resolve("");
      }
    });
  }

  async function devBootstrap() {
    var raw = await readLocalText(DEV_SESSION_FILE);
    if (!raw) return null;
    var credentials = JSON.parse(raw);
    if (!credentials || !credentials.email || !credentials.password) return null;
    // 已经登录过就直接复用会话，否则用本地凭据重新登录（CEP 重启后 token 可能还在）。
    var state = session().accessToken ? view() : await login(credentials.email, credentials.password);
    // PoC 自动化：本地会话文件里若带激活码，且当前还没拿到许可证令牌，就顺带完成设备注册与激活，
    // 这样整条“登录→注册→激活→门禁→读快照”链路无需人工点按钮即可验收。
    // 判断条件用“有没有许可证令牌”而不是“有没有设备号”：
    // 设备注册成功、激活却被拒（例如设备数上限）时，会话里已经有 deviceId 但没有 licenseToken，
    // 这种半成品状态必须允许再用激活码补一次；只有真正激活过的会话才不再重试，避免反复撞已消耗的码。
    if (credentials.activationCode && !session().licenseToken) {
      state = await activate(String(credentials.activationCode));
    }
    return state;
  }

  window.DesignStudioCloud = {
    login: login,
    activate: activate,
    status: status,
    ensureAccess: ensureAccess,
    devBootstrap: devBootstrap,
    announcements: announcements,
    releases: releases,
    feedback: feedback,
    logout: logout,
    view: view,
    hasEntitlement: hasEntitlement,
    PRODUCT_ID: PRODUCT_ID,
    BASE_URL: BASE_URL
  };
})();
