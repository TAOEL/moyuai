using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class BannerBatchMakerUiContractTests
    {
        [TestMethod]
        public void NativeToolWindowManagerRegistersBannerBatchMakerPanel()
        {
            var manager = ReadSource("src", "Host", "NativePanels", "NativeToolWindowManager.cs");
            var launcher = ReadSource("src", "Host", "Addons", "AddonDockPanelHost.cs");

            StringAssert.Contains(manager, "public const string BannerBatchMaker = \"bannerBatchMaker\"");
            StringAssert.Contains(manager, "return new BannerBatchMakerPanel();");
            StringAssert.Contains(launcher, "new LauncherTool(NativeToolWindowManager.BannerBatchMaker, \"横幅批量制作器\", NativeToolWindowManager.BannerBatchMaker");
        }

        [TestMethod]
        public void BannerBatchMakerPanelMapsChineseHeadersToStandardPayload()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BannerBatchMakerPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true)!;
                    var applySettings = panelType!.GetMethod("ApplySettings", BindingFlags.Instance | BindingFlags.Public);
                    var createPayload = panelType.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(applySettings);
                    Assert.IsNotNull(createPayload);

                    var defaultPayload = (JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    Assert.IsTrue(defaultPayload.Value<bool>("convertToCurves"));
                    Assert.AreEqual(0, ((JArray)defaultPayload["rows"]!).Count);

                    applySettings!.Invoke(panel, new object[]
                    {
                        new Dictionary<string, string>
                        {
                            ["table"] = "内容\t方向\t布料色\t字色\t长度\t布宽\t色带宽\t数量\t落款\t落款位置\t样式\r\n开业大吉\t横\t红色\t白色\t5000\t700\t80\t2\t某某公司\t右\tdefault",
                            ["convertToCurves"] = "True"
                        }
                    });

                    var payload = (JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    Assert.IsTrue(payload.Value<bool>("convertToCurves"));
                    var rows = (JArray)payload["rows"]!;
                    Assert.AreEqual(1, rows.Count);
                    Assert.AreEqual("开业大吉", rows[0]!.Value<string>("content"));
                    Assert.AreEqual("横", rows[0]!.Value<string>("direction"));
                    Assert.AreEqual("5000", rows[0]!.Value<string>("lengthMm"));
                    Assert.AreEqual("700", rows[0]!.Value<string>("widthMm"));
                    Assert.AreEqual("80", rows[0]!.Value<string>("ribbonWidthMm"));
                    Assert.AreEqual("2", rows[0]!.Value<string>("quantity"));
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA banner panel payload test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BannerBatchMakerPanelUsesParameterizedTableSurface()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "BannerBatchMakerPanel.cs");

            StringAssert.Contains(source, "横幅内容表");
            StringAssert.Contains(source, "添加行");
            StringAssert.Contains(source, "从剪贴板粘贴");
            StringAssert.Contains(source, "开始制作");
            StringAssert.Contains(source, "CreateComboEditor");
            StringAssert.Contains(source, "lengthMm");
            StringAssert.Contains(source, "signaturePosition");
            StringAssert.Contains(source, "ClipboardRetry.TryGetText");
            StringAssert.Contains(source, "FindProductionWarning");
            StringAssert.Contains(source, "FindFirstInvalidRowNumber");
        }

        private static string ReadSource(params string[] relativeParts)
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                var candidateParts = new List<string> { directory.FullName };
                candidateParts.AddRange(relativeParts);
                var candidate = Path.Combine(candidateParts.ToArray());
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                directory = directory.Parent;
            }

            Assert.Fail("Cannot locate " + string.Join("/", relativeParts) + " from test output directory.");
            return string.Empty;
        }
    }
}
