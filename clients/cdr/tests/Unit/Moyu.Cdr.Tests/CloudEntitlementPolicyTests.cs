using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class CloudEntitlementPolicyTests
    {
        // 与 contracts/entitlement-policy.v1.json 的 moyu-cdr 段一一对应；
        // 新增工具时先改契约再重新生成 g.cs，否则这里的清单会先失败。
        private static readonly string[] GatedActions =
        {
            "detectConvertText",
            "convertText",
            "centerObjects",
            "cleanupRedundant",
            "normalizeSize",
            "batchExport",
            "batchExportReadDocumentInfo",
            "batchLayout",
            "batchLayoutBindSelection",
            "batchLayoutCaptureTemplate",
            "bannerBatchMake",
            "fontManagerReadDocumentFonts",
            "fontManagerReadAvailableFonts",
            "fontManagerReadSelectionText",
            "fontManagerApplyFont",
            "batchReplaceFontCreateDocumentList",
            "smartTranslateReadSelectionText",
            "smartTranslateCaptureSelectionImage",
            "smartTranslateRun",
            "smartTranslateApplyText",
            "smartTranslateInsertText",
        };

        [TestMethod]
        public void EveryGatedBusinessActionIsKnown()
        {
            foreach (var action in GatedActions)
            {
                Assert.IsTrue(EntitlementPolicy.IsKnownCommand(action), action);
            }
        }

        [TestMethod]
        public void FreeActionsStayOutsideThePolicy()
        {
            Assert.IsFalse(EntitlementPolicy.IsKnownCommand("echo"));
            Assert.IsFalse(EntitlementPolicy.IsKnownCommand("getState"));
            Assert.IsFalse(EntitlementPolicy.IsKnownCommand("cancelCurrentTask"));
            Assert.IsFalse(EntitlementPolicy.IsKnownCommand("detectToolRuntime"));
            Assert.IsFalse(EntitlementPolicy.IsKnownCommand("cloud.login"));
        }

        [TestMethod]
        public void MissingEntitlementsReportsHostBindingAndModuleWhenNothingGranted()
        {
            var missing = EntitlementPolicy.MissingEntitlements(new List<CloudEntitlement>(), "batchLayout");

            CollectionAssert.Contains(missing, "core.app");
            CollectionAssert.Contains(missing, "host.bridge");
            CollectionAssert.Contains(missing, "host.cdr");
            CollectionAssert.Contains(missing, "module.layout.batch");
            Assert.AreEqual(4, missing.Count);
        }

        [TestMethod]
        public void MissingEntitlementsIsEmptyWhenHostBindingAndModuleGranted()
        {
            var granted = new List<CloudEntitlement>
            {
                new CloudEntitlement { Key = "core.app", Value = true },
                new CloudEntitlement { Key = "host.bridge", Value = true },
                new CloudEntitlement { Key = "host.cdr", Value = true },
                new CloudEntitlement { Key = "module.text.convert", Value = true },
            };

            var missing = EntitlementPolicy.MissingEntitlements(granted, "convertText");

            Assert.AreEqual(0, missing.Count);
        }

        [TestMethod]
        public void HostBindingAloneDoesNotGrantPaidModule()
        {
            var granted = new List<CloudEntitlement>
            {
                new CloudEntitlement { Key = "core.app", Value = true },
                new CloudEntitlement { Key = "host.bridge", Value = true },
                new CloudEntitlement { Key = "host.cdr", Value = true },
            };

            var missing = EntitlementPolicy.MissingEntitlements(granted, "smartTranslateRun");

            CollectionAssert.AreEqual(new[] { "module.ai.translate" }, missing);
        }

        [TestMethod]
        public void UnknownActionIsDeniedWithPolicyMarker()
        {
            var missing = EntitlementPolicy.MissingEntitlements(new List<CloudEntitlement>(), "madeUpAction");

            Assert.AreEqual(1, missing.Count);
            Assert.AreEqual("COMMAND_NOT_ALLOWED:madeUpAction", missing[0]);
        }
    }
}
