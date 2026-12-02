using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using LinqExpression = System.Linq.Expressions.Expression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Bridge.Serialization;
using Moyu.Cdr.Host.WebView;
using Moyu.Cdr.Host.NativePanels;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class NativePanelVisualTests
    {
        [TestMethod]
        public void BatchLayoutPanelCanApplySavedSettingsAfterConstruction()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var applySettings = panelType!.GetMethod("ApplySettings", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(applySettings);

                    applySettings!.Invoke(panel, new object[]
                    {
                        new Dictionary<string, string>
                        {
                            ["dataSource"] = "excel",
                            ["file"] = @"D:\工作\员工数据.xlsx",
                            ["perRow"] = "3",
                            ["pageMargin"] = "2",
                            ["hSpacing"] = "3",
                            ["vSpacing"] = "2",
                            ["imageFitIndex"] = "0",
                            ["autoPage"] = "True",
                            ["autoPageStartPage"] = "1",
                            ["skipFirstRow"] = "True",
                            ["templateSet"] = "False"
                        }
                    });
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA panel construction timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelUsesLayoutParameterDefaults()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var createPayload = panelType!.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    var getHeaderDisplayText = panelType.GetMethod("GetHeaderDisplayText", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(createPayload);
                    Assert.IsNotNull(getHeaderDisplayText);

                    var payload = (Newtonsoft.Json.Linq.JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    Assert.AreEqual(3, payload.Value<int>("perRow"));
                    Assert.AreEqual(0, payload.Value<double>("pageMargin"));
                    Assert.AreEqual(0, payload.Value<double>("horizontalSpacing"));
                    Assert.AreEqual(0, payload.Value<double>("verticalSpacing"));
                    Assert.AreEqual("fill", payload.Value<string>("imageFit"));
                    Assert.IsFalse(payload.Value<bool>("autoPage"));
                    Assert.AreEqual(2, payload.Value<int>("autoPageStartPage"));
                    Assert.IsTrue(payload.Value<bool>("groupLayouts"));
                    Assert.IsTrue(payload.Value<bool>("skipFirstRow"));
                    Assert.AreEqual(0, ((Newtonsoft.Json.Linq.JArray)payload["rows"]!).Count);
                    Assert.AreEqual(string.Empty, getHeaderDisplayText!.Invoke(panel, new object[] { "编号" }));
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA panel defaults test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelReportsInvalidFilePathAsShortStatus()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true)!;
                    var fileField = panelType!.GetField("_fileTextBox", BindingFlags.Instance | BindingFlags.NonPublic);
                    var loadDataFile = panelType.GetMethod("LoadDataFile", BindingFlags.Instance | BindingFlags.NonPublic);
                    var statusEvent = panelType.GetEvent("StatusRequested", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(fileField);
                    Assert.IsNotNull(loadDataFile);
                    Assert.IsNotNull(statusEvent);

                    string? status = null;
                    Action<string> captureStatus = message => status = message;
                    var invoke = statusEvent!.EventHandlerType!.GetMethod("Invoke")!;
                    var parameters = invoke.GetParameters().Select(parameter => LinqExpression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
                    var captureCall = LinqExpression.Call(
                        LinqExpression.Constant(captureStatus),
                        typeof(Action<string>).GetMethod("Invoke")!,
                        parameters[0]);
                    var eventHandler = LinqExpression.Lambda(statusEvent.EventHandlerType!, captureCall, parameters).Compile();
                    statusEvent.AddEventHandler(panel, eventHandler);
                    var fileTextBox = (TextBox)fileField!.GetValue(panel)!;
                    fileTextBox.Text = @"Z:\not-found\missing.xlsx";

                    loadDataFile!.Invoke(panel, Array.Empty<object>());

                    Assert.AreEqual("导入失败 · 文件路径无效", status);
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA invalid file path status test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelPayloadCanIncludeOrSkipImportedHeaderRow()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var parseRows = panelType!.GetMethod("ParseDelimitedRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    var replaceRows = panelType.GetMethod("ReplaceRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    var createPayload = panelType.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    var skipField = panelType.GetField("_skipFirstRowCheckBox", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(parseRows);
                    Assert.IsNotNull(replaceRows);
                    Assert.IsNotNull(createPayload);
                    Assert.IsNotNull(skipField);

                    var rows = (IReadOnlyList<Dictionary<string, string>>)parseRows!.Invoke(panel, new object[] { "编号,姓名\r\nVD-001,张三\r\nVD-002,李四\r\n", true })!;
                    replaceRows!.Invoke(panel, new object[] { rows });
                    var skipCheckBox = (CheckBox)skipField!.GetValue(panel)!;

                    skipCheckBox.IsChecked = true;
                    var skipPayload = (Newtonsoft.Json.Linq.JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    var skipRows = (Newtonsoft.Json.Linq.JArray)skipPayload["rows"]!;
                    Assert.AreEqual(2, skipRows.Count);
                    Assert.AreEqual("VD-001", skipRows[0]!.Value<string>("编号"));

                    skipCheckBox.IsChecked = false;
                    var includePayload = (Newtonsoft.Json.Linq.JObject)createPayload.Invoke(panel, Array.Empty<object>())!;
                    var includeRows = (Newtonsoft.Json.Linq.JArray)includePayload["rows"]!;
                    Assert.AreEqual(3, includeRows.Count);
                    Assert.AreEqual("编号", includeRows[0]!.Value<string>("编号"));
                    Assert.AreEqual("姓名", includeRows[0]!.Value<string>("姓名"));
                    Assert.AreEqual("VD-001", includeRows[1]!.Value<string>("编号"));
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA panel skip header payload test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelRebindingSameShapeKeepsSingleFieldBinding()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var setBinding = panelType!.GetMethod("SetBinding", BindingFlags.Instance | BindingFlags.NonPublic);
                    var createPayload = panelType.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(setBinding);
                    Assert.IsNotNull(createPayload);

                    setBinding!.Invoke(panel, new object[] { "濮撳悕", "text", new[] { 11 } });
                    setBinding.Invoke(panel, new object[] { "部门", "text", new[] { 11 } });

                    var payload = (Newtonsoft.Json.Linq.JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    var bindings = (Newtonsoft.Json.Linq.JArray)payload["bindings"]!;
                    Assert.AreEqual(1, bindings.Count);
                    Assert.AreEqual("部门", bindings[0]!.Value<string>("field"));
                    CollectionAssert.AreEqual(new[] { 11 }, ((Newtonsoft.Json.Linq.JArray)bindings[0]!["shapeIds"]!).Values<int>().ToArray());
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA duplicate binding test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelShowsCenteredPrimaryButtonAndReportsProgress()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var executeField = panelType!.GetField("_executeButton", BindingFlags.Instance | BindingFlags.NonPublic);
                    var setExecuting = panelType.GetMethod("SetExecuting", BindingFlags.Instance | BindingFlags.Public);
                    var attachReporter = panelType.GetMethod("AttachProgressReporter", BindingFlags.Instance | BindingFlags.Public);
                    var applyRuntimeState = panelType.GetMethod("ApplyRuntimeState", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(executeField);
                    Assert.IsNotNull(setExecuting);
                    Assert.IsNotNull(attachReporter);
                    Assert.IsNotNull(applyRuntimeState);

                    var executeButton = (Button)executeField!.GetValue(panel)!;
                    var reportedRows = 0;
                    attachReporter!.Invoke(panel, new object[]
                    {
                        new Action<int, int, int?>((arranged, rows, percent) => reportedRows = rows)
                    });

                    Assert.AreEqual("批量排版", executeButton.Content);
                    Assert.AreEqual(220, executeButton.Width);
                    Assert.AreEqual(HorizontalAlignment.Center, executeButton.HorizontalAlignment);
                    Assert.IsTrue(executeButton.IsEnabled);

                    applyRuntimeState!.Invoke(panel, new object[]
                    {
                        new RuntimeStateResult(RuntimeState.NoTargetObject, "请先导入数据。"),
                        new Newtonsoft.Json.Linq.JObject()
                    });

                    Assert.AreEqual("批量排版", executeButton.Content);
                    Assert.IsTrue(executeButton.IsEnabled);

                    setExecuting!.Invoke(panel, new object[] { true });

                    Assert.AreEqual("排版任务中...", executeButton.Content);
                    Assert.AreEqual(220, executeButton.Width);
                    Assert.AreEqual(40, executeButton.Height);
                    Assert.IsFalse(executeButton.IsEnabled);
                    Assert.IsTrue(reportedRows > 0);

                    setExecuting.Invoke(panel, new object[] { false });

                    Assert.AreEqual("批量排版", executeButton.Content);
                    Assert.AreEqual(220, executeButton.Width);
                    Assert.IsTrue(executeButton.IsEnabled);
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA execution progress UI test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativePromptDialogUsesNativeThemeResources()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    NativePanelResourceLoader.SetTheme(NativePanelThemeMode.Dark);
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var dialogType = assembly.GetType("Moyu.Cdr.Host.NativePanels.NativePromptDialog", throwOnError: true);
                    var kindType = assembly.GetType("Moyu.Cdr.Host.NativePanels.NativePromptKind", throwOnError: true);
                    var infoKind = Enum.Parse(kindType!, "Info");
                    var dialog = (Window)Activator.CreateInstance(
                        dialogType!,
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        binder: null,
                        args: new object[] { null!, "批量排版", "请选择对象。", infoKind },
                        culture: null)!;

                    Assert.AreEqual(WindowStyle.None, dialog.WindowStyle);
                    Assert.AreEqual(WindowStartupLocation.CenterScreen, dialog.WindowStartupLocation);
                    Assert.IsFalse(dialog.ShowInTaskbar);
                    Assert.AreEqual(276, dialog.Width);
                    Assert.IsTrue(dialog.AllowsTransparency);
                    Assert.IsNotNull(dialog.TryFindResource("MoyuPrimaryButton"));
                    Assert.IsNotNull(dialog.TryFindResource("MoyuBgSurface"));
                    var root = (Border)dialog.Content;
                    Assert.AreEqual(new CornerRadius(8), root.CornerRadius);
                    Assert.IsTrue(root.ClipToBounds);
                    Assert.AreEqual(Color.FromRgb(30, 30, 30), ((SolidColorBrush)root.Background).Color);
                    Assert.AreEqual(Color.FromArgb(136, 0, 0, 0), ((System.Windows.Media.Effects.DropShadowEffect)root.Effect).Color);
                    root.Width = 276;
                    root.Height = 132;
                    var applyClip = dialogType!.GetMethod("ApplyShellClip", BindingFlags.Static | BindingFlags.NonPublic);
                    Assert.IsNotNull(applyClip);
                    applyClip!.Invoke(null, new object[] { root });
                    Assert.IsInstanceOfType(root.Clip, typeof(RectangleGeometry));
                    var stack = (StackPanel)root.Child;
                    var icon = (Viewbox)stack.Children[0];
                    var iconCanvas = (Canvas)icon.Child;
                    var text = (TextBlock)stack.Children[1];
                    var buttonRow = (Grid)stack.Children[2];
                    var confirm = (Button)buttonRow.Children[0];
                    Assert.AreEqual(30, icon.Width);
                    Assert.AreEqual(3, iconCanvas.Children.Count);
                    Assert.AreEqual(TextAlignment.Center, text.TextAlignment);
                    Assert.AreEqual(HorizontalAlignment.Center, text.HorizontalAlignment);
                    Assert.AreEqual(HorizontalAlignment.Center, buttonRow.HorizontalAlignment);
                    Assert.AreEqual("确定", confirm.Content);
                    Assert.AreEqual(3, stack.Children.Count);
                    Assert.IsTrue(dialogType!.GetMethod("ShakeDialog", BindingFlags.Instance | BindingFlags.NonPublic) != null);
                    NativePanelResourceLoader.SetTheme(NativePanelThemeMode.Light);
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA native prompt dialog test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelParsesXlsxRowsWithHeader()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                var path = Path.Combine(Path.GetTempPath(), "moyu-cdr-layout-import-" + Guid.NewGuid().ToString("N") + ".xlsx");
                try
                {
                    CreateMinimalXlsx(path);

                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var parseExcelRows = panelType!.GetMethod("ParseExcelRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(parseExcelRows);

                    var rows = (IReadOnlyList<Dictionary<string, string>>)parseExcelRows!.Invoke(panel, new object[] { path, true })!;
                    Assert.AreEqual(1, rows.Count);
                    Assert.AreEqual("南开大学", rows[0]["高校名称"]);
                    Assert.AreEqual(@"C:\Images\008_南开大学.jpg", rows[0]["活动图片"]);
                    Assert.AreEqual(@"C:\Images\008_南开大学_校园.jpg", rows[0]["校园图片"]);
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA xlsx parsing timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelReadsGb18030CsvWithoutMojibake()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                var path = Path.Combine(Path.GetTempPath(), "moyu-cdr-layout-import-" + Guid.NewGuid().ToString("N") + ".csv");
                try
                {
                    File.WriteAllBytes(path, Encoding.GetEncoding("GB18030").GetBytes("编号,姓名,部门\r\nVD-001,张一鸣,设计部\r\n"));

                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var readText = panelType!.GetMethod("ReadTextFileWithEncodingDetection", BindingFlags.Static | BindingFlags.NonPublic);
                    var parseRows = panelType.GetMethod("ParseDelimitedRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(readText);
                    Assert.IsNotNull(parseRows);

                    var text = (string)readText!.Invoke(null, new object[] { path })!;
                    var rows = (IReadOnlyList<Dictionary<string, string>>)parseRows!.Invoke(panel, new object[] { text, true })!;

                    Assert.AreEqual(1, rows.Count);
                    Assert.AreEqual("张一鸣", rows[0]["姓名"]);
                    Assert.AreEqual("设计部", rows[0]["部门"]);
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA csv parsing timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelParsesTsvRowsWithHeader()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var parseRows = panelType!.GetMethod("ParseDelimitedRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(parseRows);

                    var rows = (IReadOnlyList<Dictionary<string, string>>)parseRows!.Invoke(panel, new object[] { "编号\t姓名\t部门\r\nVD-001\t张一鸣\t设计部\r\n", true })!;
                    Assert.AreEqual(1, rows.Count);
                    Assert.AreEqual("张一鸣", rows[0]["姓名"]);
                    Assert.AreEqual("设计部", rows[0]["部门"]);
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA tsv parsing timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelSelectsAllRowsAfterImport()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var parseRows = panelType!.GetMethod("ParseDelimitedRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    var replaceRows = panelType.GetMethod("ReplaceRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    var selectedRowsField = panelType.GetField("_selectedRows", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(parseRows);
                    Assert.IsNotNull(replaceRows);
                    Assert.IsNotNull(selectedRowsField);

                    var rows = (IReadOnlyList<Dictionary<string, string>>)parseRows!.Invoke(panel, new object[] { "编号,姓名\r\nVD-001,张一鸣\r\nVD-002,李思思\r\n", true })!;
                    replaceRows!.Invoke(panel, new object[] { rows });

                    var selectedRows = (ICollection<int>)selectedRowsField!.GetValue(panel)!;
                    Assert.AreEqual(2, selectedRows.Count);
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA default selection test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchLayoutPanelKeepsCapturedTemplateWhenRuntimeHasNoCurrentSelection()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchLayoutPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var templateField = panelType!.GetField("_templateShapeIds", BindingFlags.Instance | BindingFlags.NonPublic);
                    var applyRuntimeState = panelType.GetMethod("ApplyRuntimeState", BindingFlags.Instance | BindingFlags.Public);
                    var createPayload = panelType.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    Assert.IsNotNull(templateField);
                    Assert.IsNotNull(applyRuntimeState);
                    Assert.IsNotNull(createPayload);

                    var ids = (IList<int>)templateField!.GetValue(panel)!;
                    ids.Add(11);
                    ids.Add(12);

                    applyRuntimeState!.Invoke(panel, new object[]
                    {
                        new RuntimeStateResult(RuntimeState.NoSelection, "no current selection", ErrorCodes.EmptySelection),
                        new Newtonsoft.Json.Linq.JObject()
                    });

                    var payload = (Newtonsoft.Json.Linq.JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    var templateShapeIds = (Newtonsoft.Json.Linq.JArray)payload["templateShapeIds"]!;
                    Assert.AreEqual(2, templateShapeIds.Count);
                    Assert.IsTrue(payload.Value<bool>("hasTemplate"));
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA template persistence test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowAllowsReadyRuntimeRefreshToClearStaleError()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
                    var window = Activator.CreateInstance(
                        windowType!,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        binder: null,
                        args: new object[] { "batchLayout", "批量排版", new Grid(), "就绪", null!, null! },
                        culture: null);
                    Assert.IsNotNull(window);

                    var statusField = windowType!.GetField("_statusVisualState", BindingFlags.Instance | BindingFlags.NonPublic);
                    var statusEnum = windowType.GetNestedType("StatusVisualState", BindingFlags.NonPublic);
                    var shouldShow = windowType.GetMethod("ShouldShowRuntimeStateRefresh", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(statusField);
                    Assert.IsNotNull(statusEnum);
                    Assert.IsNotNull(shouldShow);

                    statusField!.SetValue(window, Enum.Parse(statusEnum!, "Error"));
                    var result = (bool)shouldShow!.Invoke(window, new object[]
                    {
                        new RuntimeStateResult(RuntimeState.Ready, "就绪。"),
                        false
                    })!;

                    Assert.IsTrue(result, "Ready background refresh should clear a stale Error status.");
                    ((Window)window!).Close();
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA runtime status refresh test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowSuppressesBlockingRuntimeRefreshUntilUserAction()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
                    var window = Activator.CreateInstance(
                        windowType!,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        binder: null,
                        args: new object[] { "batchLayout", "批量排版", new Grid(), "就绪", null!, null! },
                        culture: null);
                    Assert.IsNotNull(window);

                    var shouldShow = windowType!.GetMethod("ShouldShowRuntimeStateRefresh", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.IsNotNull(shouldShow);

                    var result = (bool)shouldShow!.Invoke(window, new object[]
                    {
                        new RuntimeStateResult(RuntimeState.NoDocument, "未打开文档", ErrorCodes.NoDocument),
                        true
                    })!;

                    Assert.IsFalse(result, "Background runtime refresh should not show blocking states before user action.");
                    ((Window)window!).Close();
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA runtime status suppression test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowFormatsNoDocumentFailureAsShortStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.NoDocument, "当前没有打开的 CorelDRAW 文档。", ErrorCodes.NoDocument)
            })!;

            Assert.AreEqual("未打开文档", text);
        }

        [TestMethod]
        public void NativeToolWindowFormatsBatchLayoutSuccessStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod("FormatSuccessStatus", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                ResponseDto.Ok("unit", new JObject
                {
                    ["arranged"] = 8,
                    ["rows"] = 10,
                    ["pages"] = 3
                })
            })!;

            Assert.AreEqual("排版完成 · 共生成 8 版 · 共 3 页", text);
        }

        [TestMethod]
        public void NativeToolWindowSplitsBatchLayoutSuccessStatusBrushes()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var setStatusText = windowType!.GetMethod("SetStatusText", BindingFlags.Static | BindingFlags.NonPublic);
            var statusEnum = windowType.GetNestedType("StatusVisualState", BindingFlags.NonPublic);
            Assert.IsNotNull(setStatusText);
            Assert.IsNotNull(statusEnum);

            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var textBlock = new TextBlock();
                    var success = Enum.Parse(statusEnum!, "Success");
                    var usesSplitBrush = (bool)setStatusText!.Invoke(null, new object[]
                    {
                        textBlock,
                        "排版完成 · 共生成 8 版 · 共 3 页",
                        success
                    })!;

                    Assert.IsTrue(usesSplitBrush);
                    Assert.AreEqual(2, textBlock.Inlines.Count);
                    var runs = textBlock.Inlines.OfType<Run>().ToArray();
                    Assert.AreEqual("排版完成", runs[0].Text);
                    Assert.AreEqual(" · 共生成 8 版 · 共 3 页", runs[1].Text);
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA status text split test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowSplitsImportFailureStatusBrushes()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var setStatusText = windowType!.GetMethod("SetStatusText", BindingFlags.Static | BindingFlags.NonPublic);
            var statusEnum = windowType.GetNestedType("StatusVisualState", BindingFlags.NonPublic);
            Assert.IsNotNull(setStatusText);
            Assert.IsNotNull(statusEnum);

            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var textBlock = new TextBlock();
                    var error = Enum.Parse(statusEnum!, "Error");
                    var usesSplitBrush = (bool)setStatusText!.Invoke(null, new object[]
                    {
                        textBlock,
                        "导入失败 · 文件路径无效",
                        error
                    })!;

                    Assert.IsTrue(usesSplitBrush);
                    Assert.AreEqual(2, textBlock.Inlines.Count);
                    var runs = textBlock.Inlines.OfType<Run>().ToArray();
                    Assert.AreEqual("导入失败", runs[0].Text);
                    Assert.AreEqual(" · 文件路径无效", runs[1].Text);
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA import failure status split test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowMatchesStatusDotBrushToSplitPrefixBrush()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var statusEnum = windowType!.GetNestedType("StatusVisualState", BindingFlags.NonPublic);
            var setStatus = windowType.GetMethod(
                "SetStatus",
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(string), statusEnum! },
                modifiers: null);
            var statusDotField = windowType.GetField("_statusDot", BindingFlags.Instance | BindingFlags.NonPublic);
            var statusTextField = windowType.GetField("_statusTextBlock", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(statusEnum);
            Assert.IsNotNull(setStatus);
            Assert.IsNotNull(statusDotField);
            Assert.IsNotNull(statusTextField);

            Exception? captured = null;
            var thread = new Thread(() =>
            {
                Window? window = null;
                try
                {
                    window = (Window)Activator.CreateInstance(windowType, new object?[]
                    {
                        "batchLayout",
                        "批量排版",
                        new Border(),
                        "就绪",
                        null,
                        null
                    })!;

                    var error = Enum.Parse(statusEnum!, "Error");
                    setStatus!.Invoke(window, new object[] { "导入失败 · 文件路径无效", error });

                    var statusDot = (Border)statusDotField!.GetValue(window)!;
                    var statusTextBlock = (TextBlock)statusTextField!.GetValue(window)!;
                    var runs = statusTextBlock.Inlines.OfType<Run>().ToArray();
                    Assert.AreEqual(2, runs.Length);

                    var dotBrush = (SolidColorBrush)statusDot.Background;
                    var prefixBrush = (SolidColorBrush)runs[0].Foreground;
                    var suffixBrush = (SolidColorBrush)runs[1].Foreground;
                    Assert.AreEqual(prefixBrush.Color, dotBrush.Color);
                    Assert.AreNotEqual(suffixBrush.Color, dotBrush.Color);
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    window?.Close();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA status dot brush test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowShowsTitleProgressOnlyWhenCollapsed()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var showProgress = windowType!.GetMethod("ShowStatusProgress", BindingFlags.Instance | BindingFlags.NonPublic);
            var onCollapseClicked = windowType.GetMethod("OnCollapseClicked", BindingFlags.Instance | BindingFlags.NonPublic);
            var progressCapsuleField = windowType.GetField("_titleProgressCapsule", BindingFlags.Instance | BindingFlags.NonPublic);
            var progressTextField = windowType.GetField("_titleProgressTextBlock", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(showProgress);
            Assert.IsNotNull(onCollapseClicked);
            Assert.IsNotNull(progressCapsuleField);
            Assert.IsNotNull(progressTextField);

            Exception? captured = null;
            var thread = new Thread(() =>
            {
                Window? window = null;
                try
                {
                    window = (Window)Activator.CreateInstance(windowType, new object?[]
                    {
                        "batchLayout",
                        "批量排版",
                        new Border(),
                        "就绪",
                        null,
                        null
                    })!;

                    var capsule = (Border)progressCapsuleField!.GetValue(window)!;
                    var textBlock = (TextBlock)progressTextField!.GetValue(window)!;

                    showProgress!.Invoke(window, new object?[] { 3, 10, 30 });
                    Assert.AreEqual(Visibility.Collapsed, capsule.Visibility);
                    Assert.AreEqual("正在生成 3/10", textBlock.Text);

                    onCollapseClicked!.Invoke(window, new object[] { window, new RoutedEventArgs() });
                    Assert.AreEqual(Visibility.Visible, capsule.Visibility);

                    onCollapseClicked.Invoke(window, new object[] { window, new RoutedEventArgs() });
                    Assert.AreEqual(Visibility.Collapsed, capsule.Visibility);
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    window?.Close();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA title progress capsule test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowTitleBarContainsFourIconButtons()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                Window? window = null;
                try
                {
                    window = (Window)Activator.CreateInstance(windowType!, new object?[]
                    {
                        "batchExport",
                        "批量导出",
                        new Border(),
                        "就绪",
                        null,
                        null
                    })!;

                    var buttons = FindLogicalChildren<Button>(window).Where(button => button.ToolTip != null).ToArray();
                    CollectionAssert.IsSubsetOf(
                        new[] { "置顶", "重置", "收起", "关闭" },
                        buttons.Select(button => button.ToolTip!.ToString()).ToArray());
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    captured = ex.InnerException;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    window?.Close();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA title button test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolPanelsExposeResetSettings()
        {
            var assembly = typeof(NativeToolWindowManager).Assembly;
            var resettableType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.INativeToolResettablePanel", throwOnError: true);
            var panelNames = new[]
            {
                "CenterPanel",
                "CleanupPanel",
                "ConvertTextPanel",
                "NormalizePanel",
                "BatchExportPanel",
                "BatchLayoutPanel",
                "FontManagerPanel"
            };

            foreach (var panelName in panelNames)
            {
                var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels." + panelName, throwOnError: true);
                Assert.IsTrue(resettableType!.IsAssignableFrom(panelType), panelName + " must implement reset settings.");
            }
        }

        [TestMethod]
        public void FontManagerPanelCanConstructIconButtonTemplatesOnStaThread()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.FontManagerPanel", throwOnError: true);
                    var panel = (FrameworkElement)Activator.CreateInstance(panelType!, nonPublic: true)!;
                    panel.ApplyTemplate();
                    panel.UpdateLayout();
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA font manager panel construction timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void SmartTranslatePanelCanConstructInputAreasOnStaThread()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.SmartTranslatePanel", throwOnError: true);
                    var panel = (FrameworkElement)Activator.CreateInstance(panelType!, nonPublic: true)!;
                    panel.ApplyTemplate();
                    panel.UpdateLayout();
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA smart translate panel construction timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchExportCardTitlesAlignIconAndText()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchExportPanel", throwOnError: true);
                    var createCardTitle = panelType!.GetMethod("CreateCardTitle", BindingFlags.Static | BindingFlags.NonPublic);
                    Assert.IsNotNull(createCardTitle);

                    foreach (var title in new[] { "导出参数", "文件命名", "数据预览" })
                    {
                        var titleRow = (Grid)createCardTitle!.Invoke(null, new object[] { title })!;
                        var icon = titleRow.Children.OfType<Viewbox>().Single();
                        var text = titleRow.Children.OfType<TextBlock>().Single();

                        Assert.AreEqual(18, titleRow.Height);
                        Assert.AreEqual(VerticalAlignment.Center, titleRow.VerticalAlignment);
                        Assert.AreEqual(VerticalAlignment.Center, icon.VerticalAlignment);
                        Assert.AreEqual(VerticalAlignment.Center, text.VerticalAlignment);
                        Assert.AreEqual(0, text.Margin.Left);
                        Assert.AreEqual(0, text.Margin.Top);
                        Assert.AreEqual(0, text.Margin.Right);
                        Assert.AreEqual(0, text.Margin.Bottom);
                        Assert.AreEqual(18, text.LineHeight);
                        Assert.IsTrue(titleRow.SnapsToDevicePixels);
                        Assert.IsTrue(icon.SnapsToDevicePixels);
                    }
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
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Batch export title alignment test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void BatchExportNamingPreviewUsesImplicitSequenceWhenNeeded()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var assembly = typeof(NativeToolWindowManager).Assembly;
                    var panelType = assembly.GetType("Moyu.Cdr.Host.NativePanels.Panels.BatchExportPanel", throwOnError: true);
                    var panel = Activator.CreateInstance(panelType!, nonPublic: true);
                    var createPreviewBaseName = panelType!.GetMethod("CreatePreviewBaseName", BindingFlags.Instance | BindingFlags.NonPublic);
                    var createPayload = panelType.GetMethod("CreatePayload", BindingFlags.Instance | BindingFlags.Public);
                    var tokensField = panelType.GetField("_namingTokens", BindingFlags.Instance | BindingFlags.NonPublic);
                    var customerField = panelType.GetField("_customerTextBox", BindingFlags.Instance | BindingFlags.NonPublic);
                    var unitField = panelType.GetField("_unitCombo", BindingFlags.Instance | BindingFlags.NonPublic);

                    Assert.IsNotNull(panel);
                    Assert.IsNotNull(createPreviewBaseName);
                    Assert.IsNotNull(createPayload);
                    Assert.IsNotNull(tokensField);
                    Assert.IsNotNull(customerField);
                    Assert.IsNotNull(unitField);

                    var tokens = ((System.Collections.IEnumerable)tokensField!.GetValue(panel)!).Cast<object>().ToArray();
                    var customerTextBox = (TextBox)customerField!.GetValue(panel)!;
                    var unitCombo = (ComboBox)unitField!.GetValue(panel)!;

                    Assert.AreEqual("001", createPreviewBaseName!.Invoke(panel, Array.Empty<object>()));

                    SetBatchExportNamingTokens(tokens, Array.Empty<string>());
                    Assert.AreEqual("001", createPreviewBaseName.Invoke(panel, Array.Empty<object>()));

                    customerTextBox.Text = "客户";
                    SetBatchExportNamingTokens(tokens, new[] { "customer" });
                    Assert.AreEqual("客户_001", createPreviewBaseName.Invoke(panel, Array.Empty<object>()));

                    SetBatchExportNamingTokens(tokens, new[] { "customer", "sequence" });
                    Assert.AreEqual("客户_001", createPreviewBaseName.Invoke(panel, Array.Empty<object>()));

                    Assert.IsTrue(unitCombo.Items.Cast<object>().Any(item => string.Equals(item as string, "px", StringComparison.OrdinalIgnoreCase)));
                    unitCombo.SelectedItem = "px";
                    var payload = (JObject)createPayload!.Invoke(panel, Array.Empty<object>())!;
                    Assert.AreEqual("px", payload.Value<string>("unit"));
                    Assert.IsNull(payload.Property("includeBleed"));
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Batch export naming preview test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        [TestMethod]
        public void NativeToolWindowFormatsEmptyDocumentFailureAsShortStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.EmptyDocument, "当前文档没有内容对象。", ErrorCodes.EmptyDocument)
            })!;

            Assert.AreEqual("当前文档为空", text);
        }

        private static void SetBatchExportNamingTokens(IEnumerable<object> tokens, IReadOnlyCollection<string> checkedKeys)
        {
            foreach (var token in tokens)
            {
                var type = token.GetType();
                var key = (string)type.GetProperty("Key")!.GetValue(token)!;
                type.GetProperty("IsChecked")!.SetValue(token, checkedKeys.Contains(key));
            }
        }

        [TestMethod]
        public void NativeToolWindowFormatsMissingImagePathFailureAsShortStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.Error, "图片路径不存在。", ErrorCodes.InvalidPayload)
            })!;

            Assert.AreEqual("图片路径不存在。", text);
        }

        [TestMethod]
        public void NativeToolWindowFormatsBatchLayoutInvalidPayloadAsParameterCheckStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult), typeof(string) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.Error, "每行排数量必须在 1 到 24 之间。", ErrorCodes.InvalidPayload),
                NativeToolWindowManager.BatchLayout
            })!;

            Assert.AreEqual("请检查排版参数。", text);
        }

        [TestMethod]
        public void NativeToolWindowFormatsBatchLayoutMissingDataBeforeParameterStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult), typeof(string) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.Error, "请先导入数据。", ErrorCodes.InvalidPayload),
                NativeToolWindowManager.BatchLayout
            })!;

            Assert.AreEqual("请先导入数据。", text);
        }

        [TestMethod]
        public void NativeToolWindowFormatsBatchLayoutMissingBindingBeforeTemplateStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult), typeof(string) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.Error, "请至少绑定一个模板对象到数据列。", ErrorCodes.InvalidPayload),
                NativeToolWindowManager.BatchLayout
            })!;

            Assert.AreEqual("请先绑定对象。", text);
        }

        [TestMethod]
        public void NativeToolWindowFormatsBatchLayoutEmptyDocumentBeforeParameterStatus()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var format = windowType!.GetMethod(
                "FormatFailureStatus",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(RuntimeStateResult), typeof(string) },
                modifiers: null);
            Assert.IsNotNull(format);

            var text = (string)format!.Invoke(null, new object[]
            {
                new RuntimeStateResult(RuntimeState.EmptyDocument, "参数无效。", ErrorCodes.InvalidPayload),
                NativeToolWindowManager.BatchLayout
            })!;

            Assert.AreEqual("当前文档为空", text);
        }

        [TestMethod]
        public void NativeToolWindowNormalizesStatusTextTerminalPunctuation()
        {
            var windowType = typeof(NativeToolWindowManager).Assembly.GetType("Moyu.Cdr.Host.NativePanels.NativeToolWindow", throwOnError: true);
            var normalize = windowType!.GetMethod("NormalizeStatusText", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(normalize);

            var text = (string)normalize!.Invoke(null, new object[] { "请先导入数据。" })!;

            Assert.AreEqual("请先导入数据", text);
        }

        [TestMethod]
        public void WebView2ManagerKeepsThemeSyncedFromHostMessage()
        {
            var manager = new WebView2Manager(new BridgeJsonSerializer(), new EventBus(), new NullLogger());

            Assert.AreEqual("dark", manager.HostTheme);

            manager.SetHostTheme("light");

            Assert.AreEqual("light", manager.HostTheme);

            manager.ResetBrowserForRecovery("unit test");

            Assert.AreEqual("light", manager.HostTheme);
            Assert.IsFalse(manager.IsInitialized);

            manager.SetHostTheme("unknown");

            Assert.AreEqual("dark", manager.HostTheme);
        }

        [TestMethod]
        public void WebView2ManagerResetInvalidatesBrowserGeneration()
        {
            var manager = new WebView2Manager(new BridgeJsonSerializer(), new EventBus(), new NullLogger());

            var beforeCreate = manager.BrowserGeneration;
            manager.AttachOrCreate();
            var afterCreate = manager.BrowserGeneration;

            manager.ResetBrowserForRecovery("unit test");

            Assert.AreNotEqual(beforeCreate, afterCreate);
            Assert.IsTrue(manager.BrowserGeneration > afterCreate);
            Assert.IsFalse(manager.HasLiveBrowser);
            Assert.IsFalse(manager.IsInitialized);
        }

        [TestMethod]
        public void NativePanelThemeRefreshDoesNotAddThemeResourcesToPlainChildren()
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var root = new StackPanel();
                    NativePanelResourceLoader.MergeInto(root, NativePanelThemeMode.Light);

                    var plainChild = new Button();
                    root.Children.Add(plainChild);

                    var themedChild = new StackPanel();
                    NativePanelResourceLoader.MergeInto(themedChild, NativePanelThemeMode.Light);
                    root.Children.Add(themedChild);

                    var rootDictionaryCount = root.Resources.MergedDictionaries.Count;
                    var childDictionaryCount = plainChild.Resources.MergedDictionaries.Count;
                    var themedChildDictionaryCount = themedChild.Resources.MergedDictionaries.Count;

                    NativePanelResourceLoader.RefreshThemeTree(root, NativePanelThemeMode.Dark);

                    Assert.AreEqual(rootDictionaryCount, root.Resources.MergedDictionaries.Count);
                    Assert.AreEqual(childDictionaryCount, plainChild.Resources.MergedDictionaries.Count);
                    Assert.AreEqual(themedChildDictionaryCount, themedChild.Resources.MergedDictionaries.Count);
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "STA theme refresh test timed out.");

            if (captured != null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        private static void CreateMinimalXlsx(string path)
        {
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                    "</Types>");

                WriteEntry(archive, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");

                WriteEntry(archive, "xl/workbook.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<sheets><sheet name=\"初赛分组\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
                    "</workbook>");

                WriteEntry(archive, "xl/_rels/workbook.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    "</Relationships>");

                WriteEntry(archive, "xl/worksheets/sheet1.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<dimension ref=\"A1:C2\"/>" +
                    "<sheetData>" +
                    "<row r=\"1\">" +
                    Cell("A1", "高校名称") + Cell("B1", "活动图片") + Cell("C1", "校园图片") +
                    "</row>" +
                    "<row r=\"2\">" +
                    Cell("A2", "南开大学") + Cell("B2", @"C:\Images\008_南开大学.jpg") + Cell("C2", @"C:\Images\008_南开大学_校园.jpg") +
                    "</row>" +
                    "</sheetData>" +
                    "</worksheet>");
            }
        }

        private static void WriteEntry(ZipArchive archive, string entryName, string content)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
            using (var stream = entry.Open())
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(content);
            }
        }

        private static string Cell(string address, string value)
        {
            return "<c r=\"" + address + "\" t=\"inlineStr\"><is><t>" + EscapeXml(value) + "</t></is></c>";
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
            where T : DependencyObject
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                if (child is T typedChild)
                {
                    yield return typedChild;
                }

                foreach (var descendant in FindVisualChildren<T>(child))
                {
                    yield return descendant;
                }
            }
        }

        private static IEnumerable<T> FindLogicalChildren<T>(DependencyObject root)
            where T : DependencyObject
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is T typedChild)
                {
                    yield return typedChild;
                }

                foreach (var descendant in FindLogicalChildren<T>(child))
                {
                    yield return descendant;
                }
            }
        }

        private static string EscapeXml(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&apos;");
        }

        private sealed class NullLogger : ILogger
        {
            public void Info(string message)
            {
            }

            public void Warn(string message)
            {
            }

            public void Error(string message, Exception? exception = null)
            {
            }
        }
    }
}
