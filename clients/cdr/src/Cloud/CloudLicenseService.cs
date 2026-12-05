using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Moyu.Cdr.Licensing;
using Moyu.Cdr.Cloud.Logging;

namespace Moyu.Cdr.Cloud
{
    // Owns the local Cloud session and the device/license lifecycle. The
    // service is online-only: it never issues, stores or evaluates an
    // OfflineGrant, and every entitlement decision requires a fresh status
    // response from the Cloud API.
    public sealed class CloudLicenseService : ICloudAccessGate
    {
        public const string DefaultProductId = "prod_moyu";

        private readonly CloudApiClient _api;
        private readonly CloudSessionStore _sessionStore;
        private readonly DeviceKeyStore _deviceKeys;
        private readonly LicenseTokenVerifier _tokenVerifier;
        private readonly string _productId;
        private readonly string _appVersion;
        private readonly string _deviceName;
        private CloudSessionState _state;
        private DateTime? _onlineVerifiedAt;
        // 续期单飞锁：面板轮询、工具执行、状态刷新是不同线程，同时发现 access 过期
        // 就会一起拿同一个 refreshToken 去续期；服务端会按“令牌复用”撤销整个会话，
        // 用户看到的就是“明明登录了却一直离线”。这里保证同一时刻只有一个续期在跑。
        private readonly object _refreshLock = new object();
        // 跨进程续期互斥用的命名互斥量：同一台机器上多个 CorelDRAW 实例共享 session.dat。
        private const string CrossProcessRefreshMutex = @"Local\Moyu.Cdr.CloudSessionRefresh";
        private const int RefreshMutexTimeoutMilliseconds = 20000;
        // 0=还没探测过服务端时间 1=已探测（成功或失败都算，避免每次调用都打网络）
        private int _clockProbeState;

        public CloudLicenseService(
            string baseUrl,
            string productId,
            string appVersion,
            DeviceKeyStore deviceKeys = null,
            CloudSessionStore sessionStore = null,
            string deviceName = null,
            LicenseTokenVerifier tokenVerifier = null)
        {
            if (string.IsNullOrEmpty(productId)) throw new ArgumentException("productId is required", "productId");
            _api = new CloudApiClient(baseUrl);
            _productId = productId;
            _appVersion = string.IsNullOrEmpty(appVersion) ? "0.1.0" : appVersion;
            _deviceName = string.IsNullOrEmpty(deviceName)
                ? (Environment.MachineName + " / CorelDRAW")
                : deviceName;
            _deviceKeys = deviceKeys ?? new DeviceKeyStore();
            _sessionStore = sessionStore ?? new CloudSessionStore();
            // Trust keys come only from the read-only file deployed with the
            // assembly (or an explicit injection for probes); never from UI.
            _tokenVerifier = tokenVerifier ?? LicenseTokenVerifier.TryLoadDefault();
            _state = _sessionStore.Load();
            ClearLegacyOfflineData();
        }

        public string BaseUrl
        {
            get { return _api.BaseUrl; }
        }

        public string ProductId
        {
            get { return _productId; }
        }

        public CloudSessionState State
        {
            get { return _state; }
        }

        public bool HasSession
        {
            get { return _state != null && _state.HasAccessToken; }
        }

        public CloudAuthResult Login(string email, string password)
        {
            EnsureTrustedClock();
            var auth = _api.Login(email, password);
            ApplyAuthResult(auth);
            return auth;
        }

        public CloudAuthResult Register(string email, string password, string displayName)
        {
            EnsureTrustedClock();
            // 注册接口直接返回凭证，注册成功即等于登录成功，用户不必再输一遍密码。
            var auth = _api.Register(email, password, displayName);
            ApplyAuthResult(auth);
            return auth;
        }

        public void RequestPasswordReset(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                throw new ArgumentException("email is required", "email");
            }
            _api.RequestPasswordReset(email.Trim());
        }

        public void ConfirmPasswordReset(string token, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("token is required", "token");
            }
            if (string.IsNullOrWhiteSpace(newPassword))
            {
                throw new ArgumentException("newPassword is required", "newPassword");
            }
            _api.ConfirmPasswordReset(token.Trim(), newPassword);
        }

        // 登录与注册共用的会话写入：设备身份只在同一用户时继承。
        // 换账号时保留旧设备 ID 会让服务端的设备计数记错人，所以这里必须清空。
        private void ApplyAuthResult(CloudAuthResult auth)
        {
            var previous = _state;
            _state = new CloudSessionState
            {
                ServerUrl = _api.BaseUrl,
                UserId = auth.UserId,
                Email = auth.Email,
                DisplayName = auth.DisplayName,
                AccessToken = auth.AccessToken,
                RefreshToken = auth.RefreshToken,
                AccessExpiresAt = TrustedClock.UtcNow.AddSeconds(auth.ExpiresIn),
                RefreshExpiresAt = TrustedClock.UtcNow.AddSeconds(auth.RefreshExpiresIn),
                DeviceId = previous != null && string.Equals(previous.UserId, auth.UserId, StringComparison.Ordinal)
                    ? previous.DeviceId
                    : null,
                DeviceName = previous != null && string.Equals(previous.UserId, auth.UserId, StringComparison.Ordinal)
                    ? previous.DeviceName
                    : null,
                Entitlements = new List<CloudEntitlement>(),
                Modules = new List<CloudModuleInfo>(),
                UpdatedAt = TrustedClock.UtcNow
            };
            _onlineVerifiedAt = null;
            _sessionStore.Save(_state);
        }

        public CloudDeviceInfo EnsureDevice()
        {
            RequireSession();
            EnsureFreshAccessToken();
            var installId = BuildInstallId();
            var device = _api.RegisterDevice(
                _state.AccessToken,
                installId,
                _deviceName,
                _appVersion,
                _deviceKeys.PublicKeyBase64());
            _state.DeviceId = device.DeviceId;
            _state.DeviceName = device.DeviceName;
            _state.LastError = null;
            _sessionStore.Save(_state);
            return device;
        }

        public CloudLicenseInfo ActivateWithCode(string activationCode)
        {
            if (string.IsNullOrWhiteSpace(activationCode))
            {
                throw new ArgumentException("activationCode is required", "activationCode");
            }
            RequireSession();
            EnsureFreshAccessToken();
            EnsureDeviceRegistered();
            var challenge = _api.Challenge(_state.AccessToken, _state.DeviceId, "license.activate");
            var canonical = string.Join(
                "\n",
                "MOYU-DEVICE-PROOF-V1",
                "license.activate",
                challenge.ChallengeId,
                challenge.Nonce,
                _state.DeviceId,
                _productId,
                Sha256Hex(activationCode));
            var signature = _deviceKeys.SignCanonical(canonical);
            var license = _api.Activate(
                _state.AccessToken,
                _productId,
                _state.DeviceId,
                challenge.ChallengeId,
                signature,
                "activationCode",
                activationCode);
            ApplyLicense(license);
            return license;
        }

        // 登录即用：不再要求用户输激活码，只做一次设备证明，由服务端按账号
        // 建立/复用 License，并把免费模块、套餐和单独授予合成 Token 快照。
        public CloudLicenseInfo EnsureAccountAccess()
        {
            RequireSession();
            EnsureFreshAccessToken();
            EnsureDeviceRegistered();
            var challenge = _api.Challenge(_state.AccessToken, _state.DeviceId, "license.ensure");
            var canonical = string.Join(
                "\n",
                "MOYU-DEVICE-PROOF-V1",
                "license.ensure",
                challenge.ChallengeId,
                challenge.Nonce,
                _state.DeviceId,
                _productId);
            var signature = _deviceKeys.SignCanonical(canonical);
            var license = _api.Ensure(
                _state.AccessToken,
                _productId,
                _state.DeviceId,
                challenge.ChallengeId,
                signature);
            ApplyLicense(license);
            return license;
        }

        public CloudLicenseInfo RefreshLicense()
        {
            RequireLicense();
            EnsureFreshAccessToken();
            var challenge = _api.Challenge(_state.AccessToken, _state.DeviceId, "license.refresh");
            var jti = ReadJwtJti(_state.LicenseToken);
            if (string.IsNullOrEmpty(jti))
            {
                throw new CloudApiException("INVALID_LICENSE_TOKEN", "LicenseToken has no jti claim", 0, null);
            }
            var canonical = string.Join(
                "\n",
                "MOYU-DEVICE-PROOF-V1",
                "license.refresh",
                challenge.ChallengeId,
                challenge.Nonce,
                _state.DeviceId,
                _productId,
                jti);
            var signature = _deviceKeys.SignCanonical(canonical);
            var license = _api.RefreshLicense(
                _state.AccessToken,
                _productId,
                _state.DeviceId,
                challenge.ChallengeId,
                signature,
                _state.LicenseToken);
            ApplyLicense(license);
            return license;
        }

        public CloudLicenseStatus SyncStatus()
        {
            RequireSession();
            if (!_state.HasDevice)
            {
                throw new CloudApiException("DEVICE_NOT_REGISTERED", "Register a device before syncing", 0, null);
            }
            EnsureTrustedClock();
            EnsureFreshAccessToken();
            var status = _api.Status(_state.AccessToken, _productId, _state.DeviceId);
            if (status != null)
            {
                _state.LicenseId = status.LicenseId;
                _state.RevocationEpoch = status.RevocationEpoch;
                _state.Entitlements = status.Entitlements ?? new List<CloudEntitlement>();
                _state.Modules = status.Modules ?? new List<CloudModuleInfo>();
                _state.LastSyncAt = TrustedClock.UtcNow;
                _state.LastError = null;
                _onlineVerifiedAt = TrustedClock.UtcNow;
                if (!string.Equals(status.Status, "active", StringComparison.Ordinal))
                {
                    _state.Entitlements = new List<CloudEntitlement>();
                    _state.Modules = new List<CloudModuleInfo>();
                    ClearLegacyOfflineData();
                }
                _sessionStore.Save(_state);
            }
            return status;
        }

        // Every privileged command must pass through this method. A missing
        // network, expired session, revoked license or absent entitlement is
        // a hard denial; cached entitlement state is never a fallback.
        public CloudLicenseStatus EnsureOnlineAccess(string entitlementKey)
        {
            // 没有 session.dat 或文件损坏时 _state 为 null：这里必须先给出稳定的未登录错误，
            // 不能继续解引用。UNAUTHORIZED 会被 Bridge 映射成 ONLINE_REQUIRED，前端已有登录引导。
            if (_state == null)
            {
                throw new CloudApiException("UNAUTHORIZED", "Cloud login is required", 401, null);
            }

            // 没有 License 时先静默开户；只有设备证明失败或账号被撤销才真正拒绝。
            if (!_state.HasLicense)
            {
                // 为什么单独兜住这一段：开户（/licenses/ensure）在邮箱未验证时会直接返回
                // EMAIL_NOT_VERIFIED 并抛错。以前这行在下面的 try 之外，错误码既没写进
                // LastError 也没有清理会话，面板只能永远显示“正在同步账号权益”，
                // 用户反复点刷新也等不到任何原因。现在把失败码落盘，面板刷新一次就能看到可执行提示。
                try
                {
                    EnsureAccountAccess();
                }
                catch (CloudApiException bootstrapError)
                {
                    var bootstrapCode = string.IsNullOrEmpty(bootstrapError.Code)
                        ? "CLOUD_UNAVAILABLE"
                        : bootstrapError.Code;
                    if (IsSessionInvalidCode(bootstrapCode))
                    {
                        // 会话已失效：留着本地 token 只会让每次操作都失败，直接清掉回登录态。
                        _state = null;
                        _onlineVerifiedAt = null;
                        _sessionStore.Clear();
                        ClearLegacyOfflineData();
                    }
                    else
                    {
                        _state.LastError = bootstrapCode;
                        _sessionStore.Save(_state);
                    }
                    throw;
                }
            }
            CloudLicenseStatus status;
            try
            {
                status = SyncStatus();
            }
            catch (CloudApiException error)
            {
                _state.Entitlements = new List<CloudEntitlement>();
                _state.Modules = new List<CloudModuleInfo>();
                _onlineVerifiedAt = null;
                // 为什么不再统一改写成 CLOUD_UNAVAILABLE：SvcStatus 抛出的
                // UNAUTHORIZED / TOKEN_REVOKED / SESSION_EXPIRED 都是“登录态失效”，
                // 以前一律覆盖成 CLOUD_UNAVAILABLE，界面就会提示“请检查网络/离线”，
                // 用户明明登录着却被告知断网，只能反复怀疑服务没起来。
                // 现在原样透传服务端错误码，由上层按码给出“请重新登录”等准确文案；
                // 只有真正没拿到错误码时才退回 CLOUD_UNAVAILABLE（网络不可达）。
                var failureCode = string.IsNullOrEmpty(error.Code) ? "CLOUD_UNAVAILABLE" : error.Code;

                // 会话已被服务端撤销/判定重放时，本地留着这些 token 只会让每次操作都失败，
                // 面板会永远卡在“已登录 · 正在同步”。这类错误直接把本地会话清掉，
                // 让界面回到登录表单，用户重新登录一次就能立刻恢复。
                if (IsSessionInvalidCode(failureCode))
                {
                    _state = null;
                    _onlineVerifiedAt = null;
                    _sessionStore.Clear();
                    ClearLegacyOfflineData();
                    throw new CloudApiException(
                        failureCode,
                        error.Message,
                        error.StatusCode,
                        error.CorrelationId);
                }

                _state.LastError = failureCode;
                _sessionStore.Save(_state);
                throw new CloudApiException(
                    failureCode,
                    error.Message,
                    error.StatusCode,
                    error.CorrelationId);
            }
            if (status == null || !string.Equals(status.Status, "active", StringComparison.Ordinal))
            {
                _state.Entitlements = new List<CloudEntitlement>();
                _state.Modules = new List<CloudModuleInfo>();
                _sessionStore.Save(_state);
                throw new CloudApiException(
                    "LICENSE_INACTIVE",
                    "License is not active; online activation is required",
                    0,
                    status == null ? null : status.CorrelationId);
            }
            try
            {
                VerifyLicenseToken(status.RevocationEpoch);
            }
            catch (CloudApiException verifyError)
            {
                if (!string.Equals(verifyError.Code, "LICENSE_TOKEN_INVALID", StringComparison.Ordinal))
                {
                    throw;
                }
                // LicenseToken 到期（TTL 到点）时自动续签一次再重试校验。
                // 为什么放在这里：到期是正常现象，靠人工重新激活才能继续用会让人误判成“插件坏了”；
                // 续签仍然必须在线、仍然校验服务端签名与撤销 epoch，安全语义不变。
                CloudLog.Info("cloud.license", "LicenseToken expired; refreshing once before retry.");
                RefreshLicense();
                VerifyLicenseToken(status.RevocationEpoch);
            }
            if (!string.IsNullOrEmpty(entitlementKey) && !HasEntitlement(status, entitlementKey))
            {
                throw new CloudApiException(
                    "ENTITLEMENT_REQUIRED",
                    "Entitlement is not granted: " + entitlementKey,
                    0,
                    status.CorrelationId);
            }
            return status;
        }

        // C3-A2：发布/公告/反馈都要求已登录会话；access token 过期时先续签一次，
        // 避免面板在长时间挂着后第一次点公告就报 401。
        public IList<CloudReleaseItem> ListReleases(string hostVersion)
        {
            RequireSession();
            EnsureFreshAccessToken();
            return _api.ListReleases(_state.AccessToken, _productId, hostVersion);
        }

        public IList<CloudAnnouncementItem> ListAnnouncements()
        {
            RequireSession();
            EnsureFreshAccessToken();
            return _api.ListAnnouncements(_state.AccessToken, _productId);
        }

        public IList<CloudModuleInfo> ListModules()
        {
            RequireSession();
            EnsureFreshAccessToken();
            if (!_state.HasLicense)
            {
                EnsureAccountAccess();
            }
            var catalog = _api.ListModules(_state.AccessToken, _productId, "cdr");
            _state.Modules = catalog.Modules ?? new List<CloudModuleInfo>();
            _state.Entitlements = catalog.Entitlements ?? _state.Entitlements;
            _sessionStore.Save(_state);
            return _state.Modules;
        }

        public IList<CloudPlanInfo> ListPlans()
        {
            RequireSession();
            EnsureFreshAccessToken();
            return _api.ListPlans(_state.AccessToken);
        }

        public CloudOrderInfo CreateOrder(string planId)
        {
            if (string.IsNullOrWhiteSpace(planId))
            {
                throw new ArgumentException("planId is required", "planId");
            }
            RequireSession();
            EnsureFreshAccessToken();
            return _api.CreateOrder(_state.AccessToken, planId);
        }

        public IList<CloudSyncRecord> PullSync(string namespaceName)
        {
            if (string.IsNullOrWhiteSpace(namespaceName))
            {
                throw new ArgumentException("namespace is required", "namespaceName");
            }
            RequireSession();
            EnsureFreshAccessToken();
            return _api.PullSync(_state.AccessToken, namespaceName);
        }

        public CloudSyncPushResult PushSync(string namespaceName, IList<CloudSyncRecord> records)
        {
            if (string.IsNullOrWhiteSpace(namespaceName))
            {
                throw new ArgumentException("namespace is required", "namespaceName");
            }
            if (records == null || records.Count == 0)
            {
                throw new ArgumentException("records are required", "records");
            }
            RequireSession();
            EnsureFreshAccessToken();
            return _api.PushSync(_state.AccessToken, namespaceName, records);
        }

        public CloudFeedbackResult SubmitFeedback(
            string category, string message, string hostVersion, string idempotencyKey)
        {
            RequireSession();
            EnsureFreshAccessToken();
            return _api.SubmitFeedback(
                _state.AccessToken, category, message, _appVersion, hostVersion, idempotencyKey);
        }

        public CloudStatusView GetStatus()
        {
            var active = _state != null && _state.HasLicense && _state.Entitlements != null &&
                         _state.Entitlements.Count > 0 && _onlineVerifiedAt.HasValue;
            return new CloudStatusView
            {
                LoggedIn = _state != null && _state.HasAccessToken,
                DeviceRegistered = _state != null && _state.HasDevice,
                LicenseActive = active,
                Email = _state == null ? null : _state.Email,
                DeviceId = _state == null ? null : _state.DeviceId,
                LicenseId = _state == null ? null : _state.LicenseId,
                LicenseExpiresAt = _state == null ? null : _state.LicenseExpiresAt,
                RevocationEpoch = _state == null ? 0 : _state.RevocationEpoch,
                Entitlements = active ? _state.Entitlements : new List<CloudEntitlement>(),
                Modules = active ? _state.Modules : new List<CloudModuleInfo>(),
                LastError = _state == null ? null : _state.LastError,
                LastSyncAt = _onlineVerifiedAt,
                OnlineVerifiedAt = _onlineVerifiedAt
            };
        }

        public void Logout()
        {
            if (_state != null && _state.HasAccessToken)
            {
                try
                {
                    _api.Logout(_state.AccessToken);
                }
                catch (CloudApiException)
                {
                    // Local logout must still clear credentials if the server is unreachable.
                }
            }
            _state = null;
            _onlineVerifiedAt = null;
            _sessionStore.Clear();
            ClearLegacyOfflineData();
        }

        public void ClearLocalSession()
        {
            _state = null;
            _onlineVerifiedAt = null;
            _sessionStore.Clear();
            ClearLegacyOfflineData();
        }

        // 这些错误码代表“这次登录已经彻底不可用”，留着本地 token 只会反复失败。
        private static bool IsSessionInvalidCode(string code)
        {
            switch ((code ?? string.Empty).ToUpperInvariant())
            {
                case "UNAUTHORIZED":
                case "TOKEN_EXPIRED":
                case "TOKEN_REVOKED":
                case "SESSION_REUSE_DETECTED":
                case "CREDENTIAL_REPLAY_REJECTED":
                    return true;
                default:
                    return false;
            }
        }

        private static bool HasEntitlement(CloudLicenseStatus status, string entitlementKey)
        {
            if (status.Entitlements == null) return false;
            foreach (var entitlement in status.Entitlements)
            {
                if (string.Equals(entitlement.Key, entitlementKey, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private void RequireSession()
        {
            if (_state == null || !_state.HasAccessToken)
            {
                throw new CloudApiException("UNAUTHORIZED", "Cloud login is required", 401, null);
            }
        }

        private void RequireLicense()
        {
            RequireSession();
            if (!_state.HasLicense)
            {
                throw new CloudApiException("LICENSE_NOT_FOUND", "Activate a license first", 0, null);
            }
        }

        private void EnsureDeviceRegistered()
        {
            if (!_state.HasDevice)
            {
                EnsureDevice();
            }
        }

        private void EnsureFreshAccessToken()
        {
            if (!_state.HasAccessToken) throw new CloudApiException("UNAUTHORIZED", "Cloud login is required", 401, null);
            EnsureTrustedClock();
            if (IsAccessTokenFresh())
            {
                return;
            }

            // 跨进程互斥：两个 CorelDRAW 实例共用同一份 session.dat，
            // 进程内的 _refreshLock 管不住别的进程；两边同时拿同一个 refreshToken 换票，
            // 服务端会判定“票据被盗用”并撤销整个会话，表现就是重启一次就得重新登录一次。
            var mutex = new Mutex(false, CrossProcessRefreshMutex);
            var acquired = false;
            try
            {
                try
                {
                    acquired = mutex.WaitOne(RefreshMutexTimeoutMilliseconds);
                }
                catch (AbandonedMutexException)
                {
                    // 另一个进程在持锁时崩溃，互斥量被放弃，这里直接接管继续续期。
                    acquired = true;
                }

                if (!acquired)
                {
                    throw new CloudApiException(
                        "CLOUD_UNAVAILABLE",
                        "Another CorelDRAW instance is refreshing the cloud session",
                        0,
                        null);
                }

                // 拿到锁后必须重新判断一次：等锁期间可能已经有别的线程/进程续期成功，
                // 直接返回即可，否则会拿已轮换掉的旧 refreshToken 再发一次请求。
                lock (_refreshLock)
                {
                    if (IsAccessTokenFresh())
                    {
                        return;
                    }

                    // 磁盘才是多实例共享的真相：别的实例可能刚换过票，
                    // 采用它的新票就不用再请求一次，避免第二次撞车。
                    AdoptNewerSessionFromDisk();
                    if (IsAccessTokenFresh())
                    {
                        return;
                    }

                    if (string.IsNullOrEmpty(_state.RefreshToken))
                    {
                        throw new CloudApiException("UNAUTHORIZED", "Cloud session expired; sign in again", 401, null);
                    }
                    var auth = _api.RefreshAccess(_state.RefreshToken);
                    _state.AccessToken = auth.AccessToken;
                    _state.RefreshToken = auth.RefreshToken;
                    _state.AccessExpiresAt = TrustedClock.UtcNow.AddSeconds(auth.ExpiresIn);
                    _state.RefreshExpiresAt = TrustedClock.UtcNow.AddSeconds(auth.RefreshExpiresIn);
                    _sessionStore.Save(_state);
                }
            }
            finally
            {
                if (acquired)
                {
                    mutex.ReleaseMutex();
                }
                mutex.Dispose();
            }
        }

        private bool IsAccessTokenFresh()
        {
            return _state != null &&
                   _state.AccessExpiresAt.HasValue &&
                   _state.AccessExpiresAt.Value > TrustedClock.UtcNow.AddSeconds(60);
        }

        // 授权判断全依赖“现在”，而进程的系统时间可能被 RunAsDate 之类的时间
        // 包装工具改到过去。这里在首次进入授权链路时向服务端要一次真实时间
        // （/health 的 Date 头，无需凭证），之后由单调钟推进。
        // 探不到也不阻断：后续任意 API 响应都会顺带校准，只有真正离线才会失败。
        private void EnsureTrustedClock()
        {
            if (TrustedClock.IsServerSynchronized) return;
            if (Interlocked.CompareExchange(ref _clockProbeState, 1, 0) != 0) return;
            try
            {
                var serverTime = _api.ProbeServerTime();
                if (serverTime.HasValue)
                {
                    TrustedClock.Synchronize(serverTime.Value, "health");
                }
            }
            catch (Exception exception)
            {
                CloudLog.Info("cloud.clock", "Server time probe failed: " + exception.Message);
            }
        }

        // 用磁盘上更新的会话覆盖内存态；只接受 refreshToken 真的换了的那种更新。
        private void AdoptNewerSessionFromDisk()
        {
            try
            {
                var onDisk = _sessionStore.Load();
                if (onDisk == null || string.IsNullOrEmpty(onDisk.RefreshToken))
                {
                    return;
                }
                if (string.Equals(onDisk.RefreshToken, _state.RefreshToken, StringComparison.Ordinal))
                {
                    return;
                }
                _state = onDisk;
            }
            catch (Exception exception)
            {
                // 读不到就当没发生：继续用内存里的票去续期，不能因为磁盘异常卡死在这里。
                CloudLog.Info("cloud.session", "Failed to re-read session from disk: " + exception.Message);
            }
        }

        private void ApplyLicense(CloudLicenseInfo license)
        {
            if (license == null) throw new ArgumentNullException("license");
            _state.LicenseId = license.LicenseId;
            _state.LicenseToken = license.LicenseToken;
            _state.LicenseExpiresAt = null;
            _state.RevocationEpoch = license.RevocationEpoch;
            _state.Entitlements = license.Entitlements ?? new List<CloudEntitlement>();
            _state.Modules = license.Modules ?? new List<CloudModuleInfo>();
            VerifyLicenseToken(license.RevocationEpoch);
            _state.LastError = null;
            _state.LastSyncAt = TrustedClock.UtcNow;
            _onlineVerifiedAt = TrustedClock.UtcNow;
            _sessionStore.Save(_state);
        }

        // C3-B: the stored LicenseToken must verify against the read-only
        // deployed public keys and match the current online revocation epoch.
        // Any failure clears cached entitlements and propagates the error.
        private void VerifyLicenseToken(int revocationEpoch)
        {
            try
            {
                if (_tokenVerifier == null)
                {
                    throw new CloudApiException(
                        "LICENSE_TRUST_MISSING",
                        "No read-only license public keys are deployed with this build",
                        0,
                        null);
                }
                _tokenVerifier.Verify(_state.LicenseToken, _productId, _state.DeviceId, revocationEpoch);
            }
            catch (CloudApiException error)
            {
                _state.Entitlements = new List<CloudEntitlement>();
                _state.Modules = new List<CloudModuleInfo>();
                _onlineVerifiedAt = null;
                _state.LastError = error.Code;
                _sessionStore.Save(_state);
                throw;
            }
        }

        private static void ClearLegacyOfflineData()
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr",
                "Licensing",
                "offline-grant.dat");
            if (File.Exists(path))
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                    // Best effort: legacy data is never read as authorization.
                }
                catch (UnauthorizedAccessException)
                {
                    // Best effort: legacy data is never read as authorization.
                }
            }
        }

        private string BuildInstallId()
        {
            var fingerprint = _deviceKeys.Fingerprint();
            return "install_" + fingerprint.Substring(0, 24);
        }

        private static string Sha256Hex(string value)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        private static string ReadJwtJti(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var parts = token.Split('.');
            if (parts.Length != 3) return null;
            try
            {
                var payload = DecodeBase64Url(parts[1]);
                var document = CloudJson.ParseObject(Encoding.UTF8.GetString(payload));
                return CloudJson.GetString(document, "jti");
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[] DecodeBase64Url(string value)
        {
            var text = value.Replace('-', '+').Replace('_', '/');
            switch (text.Length % 4)
            {
                case 2:
                    text += "==";
                    break;
                case 3:
                    text += "=";
                    break;
            }
            return Convert.FromBase64String(text);
        }
    }
}
