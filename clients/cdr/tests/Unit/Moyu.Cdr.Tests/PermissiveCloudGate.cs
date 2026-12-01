using System;
using System.Collections.Generic;
using Moyu.Cdr.Cloud;

namespace Moyu.Cdr.Tests
{
    // 测试专用通行门：模拟“已登录、设备已注册、授权有效且持有宿主绑定权益”。
    // 生产路径绝不使用它；生产仍走 CloudRuntime + 真实 CloudLicenseService。
    internal sealed class PermissiveCloudGate : ICloudAccessGate
    {
        public PermissiveCloudGate(params string[] entitlementKeys)
        {
            var keys = entitlementKeys == null || entitlementKeys.Length == 0
                ? new[]
                {
                    "core.app", "host.bridge", "host.cdr",
                    "module.layout.basic", "module.text.convert", "module.export.batch",
                    "module.layout.batch", "module.banner.batch", "module.font.assistant",
                    "module.ai.translate"
                }
                : entitlementKeys;
            State = new CloudSessionState
            {
                UserId = "test-user",
                Email = "test@example.com",
                DeviceId = "test-device",
                LicenseId = "test-license",
                LicenseToken = "test-token",
                Entitlements = BuildEntitlements(keys)
            };
        }

        public string BaseUrl { get; set; } = Moyu.Cdr.Cloud.Modules.CloudEndpointConfig.DefaultBaseUrl;
        public string ProductId { get; set; } = Moyu.Cdr.Cloud.Modules.CloudEndpointConfig.DefaultProductId;
        public CloudSessionState State { get; private set; }

        public CloudAuthResult Login(string email, string password)
        {
            return new CloudAuthResult
            {
                UserId = State.UserId,
                Email = email,
                DisplayName = "测试账号"
            };
        }

        public CloudAuthResult Register(string email, string password, string displayName)
        {
            return new CloudAuthResult
            {
                UserId = State.UserId,
                Email = email,
                DisplayName = displayName
            };
        }

        public void RequestPasswordReset(string email)
        {
        }

        public void ConfirmPasswordReset(string token, string newPassword)
        {
        }

        public CloudDeviceInfo EnsureDevice()
        {
            return new CloudDeviceInfo
            {
                DeviceId = State.DeviceId,
                DeviceName = "test-device",
                Status = "active"
            };
        }

        public CloudLicenseInfo ActivateWithCode(string activationCode)
        {
            return new CloudLicenseInfo
            {
                LicenseId = State.LicenseId,
                Status = "active",
                LicenseToken = State.LicenseToken,
                Entitlements = State.Entitlements
            };
        }

        public CloudLicenseInfo EnsureAccountAccess()
        {
            return ActivateWithCode(string.Empty);
        }

        public CloudLicenseStatus EnsureOnlineAccess(string entitlementKey)
        {
            return new CloudLicenseStatus
            {
                LicenseId = State.LicenseId,
                ProductId = "prod_moyu",
                DeviceId = State.DeviceId,
                Status = "active",
                Entitlements = State.Entitlements
            };
        }

        public CloudStatusView GetStatus()
        {
            return new CloudStatusView
            {
                LoggedIn = true,
                DeviceRegistered = true,
                LicenseActive = true,
                Email = State.Email,
                DeviceId = State.DeviceId,
                LicenseId = State.LicenseId,
                Entitlements = State.Entitlements
            };
        }

        public IList<CloudReleaseItem> ListReleases(string hostVersion)
        {
            return new List<CloudReleaseItem>();
        }

        public IList<CloudModuleInfo> ListModules()
        {
            return new List<CloudModuleInfo>();
        }

        public IList<CloudPlanInfo> ListPlans()
        {
            return new List<CloudPlanInfo>();
        }

        public CloudOrderInfo CreateOrder(string planId)
        {
            return new CloudOrderInfo { OrderId = "test-order", PlanId = planId, Status = "pending" };
        }

        public IList<CloudSyncRecord> PullSync(string namespaceName)
        {
            return new List<CloudSyncRecord>();
        }

        public CloudSyncPushResult PushSync(string namespaceName, IList<CloudSyncRecord> records)
        {
            return new CloudSyncPushResult
            {
                Applied = new List<CloudSyncApplied>(),
                Conflicts = new List<CloudSyncConflict>()
            };
        }

        public IList<CloudAnnouncementItem> ListAnnouncements()
        {
            return new List<CloudAnnouncementItem>();
        }

        public CloudFeedbackResult SubmitFeedback(
            string category, string message, string hostVersion, string idempotencyKey)
        {
            return new CloudFeedbackResult { FeedbackId = "test-feedback" };
        }

        public void Logout()
        {
            State = new CloudSessionState();
        }

        private static IList<CloudEntitlement> BuildEntitlements(string[] keys)
        {
            var result = new List<CloudEntitlement>();
            foreach (var key in keys)
            {
                result.Add(new CloudEntitlement { Key = key, Value = true });
            }
            return result;
        }
    }
}
