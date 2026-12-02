using System.Collections.Generic;

namespace DesignStudio.Cdr2024.Cloud
{
    // The surface the Bridge router is allowed to use. Keeping it an interface
    // lets regression harnesses inject controlled license states (missing
    // entitlements, revoked licenses) without a live Cloud API.
    public interface ICloudAccessGate
    {
        CloudSessionState State { get; }
        CloudAuthResult Login(string email, string password);
        CloudDeviceInfo EnsureDevice();
        CloudLicenseInfo ActivateWithCode(string activationCode);
        CloudLicenseStatus EnsureOnlineAccess(string entitlementKey);
        CloudStatusView GetStatus();
        IList<CloudReleaseItem> ListReleases(string hostVersion);
        IList<CloudAnnouncementItem> ListAnnouncements();
        CloudFeedbackResult SubmitFeedback(
            string category, string message, string hostVersion, string idempotencyKey);
        void Logout();
    }
}
