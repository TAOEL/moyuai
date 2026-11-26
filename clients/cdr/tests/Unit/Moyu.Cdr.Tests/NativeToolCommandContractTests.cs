using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Bridge;
using Moyu.Cdr.Core.Composition;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Infrastructure.Tasks;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class NativeToolCommandContractTests
    {
        [TestMethod]
        public async Task NativeWindowPayloadsReturnNoDocumentInPreviewAdapter()
        {
            using (var hub = new TaskCancellationHub())
            {
                var dispatcher = CreateDispatcher(new NullCorelDocumentAdapter(), hub);

                foreach (var item in CreateNativeWindowPayloads())
                {
                    var response = await DispatchBusinessAsync(dispatcher, hub, item.Action, item.Payload).ConfigureAwait(false);

                    Assert.IsFalse(response.Success, item.Action);
                    Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode, item.Action);
                }
            }
        }

        [TestMethod]
        public async Task NativeWindowPayloadsAreAcceptedByCoreServices()
        {
            var adapter = new ContractCorelDocumentAdapter(hasOpenDocument: true);

            using (var hub = new TaskCancellationHub())
            {
                var dispatcher = CreateDispatcher(adapter, hub);

                var convert = await DispatchBusinessAsync(dispatcher, hub, Actions.ConvertText, new JObject
                {
                    ["range"] = ToolRange.CurrentPage.ToString(),
                    ["includeHidden"] = true,
                    ["includeText"] = true,
                    ["includeOutline"] = false,
                    ["includeShape"] = true
                }).ConfigureAwait(false);
                Assert.IsTrue(convert.Success);
                Assert.AreEqual(1, adapter.ConvertCalls);
                Assert.AreEqual(ToolRange.CurrentPage, adapter.LastConvertRange);
                Assert.IsTrue(adapter.LastIncludeHidden);
                Assert.IsNotNull(adapter.LastConvertOptions);
                Assert.IsTrue(adapter.LastConvertOptions.IncludeText);
                Assert.IsFalse(adapter.LastConvertOptions.IncludeOutline);
                Assert.IsTrue(adapter.LastConvertOptions.IncludeShape);

                var center = await DispatchBusinessAsync(dispatcher, hub, Actions.CenterObjects, new JObject
                {
                    ["mode"] = "individual"
                }).ConfigureAwait(false);
                Assert.IsTrue(center.Success);
                Assert.AreEqual(1, adapter.CenterCalls);
                Assert.AreEqual("individual", adapter.LastCenterMode);

                adapter.ShapeIds = new[] { 7 };
                var pageCenter = await DispatchBusinessAsync(dispatcher, hub, Actions.CenterObjects, new JObject
                {
                    ["mode"] = "page"
                }).ConfigureAwait(false);
                Assert.IsTrue(pageCenter.Success);
                Assert.AreEqual(2, adapter.CenterCalls);
                Assert.AreEqual("page", adapter.LastCenterMode);

                var cleanup = await DispatchBusinessAsync(dispatcher, hub, Actions.CleanupRedundant, new JObject
                {
                    ["confirmed"] = true
                }).ConfigureAwait(false);
                Assert.IsTrue(cleanup.Success);
                Assert.AreEqual(1, adapter.CleanupCalls);

                var normalize = await DispatchBusinessAsync(dispatcher, hub, Actions.NormalizeSize, new JObject
                {
                    ["width"] = 420,
                    ["height"] = 297,
                    ["outlineWidth"] = 0.2,
                    ["lockRatio"] = true
                }).ConfigureAwait(false);
                Assert.IsTrue(normalize.Success);
                Assert.AreEqual(1, adapter.NormalizeCalls);
                Assert.AreEqual(420, adapter.LastNormalizeOptions!.Width);
                Assert.AreEqual(297, adapter.LastNormalizeOptions.Height);
                Assert.AreEqual(0.2, adapter.LastNormalizeOptions.OutlineWidth);
                Assert.IsTrue(adapter.LastNormalizeOptions.LockRatio);

                var export = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchExport, new JObject
                {
                    ["mode"] = "page",
                    ["range"] = ToolRange.Document.ToString(),
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-Contract-Export"),
                    ["openFolderAfterExport"] = false,
                    ["separatePages"] = true
                }).ConfigureAwait(false);
                Assert.IsTrue(export.Success);
                Assert.AreEqual(1, adapter.BatchExportCalls);
                Assert.IsNotNull(adapter.LastBatchExportOptions);
                Assert.AreEqual(ToolRange.Document, adapter.LastBatchExportOptions!.Range);

                var documentInfo = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchExportReadDocumentInfo, new JObject())
                    .ConfigureAwait(false);
                Assert.IsTrue(documentInfo.Success);
                Assert.AreEqual("Contract", documentInfo.Payload.Value<string>("documentNameWithoutExtension"));
                Assert.AreEqual(8, documentInfo.Payload.Value<int>("pageCount"));

                var layout = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchLayout, new JObject
                {
                    ["perRow"] = 3,
                    ["pageMargin"] = 2,
                    ["horizontalSpacing"] = 3,
                    ["verticalSpacing"] = 2,
                    ["imageFit"] = "fill",
                    ["autoPage"] = true,
                    ["autoPageStartPage"] = 3,
                    ["skipFirstRow"] = true,
                    ["templateShapeIds"] = new JArray(1, 2, 3),
                    ["rows"] = new JArray
                    {
                        new JObject { ["编号"] = "VD-001", ["姓名"] = "张三" },
                        new JObject { ["编号"] = "VD-002", ["姓名"] = "李四" },
                        new JObject { ["编号"] = "VD-003", ["姓名"] = "王五" }
                    },
                    ["bindings"] = new JArray
                    {
                        new JObject { ["field"] = "编号", ["targetType"] = "text", ["shapeIds"] = new JArray(1) },
                        new JObject { ["field"] = "姓名", ["targetType"] = "image", ["shapeIds"] = new JArray(2) }
                    }
                }).ConfigureAwait(false);
                Assert.IsTrue(layout.Success);
                Assert.AreEqual(1, adapter.BatchLayoutCalls);
                Assert.IsNotNull(adapter.LastBatchLayoutOptions);
                Assert.AreEqual(3, adapter.LastBatchLayoutOptions!.PerRow);
                Assert.AreEqual(3, adapter.LastBatchLayoutOptions.AutoPageStartPage);
                Assert.AreEqual(3, adapter.LastBatchLayoutOptions.Rows.Count);

                var banner = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, new JObject
                {
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "开业大吉",
                            ["direction"] = "horizontal",
                            ["clothColor"] = "#FF0000",
                            ["textColor"] = "白色",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["ribbonWidthMm"] = 80,
                            ["quantity"] = 2,
                            ["signature"] = "某某公司",
                            ["signaturePosition"] = "right",
                            ["style"] = "default"
                        },
                        new JObject
                        {
                            ["content"] = "安全生产",
                            ["direction"] = "vertical",
                            ["clothColor"] = "蓝色",
                            ["textColor"] = "#FFFFFF",
                            ["lengthMm"] = 3000,
                            ["widthMm"] = 600,
                            ["ribbonWidthMm"] = 60,
                            ["quantity"] = 1
                        }
                    }
                }).ConfigureAwait(false);
                Assert.IsTrue(banner.Success);
                Assert.AreEqual(1, adapter.BannerBatchMakeCalls);
                Assert.IsNotNull(adapter.LastBannerBatchMakeOptions);
                Assert.AreEqual(2, adapter.LastBannerBatchMakeOptions!.Rows.Count);
                Assert.AreEqual(3, adapter.LastBannerBatchMakeOptions.TotalQuantity);
                Assert.AreEqual(5000, adapter.LastBannerBatchMakeOptions.Rows[0].LengthMm);
                Assert.AreEqual(700, adapter.LastBannerBatchMakeOptions.Rows[0].WidthMm);
                Assert.AreEqual(80, adapter.LastBannerBatchMakeOptions.Rows[0].RibbonWidthMm);
                Assert.IsTrue(adapter.LastBannerBatchMakeOptions.ConvertToCurves);
                Assert.AreEqual(3, banner.Payload.Value<int>("generated"));
                Assert.AreEqual(3, banner.Payload.Value<int>("pages"));
                Assert.IsFalse(adapter.LastBannerBatchMakeOptions.ShowNote, "未显式传入时不得把规格备注印到成品页。");
                Assert.AreEqual(10, adapter.LastBannerBatchMakeOptions.CutMarkMm);

                var bannerWithOptions = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, new JObject
                {
                    ["showNote"] = true,
                    ["cutMarkMm"] = 5,
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "开业大吉",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["quantity"] = 1,
                            ["style"] = "双行"
                        }
                    }
                }).ConfigureAwait(false);
                Assert.IsTrue(bannerWithOptions.Success);
                Assert.IsTrue(adapter.LastBannerBatchMakeOptions!.ShowNote);
                Assert.AreEqual(5, adapter.LastBannerBatchMakeOptions.CutMarkMm);
                Assert.AreEqual("double", adapter.LastBannerBatchMakeOptions.Rows[0].Style);

                var bannerBadCutMark = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, new JObject
                {
                    ["cutMarkMm"] = 500,
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "开业大吉",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["quantity"] = 1
                        }
                    }
                }).ConfigureAwait(false);
                Assert.IsFalse(bannerBadCutMark.Success);
                Assert.AreEqual(ErrorCodes.InvalidPayload, bannerBadCutMark.ErrorCode);

                var exportCallsBefore = adapter.BatchExportCalls;
                var bannerWithExport = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, new JObject
                {
                    ["exportAfterMake"] = true,
                    ["exportFormat"] = "JPG",
                    ["exportDpi"] = 150,
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "开业大吉",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["quantity"] = 2
                        }
                    }
                }).ConfigureAwait(false);
                Assert.IsTrue(bannerWithExport.Success);
                Assert.AreEqual(exportCallsBefore + 1, adapter.BatchExportCalls, "开启制作后导出时应调用一次导出。");
                Assert.IsNotNull(adapter.LastBatchExportOptions);
                Assert.AreEqual("page", adapter.LastBatchExportOptions!.Mode);
                Assert.AreEqual("JPG", adapter.LastBatchExportOptions.Format);
                Assert.AreEqual(150, adapter.LastBatchExportOptions.Dpi);
                Assert.IsTrue(adapter.LastBatchExportOptions.SeparatePages);
                Assert.AreEqual(7, adapter.LastBatchExportOptions.PageFrom, "只导出本次新增页，应从原有页之后开始。");
                Assert.AreEqual(8, adapter.LastBatchExportOptions.PageTo);
                Assert.AreEqual(1, bannerWithExport.Payload.Value<int>("exported"));

                adapter.ShapeIds = new[] { 1, 2, 3 };
                var capture = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchLayoutCaptureTemplate, new JObject()).ConfigureAwait(false);
                Assert.IsTrue(capture.Success);
                Assert.AreEqual(3, capture.Payload.Value<int>("selectionCount"));
                Assert.AreEqual(3, ((JArray)capture.Payload["templateShapeIds"]!).Count);

                adapter.ShapeIds = new[] { 1 };
                var bind = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchLayoutBindSelection, new JObject
                {
                    ["field"] = "缂栧彿",
                    ["targetType"] = "text"
                }).ConfigureAwait(false);
                Assert.IsTrue(bind.Success);
                Assert.AreEqual(1, adapter.BatchLayoutBindCalls);
                Assert.AreEqual("缂栧彿", adapter.LastBatchLayoutBindField);
                Assert.AreEqual("text", adapter.LastBatchLayoutBindTargetType);

                var availableFonts = await DispatchBusinessAsync(dispatcher, hub, Actions.FontManagerReadAvailableFonts, new JObject()).ConfigureAwait(false);
                Assert.IsTrue(availableFonts.Success);
                Assert.AreEqual(1, availableFonts.Payload.Value<int>("totalFonts"));
                Assert.AreEqual("Arial", ((JArray)availableFonts.Payload["fonts"]!)[0]!.Value<string>("displayName"));
            }
        }

        [TestMethod]
        public async Task InvalidPayloadsReturnInvalidPayloadBeforeToolWork()
        {
            var adapter = new ContractCorelDocumentAdapter(hasOpenDocument: true);

            using (var hub = new TaskCancellationHub())
            {
                var dispatcher = CreateDispatcher(adapter, hub);

                var convert = await DispatchBusinessAsync(dispatcher, hub, Actions.ConvertText, new JObject
                {
                    ["includeHidden"] = true
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, convert.ErrorCode);
                Assert.AreEqual(0, adapter.ConvertCalls);

                var center = await DispatchBusinessAsync(dispatcher, hub, Actions.CenterObjects, new JObject
                {
                    ["mode"] = "canvas"
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, center.ErrorCode);
                Assert.AreEqual(0, adapter.CenterCalls);

                var cleanup = await DispatchBusinessAsync(dispatcher, hub, Actions.CleanupRedundant, new JObject
                {
                    ["confirmed"] = false
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, cleanup.ErrorCode);
                Assert.AreEqual(0, adapter.CleanupCalls);

                var normalize = await DispatchBusinessAsync(dispatcher, hub, Actions.NormalizeSize, new JObject
                {
                    ["lockRatio"] = true
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, normalize.ErrorCode);
                Assert.AreEqual(0, adapter.NormalizeCalls);

                var export = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchExport, new JObject
                {
                    ["format"] = "XYZ"
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, export.ErrorCode);
                Assert.AreEqual(0, adapter.BatchExportCalls);

                var layout = await DispatchBusinessAsync(dispatcher, hub, Actions.BatchLayout, new JObject
                {
                    ["perRow"] = 0,
                    ["rows"] = new JArray
                    {
                        new JObject { ["编号"] = "VD-001" }
                    }
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.InvalidPayload, layout.ErrorCode);
                Assert.AreEqual(0, adapter.BatchLayoutCalls);

                foreach (var payload in new[]
                {
                    new JObject(),
                    new JObject
                    {
                        ["rows"] = new JArray
                        {
                            new JObject
                            {
                                ["content"] = "无效尺寸",
                                ["clothColor"] = "#FF0000",
                                ["textColor"] = "#FFFFFF",
                                ["lengthMm"] = 0,
                                ["widthMm"] = 700,
                                ["quantity"] = 1
                            }
                        }
                    },
                    new JObject
                    {
                        ["rows"] = new JArray
                        {
                            new JObject
                            {
                                ["content"] = "无效颜色",
                                ["clothColor"] = "荧光紫",
                                ["textColor"] = "#FFFFFF",
                                ["lengthMm"] = 5000,
                                ["widthMm"] = 700,
                                ["quantity"] = 1
                            }
                        }
                    },
                    new JObject
                    {
                        ["rows"] = new JArray
                        {
                            new JObject
                            {
                                ["content"] = "无效数量",
                                ["clothColor"] = "#FF0000",
                                ["textColor"] = "#FFFFFF",
                                ["lengthMm"] = 5000,
                                ["widthMm"] = 700,
                                ["quantity"] = 0
                            }
                        }
                    }
                })
                {
                    var banner = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, payload).ConfigureAwait(false);
                    Assert.AreEqual(ErrorCodes.InvalidPayload, banner.ErrorCode);
                }

                Assert.AreEqual(0, adapter.BannerBatchMakeCalls);
            }
        }

        [TestMethod]
        public async Task ConvertTextReportsEmptyDocumentWhileOtherSelectionToolsStillBlock()
        {
            var adapter = new ContractCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = Array.Empty<int>()
            };

            using (var hub = new TaskCancellationHub())
            {
                var dispatcher = CreateDispatcher(adapter, hub);

                var convert = await DispatchBusinessAsync(dispatcher, hub, Actions.ConvertText, new JObject
                {
                    ["range"] = ToolRange.Selection.ToString(),
                    ["includeHidden"] = false
                }).ConfigureAwait(false);
                Assert.IsFalse(convert.Success);
                Assert.AreEqual(ErrorCodes.EmptyDocument, convert.ErrorCode);
                Assert.AreEqual(1, adapter.ConvertCalls);

                var center = await DispatchBusinessAsync(dispatcher, hub, Actions.CenterObjects, new JObject
                {
                    ["mode"] = "group"
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.EmptySelection, center.ErrorCode);
                Assert.AreEqual(0, adapter.CenterCalls);

                var normalize = await DispatchBusinessAsync(dispatcher, hub, Actions.NormalizeSize, new JObject
                {
                    ["width"] = 100
                }).ConfigureAwait(false);
                Assert.AreEqual(ErrorCodes.EmptySelection, normalize.ErrorCode);
                Assert.AreEqual(0, adapter.NormalizeCalls);
            }
        }

        [TestMethod]
        public async Task BannerBatchMakeMapsAdapterFailureToComException()
        {
            var adapter = new ContractCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnBannerBatchMake = true
            };

            using (var hub = new TaskCancellationHub())
            {
                var dispatcher = CreateDispatcher(adapter, hub);
                var response = await DispatchBusinessAsync(dispatcher, hub, Actions.BannerBatchMake, new JObject
                {
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "测试横幅",
                            ["clothColor"] = "#FF0000",
                            ["textColor"] = "#FFFFFF",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["quantity"] = 1
                        }
                    }
                }).ConfigureAwait(false);

                Assert.IsFalse(response.Success);
                Assert.AreEqual(ErrorCodes.ComException, response.ErrorCode);
                Assert.AreEqual(1, adapter.BannerBatchMakeCalls);
            }
        }

        [TestMethod]
        public async Task CancelCurrentTaskCanRunWhileStateIsBusy()
        {
            using (var hub = new TaskCancellationHub())
            {
                hub.ResetForNewTask(TimeSpan.FromSeconds(30));
                var stateMachine = CreateReadyStateMachine();
                Assert.IsTrue(stateMachine.TryEnterBusy());
                var dispatcher = CreateDispatcher(new NullCorelDocumentAdapter(), hub, stateMachine);

                var response = await dispatcher.DispatchAsync(new RequestDto
                {
                    RequestId = "cancel-1",
                    Action = Actions.CancelCurrentTask,
                    Payload = new JObject()
                }, CancellationToken.None).ConfigureAwait(false);

                Assert.IsTrue(response.Success);
                Assert.IsTrue(response.Payload.Value<bool>("cancelled"));
                Assert.IsTrue(hub.CurrentToken.IsCancellationRequested);
                Assert.AreEqual(PluginState.Busy, stateMachine.Current);
            }
        }

        [TestMethod]
        public async Task CancelledBusinessTokenReturnsTaskCancelledThroughDispatcher()
        {
            var adapter = new ContractCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowWhenTokenCancelled = true
            };

            using (var hub = new TaskCancellationHub())
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                var stateMachine = CreateReadyStateMachine();
                var dispatcher = CreateDispatcher(adapter, hub, stateMachine);

                var response = await dispatcher.DispatchAsync(
                    new RequestDto
                    {
                        RequestId = "cancelled-business-1",
                        Action = Actions.CenterObjects,
                        Payload = new JObject { ["mode"] = "group" }
                    },
                    () => cancelled.Token,
                    CancellationToken.None).ConfigureAwait(false);

                Assert.IsFalse(response.Success);
                Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
                Assert.AreEqual(PluginState.Ready, stateMachine.Current);
            }
        }

        private static IReadOnlyList<(string Action, JObject Payload)> CreateNativeWindowPayloads()
        {
            return new[]
            {
                (Actions.ConvertText, new JObject
                {
                    ["range"] = ToolRange.Selection.ToString(),
                    ["includeHidden"] = false,
                    ["includeText"] = true,
                    ["includeOutline"] = false,
                    ["includeShape"] = true
                }),
                (Actions.CenterObjects, new JObject
                {
                    ["mode"] = "group"
                }),
                (Actions.CleanupRedundant, new JObject
                {
                    ["confirmed"] = true
                }),
                (Actions.NormalizeSize, new JObject
                {
                    ["width"] = 100,
                    ["height"] = 100,
                    ["outlineWidth"] = 0.2,
                    ["lockRatio"] = true
                }),
                (Actions.BatchExport, new JObject
                {
                    ["mode"] = "page",
                    ["range"] = ToolRange.Document.ToString(),
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-Contract-Export"),
                    ["openFolderAfterExport"] = false
                }),
                (Actions.BatchLayout, new JObject
                {
                    ["perRow"] = 3,
                    ["pageMargin"] = 2,
                    ["horizontalSpacing"] = 3,
                    ["verticalSpacing"] = 2,
                    ["rows"] = new JArray
                    {
                        new JObject { ["编号"] = "VD-001", ["姓名"] = "张三" }
                    }
                }),
                (Actions.BannerBatchMake, new JObject
                {
                    ["rows"] = new JArray
                    {
                        new JObject
                        {
                            ["content"] = "样例横幅",
                            ["direction"] = "horizontal",
                            ["clothColor"] = "#FF0000",
                            ["textColor"] = "#FFFFFF",
                            ["lengthMm"] = 5000,
                            ["widthMm"] = 700,
                            ["ribbonWidthMm"] = 80,
                            ["quantity"] = 1
                        }
                    }
                })
            };
        }

        private static BridgeDispatcher CreateDispatcher(ICorelDocumentAdapter adapter, TaskCancellationHub hub, PluginStateMachine? stateMachine = null)
        {
            var machine = stateMachine ?? CreateReadyStateMachine();
            var cloudGate = new PermissiveCloudGate();
            var factory = new CoreServiceFactory(
                adapter,
                machine,
                hub,
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());
            return new BridgeDispatcher(factory.CreateCommands(cloudGate), machine, new MemoryLogger(), cloudGate);
        }

        private static PluginStateMachine CreateReadyStateMachine()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            stateMachine.TransitionTo(PluginState.Ready);
            return stateMachine;
        }

        private static Task<ResponseDto> DispatchBusinessAsync(BridgeDispatcher dispatcher, TaskCancellationHub hub, string action, JObject payload)
        {
            return dispatcher.DispatchAsync(
                new RequestDto
                {
                    RequestId = action + "-contract",
                    Action = action,
                    Payload = payload
                },
                () => hub.ResetForNewTask(TimeSpan.FromSeconds(5)),
                CancellationToken.None);
        }

        private sealed class ContractCorelDocumentAdapter : ICorelDocumentAdapter
        {
            public ContractCorelDocumentAdapter(bool hasOpenDocument)
            {
                HasOpenDocument = hasOpenDocument;
            }

            public bool HasOpenDocument { get; }
            public IReadOnlyList<int> ShapeIds { get; set; } = new[] { 1, 2, 3 };
            public bool CanResolveSnapshot { get; set; } = true;
            public bool ThrowWhenTokenCancelled { get; set; }
            public bool ThrowOnBannerBatchMake { get; set; }
            public IReadOnlyList<CorelShapeSnapshot> ShapeSnapshots { get; set; } = new[]
            {
                new CorelShapeSnapshot(1, false, false, isText: true)
            };
            public int ConvertCalls { get; private set; }
            public int CenterCalls { get; private set; }
            public int CleanupCalls { get; private set; }
            public int NormalizeCalls { get; private set; }
            public int BatchExportCalls { get; private set; }
            public int BatchLayoutCalls { get; private set; }
            public int BannerBatchMakeCalls { get; private set; }
            public int BatchLayoutBindCalls { get; private set; }
            public int FontReadCalls { get; private set; }
            public int FontReadSelectionTextCalls { get; private set; }
            public int FontApplyCalls { get; private set; }
            public ToolRange LastConvertRange { get; private set; }
            public bool LastIncludeHidden { get; private set; }
            public ConvertTextOptions? LastConvertOptions { get; private set; }
            public string? LastCenterMode { get; private set; }
            public NormalizeSizeOptions? LastNormalizeOptions { get; private set; }
            public BatchExportOptions? LastBatchExportOptions { get; private set; }
            public BatchLayoutOptions? LastBatchLayoutOptions { get; private set; }
            public BannerBatchMakeOptions? LastBannerBatchMakeOptions { get; private set; }
            public string? LastBatchLayoutBindField { get; private set; }
            public string? LastBatchLayoutBindTargetType { get; private set; }
            public FontManagerApplyOptions? LastFontApplyOptions { get; private set; }

            public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new SelectionSnapshot(ShapeIds));
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(ShapeSnapshots);
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(ShapeSnapshots);
            }

            public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(CanResolveSnapshot && selectionSnapshot.ShapeIds.Count > 0);
            }

            public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
            {
                ThrowIfRequested(token);
                ConvertCalls++;
                LastConvertRange = range;
                LastIncludeHidden = options.IncludeHidden;
                LastConvertOptions = options;
                var result = new ConvertTextResult(ShapeIds.Count, 0, ShapeIds.Count, ShapeIds.Count, 0, 0);
                progress(result);
                return Task.FromResult(result);
            }

            public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
            {
                ThrowIfRequested(token);
                CenterCalls++;
                LastCenterMode = mode;
                return Task.FromResult(selectionSnapshot.ShapeIds.Count);
            }

            public Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token)
            {
                ThrowIfRequested(token);
                NormalizeCalls++;
                LastNormalizeOptions = options;
                return Task.FromResult(selectionSnapshot.ShapeIds.Count);
            }

            public Task<int> CleanupRedundantAsync(CancellationToken token)
            {
                ThrowIfRequested(token);
                CleanupCalls++;
                return Task.FromResult(2);
            }

            public Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new BatchExportDocumentInfo(
                    "Contract.cdr",
                    "Contract",
                    System.IO.Path.GetTempPath(),
                    8));
            }

            public Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token)
            {
                ThrowIfRequested(token);
                BatchExportCalls++;
                LastBatchExportOptions = options;
                IReadOnlyList<string> files = new[] { System.IO.Path.Combine(options.OutputFolder, "contract-export.pdf") };
                progress(files.Count, files.Count, files[0]);
                return Task.FromResult(new BatchExportResult(files.Count, options.OutputFolder, files));
            }

            public Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token)
            {
                ThrowIfRequested(token);
                BatchLayoutCalls++;
                LastBatchLayoutOptions = options;
                progress(new BatchLayoutProgress(options.Rows.Count, options.Rows.Count, 1));
                return Task.FromResult(new BatchLayoutResult(options.Rows.Count, options.Rows.Count, 1));
            }

            public Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token)
            {
                ThrowIfRequested(token);
                BannerBatchMakeCalls++;
                LastBannerBatchMakeOptions = options;
                if (ThrowOnBannerBatchMake)
                {
                    throw new InvalidOperationException("banner adapter failure");
                }

                progress(new BannerBatchMakeProgress(options.TotalQuantity, options.TotalQuantity, options.TotalQuantity));
                return Task.FromResult(new BannerBatchMakeResult(options.TotalQuantity, options.Rows.Count, options.TotalQuantity));
            }

            public Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token)
            {
                ThrowIfRequested(token);
                BatchLayoutBindCalls++;
                LastBatchLayoutBindField = field;
                LastBatchLayoutBindTargetType = targetType;
                return Task.CompletedTask;
            }

            public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                ThrowIfRequested(token);
                FontReadCalls++;
                IReadOnlyList<FontManagerDocumentFont> fonts = new[]
                {
                    new FontManagerDocumentFont("Arial", 2, new[] { 1 })
                };
                return Task.FromResult(fonts);
            }

            public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
            {
                ThrowIfRequested(token);
                IReadOnlyList<FontManagerAvailableFont> fonts = new[]
                {
                    new FontManagerAvailableFont("Arial", "Arial", string.Empty)
                };
                return Task.FromResult(fonts);
            }

            public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                ThrowIfRequested(token);
                FontReadSelectionTextCalls++;
                return Task.FromResult("Contract text");
            }

            public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                ThrowIfRequested(token);
                FontApplyCalls++;
                LastFontApplyOptions = options;
                return Task.FromResult(new FontManagerApplyResult(1, 1));
            }

            public Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new FontManagerCreateDocumentFontListResult(1, fonts.Count));
            }

            public Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new SmartTranslateApplyResult(1, 1));
            }

            public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new SmartTranslateInsertResult(1));
            }

            public Task<SmartTranslateInsertResult> InsertRecognizedTextLayoutAsync(IReadOnlyList<SmartTranslateOcrTextLine> lines, SelectionSnapshot selectionSnapshot, int imageWidth, int imageHeight, double selectionLeft, double selectionTop, double selectionWidth, double selectionHeight, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new SmartTranslateInsertResult(0));
            }

            public Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                ThrowIfRequested(token);
                return Task.FromResult(new SmartTranslateCaptureResult(string.Empty, string.Empty));
            }

            private void ThrowIfRequested(CancellationToken token)
            {
                if (ThrowWhenTokenCancelled)
                {
                    token.ThrowIfCancellationRequested();
                }
            }
        }
    }
}
