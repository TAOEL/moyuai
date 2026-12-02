using System;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.Addons;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class DockLayoutSizingTests
    {
        [TestMethod]
        public void CollapsedHorizontalLengthFitsVisibleDockItems()
        {
            var host = CreateHostShell(displayMode: "Icon", orientation: "Horizontal");

            var length = InvokeDockLength(host, "GetDockHorizontalLength");

            Assert.AreEqual(GetExpectedCollapsedLength(), length);
            // 折叠态新增「工作台」入口后可见按钮从 4 个变 5 个，锁定值同步到 184。
            Assert.AreEqual(184d, length);
        }

        [TestMethod]
        public void DockSizeRemainsHorizontalWhenLegacyVerticalValueExists()
        {
            var host = CreateHostShell(displayMode: "Icon", orientation: "Vertical");

            var width = InvokeDockLength(host, "GetDockWidth");
            var height = InvokeDockLength(host, "GetDockHeight");

            Assert.AreEqual(184d, width);
            Assert.AreEqual(44d, height);
        }

        [TestMethod]
        public void DockSnapEdgeUsesPointerNearTopEdge()
        {
            var edge = InvokeDockSnapEdge(
                new Rect(0, 0, 1920, 1040),
                new Rect(840, 220, 154, 44),
                new Point(900, 6));

            Assert.AreEqual("Top", edge);
        }

        [TestMethod]
        public void DockSnapEdgeUsesWindowNearBottomTarget()
        {
            var edge = InvokeDockSnapEdge(
                new Rect(0, 0, 1920, 1040),
                new Rect(840, 988, 154, 44),
                null);

            Assert.AreEqual("Bottom", edge);
        }

        [TestMethod]
        public void DockTopTargetKeepsVisibleFrameNearWorkAreaEdge()
        {
            var top = InvokeDockTarget("GetDockTopTarget", new object[] { new Rect(0, 0, 1920, 1040) });

            Assert.AreEqual(2d, top);
        }

        [TestMethod]
        public void DockBottomTargetKeepsVisibleFrameAboveWorkAreaEdge()
        {
            var top = InvokeDockTarget("GetDockBottomTarget", new object[] { new Rect(0, 0, 1920, 1040), 44d });

            Assert.AreEqual(994d, top);
        }

        [TestMethod]
        public void LauncherPanelUsesCompactReferenceSize()
        {
            Assert.AreEqual(680d, GetPrivateConstant("LauncherPanelWidth"));
            Assert.AreEqual(420d, GetPrivateConstant("LauncherPanelHeight"));
            Assert.AreEqual(600d, GetPrivateConstant("LauncherPanelMaxHeight"));
        }

        [TestMethod]
        public void BrandMainPanelUsesTwoColumnAppCenterSizing()
        {
            Assert.AreEqual(800d, GetPrivateConstant("BrandMainPanelFullWidth"));
            Assert.AreEqual(800d, GetPrivateConstant("BrandMainPanelTwoColumnWidth"));
            Assert.AreEqual(560d, GetPrivateConstant("BrandMainPanelDetailWidth"));
            Assert.AreEqual(720d, GetPrivateConstant("BrandMainPanelHeight"));
            Assert.AreEqual(220d, GetPrivateConstant("BrandSidebarCollapsedWidth"));
            Assert.AreEqual(220d, GetPrivateConstant("BrandMiddleColumnWidth"));
        }

        private static object CreateHostShell(string displayMode, string orientation)
        {
            var host = FormatterServices.GetUninitializedObject(typeof(AddonDockPanelHost));
            SetPrivateEnum(host, "_dockDisplayMode", displayMode);
            SetPrivateEnum(host, "_dockOrientation", orientation);
            return host;
        }

        private static double GetExpectedCollapsedLength()
        {
            return 12
                + (GetPrivateConstant("DockCollapsedVisibleButtonCount") * GetPrivateConstant("DockButtonSize"))
                + (GetPrivateConstant("DockCollapsedVisibleSeparatorCount") * 11);
        }

        private static double InvokeDockLength(object host, string methodName)
        {
            var method = typeof(AddonDockPanelHost).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            return Convert.ToDouble(method.Invoke(host, Array.Empty<object>()));
        }

        private static string InvokeDockSnapEdge(Rect workArea, Rect dockBounds, Point? cursorPoint)
        {
            var method = typeof(AddonDockPanelHost).GetMethod(
                "ResolveDockSnapEdge",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            return Convert.ToString(method.Invoke(null, new object?[] { workArea, dockBounds, cursorPoint })) ?? string.Empty;
        }

        private static double InvokeDockTarget(string methodName, object[] args)
        {
            var method = typeof(AddonDockPanelHost).GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            return Convert.ToDouble(method.Invoke(null, args));
        }

        private static double GetPrivateConstant(string name)
        {
            var field = typeof(AddonDockPanelHost).GetField(
                name,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            return Convert.ToDouble(field.GetRawConstantValue());
        }

        private static void SetPrivateEnum(object target, string fieldName, string value)
        {
            var field = typeof(AddonDockPanelHost).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            field.SetValue(target, Enum.Parse(field.FieldType, value));
        }
    }
}
