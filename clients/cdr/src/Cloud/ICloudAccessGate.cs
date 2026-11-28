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
