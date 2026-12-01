using System.Collections.Generic;

namespace Moyu.Cdr.Cloud
{
    // The surface the Bridge router is allowed to use. Keeping it an interface
    // lets regression harnesses inject controlled license states (missing
    // entitlements, revoked licenses) without a live Cloud API.
    public interface ICloudAccessGate
    {
        string BaseUrl { get; }
        string ProductId { get; }
        CloudSessionState State { get; }
        CloudAuthResult Login(string email, string password);

        // 注册与登录返回同一套凭证结构，成功后调用方可以直接当作已登录使用。
        CloudAuthResult Register(string email, string password, string displayName);

        // 找回密码分两步：先申请（服务端发信），再凭邮件里的令牌换新密码。
        void RequestPasswordReset(string email);

        void ConfirmPasswordReset(string token, string newPassword);

        CloudDeviceInfo EnsureDevice();
        CloudLicenseInfo EnsureAccountAccess();
        CloudLicenseInfo ActivateWithCode(string activationCode);
        CloudLicenseStatus EnsureOnlineAccess(string entitlementKey);
        CloudStatusView GetStatus();
        IList<CloudModuleInfo> ListModules();
        IList<CloudPlanInfo> ListPlans();
        CloudOrderInfo CreateOrder(string planId);
        IList<CloudSyncRecord> PullSync(string namespaceName);
        CloudSyncPushResult PushSync(string namespaceName, IList<CloudSyncRecord> records);
        IList<CloudReleaseItem> ListReleases(string hostVersion);
        IList<CloudAnnouncementItem> ListAnnouncements();
        CloudFeedbackResult SubmitFeedback(
            string category, string message, string hostVersion, string idempotencyKey);
        void Logout();
    }
}
