using System;
using System.Collections.Generic;
using DesignStudio.Cdr2024.Cloud;

namespace DesignStudio.BridgeTestStub
{
    // Regression-only cloud gate. The managed-load harness injects it into
    // BridgeRouter to drive entitlement states without a live Cloud API.
    // Never shipped in the portable package.
    public sealed class StubCloudGate : ICloudAccessGate
    {
        public List<CloudEntitlement> Entitlements = new List<CloudEntitlement>();
        public string FailCode = null;

        public CloudSessionState State
        {
            get { return null; }
        }

        public CloudAuthResult Login(string email, string password)
        {
            throw new NotSupportedException();
        }

        public CloudDeviceInfo EnsureDevice()
        {
            throw new NotSupportedException();
        }

        public CloudLicenseInfo ActivateWithCode(string activationCode)
        {
            throw new NotSupportedException();
        }

        public CloudLicenseStatus EnsureOnlineAccess(string entitlementKey)
        {
            if (FailCode != null)
            {
                throw new CloudApiException(FailCode, "stub denial", 0, null);
            }
            return new CloudLicenseStatus
            {
                Status = "active",
                RevocationEpoch = 1,
                Entitlements = Entitlements
            };
        }

        public CloudStatusView GetStatus()
        {
            return new CloudStatusView();
        }

        // 回归桩只覆盖授权门禁；运营数据命令在桩里明确不可用，避免误以为已测。
        public IList<CloudReleaseItem> ListReleases(string hostVersion)
        {
            throw new NotSupportedException();
        }

        public IList<CloudAnnouncementItem> ListAnnouncements()
        {
            throw new NotSupportedException();
        }

        public CloudFeedbackResult SubmitFeedback(
            string category, string message, string hostVersion, string idempotencyKey)
        {
            throw new NotSupportedException();
        }

        public void Logout()
        {
        }
    }
}
