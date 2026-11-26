using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class LauncherFixedDragContractTests
    {
        [TestMethod]
        public void LauncherFixedSortUsesMouseCaptureInsteadOfOleDragDrop()
        {
            var source = ReadAddonDockPanelHostSource();
            var method = ExtractMethod(source, "private Border CreateLauncherShelfToolButton(LauncherTool tool, LauncherToolMenuScope scope)");

            StringAssert.Contains(method, "border.CaptureMouse()");
            StringAssert.Contains(method, "UpdateLauncherFixedDrag(");
            Assert.IsFalse(method.Contains("DragDrop.DoDragDrop"), "已固定排序已验收为纯鼠标捕获排序，不允许回退到 OLE DragDrop。");
        }

        [TestMethod]
        public void LauncherFixedDraggedSourceStaysTransparentIconOnly()
        {
            var source = ReadAddonDockPanelHostSource();
            var method = ExtractMethod(source, "private void ApplyLauncherFixedDraggedSourceVisual(LauncherTool tool)");

            StringAssert.Contains(method, "_launcherFixedDraggedElement.Background = Brushes.Transparent");
            StringAssert.Contains(method, "CreateBrandMenuIcon(tool.IconKind, DockPalette.MenuIcon(_isLightTheme))");
            Assert.IsFalse(method.Contains("LauncherIconTileBackground"), "拖拽源对象已验收为透明仅图标形态，不应显示色块。");
            Assert.IsFalse(method.Contains("BrandMenuIconKind.Pin"), "拖拽源对象不显示固定 pin 标记。");
        }

        [TestMethod]
        public void LauncherToolIconUsesLockedNeutralTileToken()
        {
            var source = ReadAddonDockPanelHostSource();
            var method = ExtractMethod(source, "private UIElement CreateLauncherToolIcon(LauncherTool tool)");

            StringAssert.Contains(method, "DockPalette.LauncherIconTileBackground(_isLightTheme)");
            Assert.IsFalse(method.Contains("InfoBorder"), "启动台功能图标色块不使用边框。");
            Assert.IsFalse(method.Contains("ActiveBackground"), "启动台功能图标色块不使用绿色激活背景。");
        }

        [TestMethod]
        public void LauncherContextMenuKeepsPinIconForDockPinAction()
        {
            var source = ReadAddonDockPanelHostSource();
            var method = ExtractMethod(source, "private ContextMenu CreateLauncherContextMenu(LauncherTool tool, LauncherToolMenuScope scope)");

            StringAssert.Contains(method, "\"固定到工具条\", BrandMenuIconKind.Pin");
            Assert.IsFalse(method.Contains("\"固定到工具条\", BrandMenuIconKind.Toolbar"), "右键菜单固定到工具条操作应保留 pin 图标。");
        }

        private static string ReadAddonDockPanelHostSource()
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, "src", "Host", "Addons", "AddonDockPanelHost.cs");
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                directory = directory.Parent;
            }

            Assert.Fail("Cannot locate src/Host/Addons/AddonDockPanelHost.cs from test output directory.");
            return string.Empty;
        }

        private static string ExtractMethod(string source, string signature)
        {
            var markerIndex = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.IsTrue(markerIndex >= 0, "Cannot find method signature: " + signature);

            var braceStart = source.IndexOf('{', markerIndex);
            Assert.IsTrue(braceStart >= 0, "Cannot find method body: " + signature);

            var depth = 0;
            for (var index = braceStart; index < source.Length; index++)
            {
                if (source[index] == '{')
                {
                    depth++;
                }
                else if (source[index] == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return source.Substring(markerIndex, index - markerIndex + 1);
                    }
                }
            }

            Assert.Fail("Cannot parse method body: " + signature);
            return string.Empty;
        }
    }
}
