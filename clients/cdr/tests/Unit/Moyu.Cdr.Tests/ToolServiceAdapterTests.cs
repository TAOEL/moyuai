using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Tools.Center;
using Moyu.Cdr.Core.Tools.Cleanup;
using Moyu.Cdr.Core.Tools.ConvertText;
using Moyu.Cdr.Core.Tools.Export;
using Moyu.Cdr.Core.Tools.Layout;
using Moyu.Cdr.Core.Tools.Normalize;
using Moyu.Cdr.Core.Tools.SmartTranslate;
using Moyu.Cdr.Core.Tools.Runtime;
using Moyu.Cdr.Core.Validators;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ToolServiceAdapterTests
    {
        [TestMethod]
        public async Task ConvertTextUsesDocumentAdapterAndReturnsCounts()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-1",
                Action = Actions.ConvertText,
                Payload = new JObject
                {
                    ["range"] = "Selection",
                    ["includeHidden"] = false,
                    ["includeText"] = true,
                    ["includeOutline"] = false,
                    ["includeShape"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(2, response.Payload.Value<int>("converted"));
            Assert.AreEqual(1, response.Payload.Value<int>("skipped"));
            Assert.AreEqual(3, response.Payload.Value<int>("total"));
            Assert.AreEqual(1, response.Payload.Value<int>("textCount"));
            Assert.AreEqual(1, response.Payload.Value<int>("outlineCount"));
            Assert.AreEqual(0, response.Payload.Value<int>("shapeCount"));
            Assert.AreEqual(1, adapter.ConvertCalls);
            Assert.IsNotNull(adapter.LastConvertOptions);
            Assert.IsFalse(adapter.LastConvertOptions.IncludeHidden);
            Assert.IsTrue(adapter.LastConvertOptions.IncludeText);
            Assert.IsFalse(adapter.LastConvertOptions.IncludeOutline);
            Assert.IsTrue(adapter.LastConvertOptions.IncludeShape);
            Assert.IsNotNull(adapter.LastConvertSelectionSnapshot);
            Assert.AreEqual(3, adapter.LastConvertSelectionSnapshot.ShapeIds.Count);
        }

        [TestMethod]
        public async Task ConvertTextPassesDocumentRangeToAdapter()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-document",
                Action = Actions.ConvertText,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Document.ToString(),
                    ["includeHidden"] = false,
                    ["includeText"] = true,
                    ["includeOutline"] = true,
                    ["includeShape"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(ToolRange.Document, adapter.LastConvertRange);
            Assert.IsNull(adapter.LastConvertSelectionSnapshot);
        }

        [TestMethod]
        public async Task DetectConvertTextReturnsReadyWithTargetCounts()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true),
                    new CorelShapeSnapshot(2, false, false, hasOutline: true),
                    new CorelShapeSnapshot(3, false, false, isPresetShape: true)
                }
            };
            var service = new DetectConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "detect-1",
                Action = Actions.DetectConvertText,
                Payload = new JObject
                {
                    ["range"] = "CurrentPage",
                    ["includeText"] = true,
                    ["includeOutline"] = true,
                    ["includeShape"] = false
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Ready.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(2, response.Payload.Value<int>("targetCount"));
            Assert.AreEqual(1, response.Payload.Value<int>("textCount"));
            Assert.AreEqual(1, response.Payload.Value<int>("outlineCount"));
            Assert.AreEqual(1, response.Payload.Value<int>("shapeCount"));
        }

        [TestMethod]
        public async Task DetectConvertTextPassesDocumentRangeToAdapter()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true)
                }
            };
            var service = new DetectConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "detect-document",
                Action = Actions.DetectConvertText,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Document.ToString(),
                    ["includeText"] = true,
                    ["includeOutline"] = true,
                    ["includeShape"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Ready.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ToolRange.Document, adapter.LastSnapshotRange);
            Assert.IsNull(adapter.LastSnapshotSelectionSnapshot);
        }

        [TestMethod]
        public async Task DetectConvertTextReturnsNoTargetObjectWhenSelectedTypesHaveNoMatches()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true)
                }
            };
            var service = new DetectConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "detect-2",
                Action = Actions.DetectConvertText,
                Payload = new JObject
                {
                    ["range"] = "CurrentPage",
                    ["includeText"] = false,
                    ["includeOutline"] = true,
                    ["includeShape"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoTargetObject.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(0, response.Payload.Value<int>("targetCount"));
        }

        [TestMethod]
        public async Task DetectConvertTextReturnsEmptyDocumentWhenDocumentHasNoShapes()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = Array.Empty<CorelShapeSnapshot>()
            };
            var service = new DetectConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "detect-empty-document",
                Action = Actions.DetectConvertText,
                Payload = new JObject
                {
                    ["range"] = "CurrentPage",
                    ["includeText"] = true,
                    ["includeOutline"] = true,
                    ["includeShape"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.EmptyDocument.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.EmptyDocument, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task DetectConvertTextReturnsNoDocument()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new DetectConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "detect-3",
                Action = Actions.DetectConvertText,
                Payload = new JObject { ["range"] = "Selection" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoDocument.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.NoDocument, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task ConvertTextReturnsNoDocumentBeforeCallingAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-2",
                Action = Actions.ConvertText,
                Payload = new JObject { ["range"] = "Selection" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode);
            Assert.AreEqual(0, adapter.ConvertCalls);
        }

        [TestMethod]
        public async Task ConvertTextFallsBackToLiveSelectionWhenSnapshotCannotResolve()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                CanResolveSnapshot = false
            };
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-3",
                Action = Actions.ConvertText,
                Payload = new JObject { ["range"] = "Selection" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.ConvertCalls);
            Assert.AreEqual(ToolRange.Selection, adapter.LastConvertRange);
            Assert.IsNull(adapter.LastConvertSelectionSnapshot);
        }

        [TestMethod]
        public async Task AdapterCanReportSnapshotResolution()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var canResolve = await adapter.CanResolveSelectionSnapshotAsync(new SelectionSnapshot(new[] { 10 }), CancellationToken.None);
            var cannotResolve = await adapter.CanResolveSelectionSnapshotAsync(new SelectionSnapshot(Array.Empty<int>()), CancellationToken.None);

            Assert.IsTrue(canResolve);
            Assert.IsFalse(cannotResolve);
        }

        [TestMethod]
        public async Task ConvertTextRejectsWhenAllConvertTypesDisabled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-types-1",
                Action = Actions.ConvertText,
                Payload = new JObject
                {
                    ["range"] = "Selection",
                    ["includeText"] = false,
                    ["includeOutline"] = false,
                    ["includeShape"] = false
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.ConvertCalls);
        }

        [TestMethod]
        public async Task ConvertTextReturnsEmptyDocumentWhenAdapterProcessesNoObjects()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ConvertResult = new ConvertTextResult(0, 0, 0, 0, 0, 0)
            };
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-empty-document",
                Action = Actions.ConvertText,
                Payload = new JObject { ["range"] = "CurrentPage" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptyDocument, response.ErrorCode);
            Assert.AreEqual(1, adapter.ConvertCalls);
        }

        [TestMethod]
        public async Task ConvertTextPublishesProgressAndCompletedEvents()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                eventBus,
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-4",
                Action = Actions.ConvertText,
                Payload = new JObject { ["range"] = "Selection" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(EventTypes.TaskProgress, events[0].Event);
            Assert.AreEqual(EventTypes.TaskCompleted, events[1].Event);
            Assert.AreEqual(Actions.ConvertText, events[1].Payload.Value<string>("action"));
            Assert.AreEqual(2, events[1].Payload.Value<int>("converted"));
        }

        [TestMethod]
        public async Task ConvertTextPublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnConvert = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new ConvertTextService(
                adapter,
                new SelectionSnapshotService(adapter),
                new ToolRequestValidator(),
                eventBus,
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "convert-5",
                Action = Actions.ConvertText,
                Payload = new JObject { ["range"] = "Selection" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task NormalizeSizeAllowsOutlineOnlyAndPublishesCompletedEvent()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new NormalizeSizeService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "normalize-1",
                Action = Actions.NormalizeSize,
                Payload = new JObject
                {
                    ["outlineWidth"] = 0.2,
                    ["lockRatio"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(3, response.Payload.Value<int>("normalized"));
            Assert.AreEqual(1, adapter.NormalizeCalls);
            Assert.IsNull(adapter.LastNormalizeOptions!.Width);
            Assert.AreEqual(0.2, adapter.LastNormalizeOptions.OutlineWidth);
            Assert.IsTrue(adapter.LastNormalizeOptions.LockRatio);
            Assert.AreEqual(EventTypes.TaskCompleted, events[0].Event);
            Assert.AreEqual(Actions.NormalizeSize, events[0].Payload.Value<string>("action"));
        }

        [TestMethod]
        public async Task NormalizeSizeRejectsInvalidNumericPayloadBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new NormalizeSizeService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "normalize-2",
                Action = Actions.NormalizeSize,
                Payload = new JObject
                {
                    ["width"] = -10,
                    ["height"] = 20
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.NormalizeCalls);
        }

        [TestMethod]
        public async Task NormalizeSizeReturnsEmptySelectionWhenSnapshotCannotResolve()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                CanResolveSnapshot = false
            };
            var service = new NormalizeSizeService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "normalize-3",
                Action = Actions.NormalizeSize,
                Payload = new JObject { ["width"] = 10 }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.NormalizeCalls);
        }

        [TestMethod]
        public async Task NormalizeSizePublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnNormalize = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new NormalizeSizeService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "normalize-4",
                Action = Actions.NormalizeSize,
                Payload = new JObject { ["width"] = 10 }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task CenterObjectsPublishesCompletedEvent()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-1",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "individual" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(3, response.Payload.Value<int>("centered"));
            Assert.AreEqual(1, adapter.CenterCalls);
            Assert.AreEqual("individual", adapter.LastCenterMode);
            Assert.AreEqual(EventTypes.TaskCompleted, events[0].Event);
            Assert.AreEqual(Actions.CenterObjects, events[0].Payload.Value<string>("action"));
        }

        [TestMethod]
        public async Task CenterObjectsAcceptsPageModeForSingleShape()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 42 }
            };
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-page-1",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "page" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, response.Payload.Value<int>("centered"));
            Assert.AreEqual(1, adapter.CenterCalls);
            Assert.AreEqual("page", adapter.LastCenterMode);
        }

        [TestMethod]
        public async Task CenterObjectsRejectsPageModeForMultipleShapesBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-page-2",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "page" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.CenterCalls);
        }

        [TestMethod]
        public async Task CenterObjectsRejectsInvalidModeBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-2",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "canvas" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.CenterCalls);
        }

        [TestMethod]
        public async Task CenterObjectsReturnsEmptySelectionWhenSnapshotCannotResolve()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                CanResolveSnapshot = false
            };
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-3",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "group" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.CenterCalls);
        }

        [TestMethod]
        public async Task CenterObjectsPublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnCenter = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new CenterObjectsService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "center-4",
                Action = Actions.CenterObjects,
                Payload = new JObject { ["mode"] = "group" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task CleanupRedundantRequiresConfirmationBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new CleanupRedundantService(adapter, new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "cleanup-1",
                Action = Actions.CleanupRedundant,
                Payload = new JObject { ["confirmed"] = false }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.CleanupCalls);
        }

        [TestMethod]
        public async Task CleanupRedundantPublishesCompletedEvent()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                CleanupRemoved = 4
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new CleanupRedundantService(adapter, eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "cleanup-2",
                Action = Actions.CleanupRedundant,
                Payload = new JObject { ["confirmed"] = true }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(4, response.Payload.Value<int>("removed"));
            Assert.AreEqual(1, adapter.CleanupCalls);
            Assert.AreEqual(EventTypes.TaskCompleted, events[0].Event);
            Assert.AreEqual(Actions.CleanupRedundant, events[0].Payload.Value<string>("action"));
            Assert.AreEqual(4, events[0].Payload.Value<int>("removed"));
        }

        [TestMethod]
        public async Task CleanupRedundantPublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnCleanup = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new CleanupRedundantService(adapter, eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "cleanup-3",
                Action = Actions.CleanupRedundant,
                Payload = new JObject { ["confirmed"] = true }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task CleanupRedundantPublishesFailedEventWhenComFails()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnCleanup = new InvalidOperationException("COM failed.")
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new CleanupRedundantService(adapter, eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "cleanup-4",
                Action = Actions.CleanupRedundant,
                Payload = new JObject { ["confirmed"] = true }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.ComException, response.ErrorCode);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.ComException, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task BatchExportReturnsNoDocumentBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-1",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test")
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportRejectsUnsupportedFormatBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-2",
                Action = Actions.BatchExport,
                Payload = new JObject { ["format"] = "XYZ" }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportPassesOptionsToAdapterAndPublishesCompletedEvent()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());
            var outputFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-3",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["range"] = ToolRange.Document.ToString(),
                    ["format"] = "PNG",
                    ["outputFolder"] = outputFolder,
                    ["pageFrom"] = 1,
                    ["pageTo"] = 2,
                    ["separatePages"] = true,
                    ["openFolderAfterExport"] = false,
                    ["customer"] = "ACME",
                    ["craft"] = "UV"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.AreEqual(ToolRange.Document, adapter.LastBatchExportOptions!.Range);
            Assert.AreEqual("PNG", adapter.LastBatchExportOptions.Format);
            Assert.AreEqual(outputFolder, adapter.LastBatchExportOptions.OutputFolder);
            Assert.IsTrue(adapter.LastBatchExportOptions.SeparatePages);
            Assert.IsTrue(adapter.LastBatchExportOptions.OpenFolderAfterExport == false);
            Assert.AreEqual(2, response.Payload.Value<int>("exported"));
            Assert.AreEqual(EventTypes.TaskProgress, events[0].Event);
            Assert.AreEqual(EventTypes.TaskCompleted, events[1].Event);
            Assert.AreEqual(Actions.BatchExport, events[1].Payload.Value<string>("action"));
        }

        [TestMethod]
        public async Task BatchExportDefaultsToPngAndTransparentBackground()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var openedFolders = new List<string>();
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger(), openedFolders.Add);
            var outputFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Defaults");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-defaults",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = outputFolder
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("PNG", adapter.LastBatchExportOptions!.Format);
            Assert.IsTrue(adapter.LastBatchExportOptions.TransparentBackground);
            Assert.IsTrue(adapter.LastBatchExportOptions.OpenFolderAfterExport);
            CollectionAssert.AreEqual(new[] { "sequence" }, adapter.LastBatchExportOptions.NamingParts.ToArray());
            Assert.AreEqual(1, openedFolders.Count);
        }

        [TestMethod]
        public async Task BatchExportKeepsExplicitEmptyNamingPartsForSequenceFallback()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var outputFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-EmptyNaming");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-empty-naming",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = outputFolder,
                    ["openFolderAfterExport"] = false,
                    ["namingParts"] = new JArray()
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.AreEqual(0, adapter.LastBatchExportOptions!.NamingParts.Count);
        }

        [TestMethod]
        public async Task BatchExportOpenFolderRunsForRepeatedOutputFolder()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var openedFolders = new List<string>();
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger(), openedFolders.Add);
            var baseFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-OpenFolder-Dedupe");
            var sameFolderWithTrailingSlash = baseFolder + System.IO.Path.DirectorySeparatorChar;
            var anotherFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-OpenFolder-Another");

            var firstResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-open-folder-1",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = baseFolder,
                    ["openFolderAfterExport"] = true
                }
            }, CancellationToken.None);
            var secondResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-open-folder-2",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = sameFolderWithTrailingSlash,
                    ["openFolderAfterExport"] = true
                }
            }, CancellationToken.None);
            var thirdResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-open-folder-3",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = anotherFolder,
                    ["openFolderAfterExport"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(firstResponse.Success);
            Assert.IsTrue(secondResponse.Success);
            Assert.IsTrue(thirdResponse.Success);
            Assert.AreEqual(3, openedFolders.Count);
            Assert.AreEqual(System.IO.Path.GetFullPath(baseFolder), openedFolders[0]);
            Assert.AreEqual(System.IO.Path.GetFullPath(baseFolder), openedFolders[1]);
            Assert.AreEqual(System.IO.Path.GetFullPath(anotherFolder), openedFolders[2]);
        }

        [TestMethod]
        public async Task BatchExportReadDocumentInfoReturnsDocumentFields()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ReadDocumentInfoAsync(new RequestDto
            {
                RequestId = "export-info",
                Action = Actions.BatchExportReadDocumentInfo,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("Demo", response.Payload.Value<string>("documentNameWithoutExtension"));
            Assert.IsFalse(string.IsNullOrWhiteSpace(response.Payload.Value<string>("documentDirectory")));
            Assert.AreEqual(12, response.Payload.Value<int>("pageCount"));
        }

        [TestMethod]
        public async Task BatchExportRejectsInvalidPageRangeBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-invalid-range",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["pageFrom"] = 8,
                    ["pageTo"] = 2
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportRejectsUnsupportedPageNumberValuesBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var outputFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test");

            var zeroResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-page-zero",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = outputFolder,
                    ["pageFrom"] = 0,
                    ["pageTo"] = 1
                }
            }, CancellationToken.None);
            var tooLargeResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-page-large",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = outputFolder,
                    ["pageFrom"] = 1,
                    ["pageTo"] = 1000
                }
            }, CancellationToken.None);
            var decimalResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-page-decimal",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = outputFolder,
                    ["pageFrom"] = "1.5",
                    ["pageTo"] = 2
                }
            }, CancellationToken.None);

            Assert.IsFalse(zeroResponse.Success);
            Assert.IsFalse(tooLargeResponse.Success);
            Assert.IsFalse(decimalResponse.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, zeroResponse.ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidPayload, tooLargeResponse.ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidPayload, decimalResponse.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportRejectsInvalidDpiBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var outputFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test");

            var zeroResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-dpi-zero",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = outputFolder,
                    ["dpi"] = 0
                }
            }, CancellationToken.None);
            var tooLargeResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-dpi-large",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = outputFolder,
                    ["dpi"] = 100000
                }
            }, CancellationToken.None);
            var decimalResponse = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-dpi-decimal",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = outputFolder,
                    ["dpi"] = "96.5"
                }
            }, CancellationToken.None);

            Assert.IsFalse(zeroResponse.Success);
            Assert.IsFalse(tooLargeResponse.Success);
            Assert.IsFalse(decimalResponse.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, zeroResponse.ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidPayload, tooLargeResponse.ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidPayload, decimalResponse.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportAcceptsFiveDigitDpiAndScaleUnit()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-dpi-scale",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["range"] = "Document",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["openFolderAfterExport"] = false,
                    ["dpi"] = 12000,
                    ["scale"] = "200",
                    ["scaleUnit"] = "%"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.AreEqual(12000, adapter.LastBatchExportOptions!.Dpi);
            Assert.AreEqual("200%", adapter.LastBatchExportOptions.Scale);
            Assert.AreEqual("%", adapter.LastBatchExportOptions.ScaleUnit);
            Assert.AreEqual(2d, adapter.LastBatchExportOptions.ScaleFactor, 0.001);
        }

        [TestMethod]
        public async Task BatchExportAcceptsDecimalScaleStep()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-scale-decimal",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["openFolderAfterExport"] = false,
                    ["scale"] = "1.5",
                    ["scaleUnit"] = "x"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.AreEqual("1.5x", adapter.LastBatchExportOptions!.Scale);
            Assert.AreEqual(1.5d, adapter.LastBatchExportOptions.ScaleFactor, 0.001);
        }

        [TestMethod]
        public async Task BatchExportPreservesPixelSpecUnit()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-spec-px",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["openFolderAfterExport"] = false,
                    ["unit"] = "px",
                    ["namingParts"] = new JArray("spec", "sequence")
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.AreEqual("px", adapter.LastBatchExportOptions!.Unit);
            CollectionAssert.AreEqual(new[] { "spec", "sequence" }, adapter.LastBatchExportOptions.NamingParts.ToArray());
        }

        [TestMethod]
        public async Task BatchExportIgnoresDeprecatedIncludeBleedPayload()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-ignore-bleed",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["openFolderAfterExport"] = false,
                    ["includeBleed"] = true
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.IsNotNull(adapter.LastBatchExportOptions);
            Assert.IsFalse(adapter.LastBatchExportOptions!.IncludeBleed);
        }

        [TestMethod]
        public async Task BatchExportRejectsInvalidScaleBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-scale-invalid",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["scale"] = "0",
                    ["scaleUnit"] = "x"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportRejectsInvalidCraftBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-craft-invalid",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["mode"] = "page",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test"),
                    ["craft"] = "UV/印刷"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchExportCalls);
        }

        [TestMethod]
        public async Task BatchExportPublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnBatchExport = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-cancelled",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test")
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task BatchExportPublishesFailedEventWhenComFails()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnBatchExport = new InvalidOperationException("COM export failed")
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new BatchExportService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "export-com-failed",
                Action = Actions.BatchExport,
                Payload = new JObject
                {
                    ["format"] = "PDF",
                    ["outputFolder"] = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-BatchExport-Test")
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.ComException, response.ErrorCode);
            Assert.AreEqual(1, adapter.BatchExportCalls);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.ComException, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task BatchLayoutReturnsNoDocumentBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-1",
                Action = Actions.BatchLayout,
                Payload = CreateBatchLayoutPayload()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutReturnsNoDocumentBeforePayloadValidation()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-no-document-priority",
                Action = Actions.BatchLayout,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
            Assert.IsNull(adapter.LastSnapshotRange);
        }

        [TestMethod]
        public async Task BatchLayoutReturnsEmptyDocumentBeforePayloadValidation()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = Array.Empty<CorelShapeSnapshot>()
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-empty-document-priority",
                Action = Actions.BatchLayout,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptyDocument, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
            Assert.AreEqual(ToolRange.Document, adapter.LastSnapshotRange);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsInvalidPayloadBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["perRow"] = 0;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-invalid",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsEmptySelectionBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = Array.Empty<int>()
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload.Remove("templateShapeIds");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-empty-selection",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsUnresolvableSelectionBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                CanResolveSnapshot = false
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-unresolvable-selection",
                Action = Actions.BatchLayout,
                Payload = CreateBatchLayoutPayload()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsInvalidAutoPageStartPageBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 90, 91, 92 }
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["autoPageStartPage"] = 0;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-invalid-start-page",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutDefaultsAutoPageStartPageToSecondPageWhenMissing()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 90, 91, 92 }
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload.Remove("autoPageStartPage");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-default-start-page",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(2, adapter.LastBatchLayoutOptions!.AutoPageStartPage);
        }

        [TestMethod]
        public async Task BatchLayoutUsesZeroSpacingAndAutoPageOffDefaultsWhenMissing()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload.Remove("pageMargin");
            payload.Remove("horizontalSpacing");
            payload.Remove("verticalSpacing");
            payload.Remove("autoPage");

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-zero-spacing-defaults",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(0, adapter.LastBatchLayoutOptions!.PageMargin);
            Assert.AreEqual(0, adapter.LastBatchLayoutOptions.HorizontalSpacing);
            Assert.AreEqual(0, adapter.LastBatchLayoutOptions.VerticalSpacing);
            Assert.IsFalse(adapter.LastBatchLayoutOptions.AutoPage);
        }

        [TestMethod]
        public async Task BatchLayoutSkipFirstRowDoesNotSkipPreviewRowsDuringExecution()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["skipFirstRow"] = true;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-skip-first-row",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutCalls);
            Assert.IsTrue(adapter.LastBatchLayoutOptions!.SkipFirstRow);
            Assert.AreEqual(3, adapter.LastBatchLayoutOptions.Rows.Count);
            Assert.AreEqual("VD-001", adapter.LastBatchLayoutOptions.Rows[0]["编号"]);
        }

        [TestMethod]
        public async Task BatchLayoutWithoutSkipFirstRowUsesFirstDataRowForTemplateBody()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["skipFirstRow"] = false;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-without-skip-first-row",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutCalls);
            Assert.AreEqual(3, adapter.LastBatchLayoutOptions!.Rows.Count);
            Assert.AreEqual("VD-001", adapter.LastBatchLayoutOptions.Rows[0]["编号"]);
        }

        [TestMethod]
        public async Task BatchLayoutAcceptsSinglePreviewRowWhenSkipFirstRowIsTrue()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["skipFirstRow"] = true;
            payload["rows"] = new JArray
            {
                new JObject { ["编号"] = "VD-001", ["姓名"] = "张三" }
            };

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-skip-first-row-no-data",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutCalls);
            Assert.AreEqual(1, adapter.LastBatchLayoutOptions!.Rows.Count);
            Assert.AreEqual("VD-001", adapter.LastBatchLayoutOptions.Rows[0]["编号"]);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsBindingOutsideTemplateBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1, 2, 3 }
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["bindings"] = new JArray
            {
                new JObject { ["field"] = "编号", ["targetType"] = "text", ["shapeIds"] = new JArray(99) }
            };

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-binding-outside-template",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsDuplicateShapeBindingBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1, 2, 3 }
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["bindings"] = new JArray
            {
                new JObject { ["field"] = "编号", ["targetType"] = "text", ["shapeIds"] = new JArray(1) },
                new JObject { ["field"] = "姓名", ["targetType"] = "text", ["shapeIds"] = new JArray(1) }
            };

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-duplicate-shape-binding",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
        }

        [TestMethod]
        public async Task BatchLayoutRejectsMissingLocalImagePathBeforeAdapterWork()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1, 2, 3 }
            };
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            var missingPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Moyu.Cdr-missing-" + Guid.NewGuid().ToString("N") + ".jpg");
            ((JObject)((JArray)payload["rows"]!)[0]!)!["姓名"] = missingPath;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-missing-image-path",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("图片路径不存在。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutCalls);
            var missing = (JArray)response.Payload["missingImagePaths"]!;
            Assert.AreEqual(1, missing.Count);
            Assert.AreEqual(1, missing[0]!.Value<int>("rowIndex"));
            Assert.AreEqual("姓名", missing[0]!.Value<string>("field"));
            Assert.AreEqual(missingPath, missing[0]!.Value<string>("path"));
        }

        [TestMethod]
        public async Task BatchLayoutPassesOptionsToAdapterAndPublishesProgressAndCompletedEvents()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-2",
                Action = Actions.BatchLayout,
                Payload = CreateBatchLayoutPayload()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutCalls);
            Assert.IsNotNull(adapter.LastBatchLayoutOptions);
            Assert.AreEqual(3, adapter.LastBatchLayoutOptions!.PerRow);
            Assert.AreEqual(2, adapter.LastBatchLayoutOptions.AutoPageStartPage);
            Assert.IsTrue(adapter.LastBatchLayoutOptions.GroupLayouts);
            Assert.AreEqual(3, adapter.LastBatchLayoutOptions.Rows.Count);
            Assert.AreEqual("VD-001", adapter.LastBatchLayoutOptions.Rows[0]["编号"]);
            CollectionAssert.AreEqual(new[] { 1 }, adapter.LastBatchLayoutOptions.Bindings[0].ShapeIds.ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, adapter.LastBatchLayoutOptions.Bindings[1].ShapeIds.ToArray());
            Assert.IsNotNull(adapter.LastBatchLayoutSelectionSnapshot);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, adapter.LastBatchLayoutSelectionSnapshot!.ShapeIds.ToArray());
            Assert.AreEqual(3, response.Payload.Value<int>("arranged"));
            Assert.AreEqual(3, response.Payload.Value<int>("rows"));
            Assert.AreEqual(1, response.Payload.Value<int>("pages"));
            Assert.AreEqual(2, events.Count);
            Assert.AreEqual(EventTypes.TaskProgress, events[0].Event);
            Assert.AreEqual(Actions.BatchLayout, events[0].Payload.Value<string>("action"));
            Assert.AreEqual(3, events[0].Payload.Value<int>("arranged"));
            Assert.AreEqual(3, events[0].Payload.Value<int>("rows"));
            Assert.AreEqual(100, events[0].Payload.Value<int>("percent"));
            Assert.AreEqual(EventTypes.TaskCompleted, events[1].Event);
            Assert.AreEqual(Actions.BatchLayout, events[1].Payload.Value<string>("action"));
            Assert.AreEqual(3, events[1].Payload.Value<int>("rows"));
            Assert.AreEqual(1, events[1].Payload.Value<int>("pages"));
        }

        [TestMethod]
        public async Task BatchLayoutAllowsDisablingLayoutGrouping()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
            var payload = CreateBatchLayoutPayload();
            payload["groupLayouts"] = false;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-group-disabled",
                Action = Actions.BatchLayout,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.IsFalse(adapter.LastBatchLayoutOptions!.GroupLayouts);
        }

        [TestMethod]
        public async Task BatchLayoutPublishesFailedEventWhenCancelled()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ThrowOnBatchLayout = new OperationCanceledException()
            };
            var eventBus = new EventBus();
            var events = new List<EventDto>();
            eventBus.EventPublished += (_, e) => events.Add(e);
            var service = new BatchLayoutService(adapter, new SelectionSnapshotService(adapter), eventBus, new MemoryLogger());

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "layout-cancelled",
                Action = Actions.BatchLayout,
                Payload = CreateBatchLayoutPayload()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.AreEqual(1, adapter.BatchLayoutCalls);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(EventTypes.TaskFailed, events[0].Event);
            Assert.AreEqual(ErrorCodes.TaskCancelled, events[0].Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionMarksSelectedTextObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-text",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "缂栧彿",
                    ["targetType"] = "text"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutBindCalls);
            Assert.AreEqual("缂栧彿", adapter.LastBatchLayoutBindField);
            Assert.AreEqual("text", adapter.LastBatchLayoutBindTargetType);
            CollectionAssert.AreEqual(new[] { 1 }, adapter.LastBatchLayoutBindSelectionSnapshot!.ShapeIds.ToArray());
            CollectionAssert.AreEqual(new[] { 1 }, ((JArray)response.Payload["shapeIds"]!).Values<int>().ToArray());
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsTextBindingForNonTextObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: false)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-text-invalid",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "缂栧彿",
                    ["targetType"] = "text"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsTextBindingForMultiSelection()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 1, 2 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true),
                    new CorelShapeSnapshot(2, false, false, isText: true)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-text-multi",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "缂栧彿",
                    ["targetType"] = "text"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("请选择单个文本。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsImageBindingForTextObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-invalid",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "濮撳悕",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("请选择图片占位对象。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionMarksSingleImagePlaceholderObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 8 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(8, false, false, shapeType: 1)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutBindCalls);
            Assert.AreEqual("图片路径", adapter.LastBatchLayoutBindField);
            Assert.AreEqual("image", adapter.LastBatchLayoutBindTargetType);
            CollectionAssert.AreEqual(new[] { 8 }, adapter.LastBatchLayoutBindSelectionSnapshot!.ShapeIds.ToArray());
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionAllowsSinglePowerClipImagePlaceholderObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 10 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(10, false, false, shapeType: 3, isPowerClipContainer: true)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-powerclip",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutBindCalls);
            Assert.AreEqual(1, adapter.BatchLayoutSnapshotCalls);
            Assert.AreEqual("image", adapter.LastBatchLayoutBindTargetType);
            CollectionAssert.AreEqual(new[] { 10 }, adapter.LastBatchLayoutBindSelectionSnapshot!.ShapeIds.ToArray());
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsImageBindingForMultiSelection()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 8, 9 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(8, false, false, shapeType: 1),
                    new CorelShapeSnapshot(9, false, false, shapeType: 1)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-multi",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("请选择单个占位对象。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsImageBindingForGroupObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 7 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(7, false, false, shapeType: 7)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-group",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("不支持该对象。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionAllowsSingleCurveImagePlaceholderObject()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 3 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(3, false, false, shapeType: 3)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-curve",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.BatchLayoutBindCalls);
            Assert.AreEqual("image", adapter.LastBatchLayoutBindTargetType);
            CollectionAssert.AreEqual(new[] { 3 }, adapter.LastBatchLayoutBindSelectionSnapshot!.ShapeIds.ToArray());
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsImageBindingForConnector()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeIds = new[] { 19 },
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(19, false, false, shapeType: 19)
                }
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-unsupported-connector",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
            Assert.AreEqual("不支持该对象。", response.Message);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutBindSelectionRejectsImageBindingWhenSelectionCannotBeInspected()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = Array.Empty<CorelShapeSnapshot>()
            };
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.BindSelectionAsync(new RequestDto
            {
                RequestId = "layout-bind-image-uninspected",
                Action = Actions.BatchLayoutBindSelection,
                Payload = new JObject
                {
                    ["field"] = "图片路径",
                    ["targetType"] = "image"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.BatchLayoutBindCalls);
        }

        [TestMethod]
        public async Task BatchLayoutCaptureTemplateReturnsSelectionShapeIds()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new BatchLayoutSelectionService(adapter, new SelectionSnapshotService(adapter), new MemoryLogger());

            var response = await service.CaptureTemplateAsync(new RequestDto
            {
                RequestId = "layout-capture-template",
                Action = Actions.BatchLayoutCaptureTemplate,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(3, response.Payload.Value<int>("selectionCount"));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, ((JArray)response.Payload["templateShapeIds"]!).Values<int>().ToArray());
        }

        [TestMethod]
        public async Task DetectToolRuntimeReturnsNoDocument()
        {
            var service = new DetectToolRuntimeService(
                new FakeCorelDocumentAdapter(hasOpenDocument: false),
                new SelectionSnapshotService(new FakeCorelDocumentAdapter(hasOpenDocument: false)));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-1",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject { ["targetAction"] = Actions.CenterObjects }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoDocument.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.NoDocument, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeReturnsReadyForResolvableSelection()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-2",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CenterObjects,
                    ["mode"] = "group"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Ready.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(3, response.Payload.Value<int>("selectionCount"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeIncludesLiveDocumentAndSelectionSnapshot()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                DocumentName = "品牌画册.cdr",
                ShapeIds = new[] { 10, 11, 12 },
                ShapeTypes = new[] { 1, 2, 1 },
                ShapeTypeNames = new[] { "cdrRectangleShape", "cdrEllipseShape", "cdrRectangleShape" }
            };
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-snapshot-1",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CenterObjects,
                    ["mode"] = "group"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            var snapshot = (JObject)response.Payload["snapshot"]!;
            Assert.IsTrue(snapshot.Value<bool>("hasDocument"));
            Assert.AreEqual("品牌画册.cdr", snapshot.Value<string>("documentName"));
            Assert.AreEqual(3, snapshot.Value<int>("selectionCount"));
            CollectionAssert.AreEqual(new[] { "矩形", "椭圆" }, ((JArray)snapshot["objectTypes"]!).Values<string>().ToArray());
            Assert.AreEqual(2, snapshot.Value<int>("objectTypeCount"));
            Assert.IsFalse(string.IsNullOrWhiteSpace(snapshot.Value<string>("updatedAt")));
        }

        [TestMethod]
        public async Task DetectToolRuntimeNoDocumentStillReturnsEmptySnapshot()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: false);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-snapshot-2",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject { ["targetAction"] = Actions.CenterObjects }
            }, CancellationToken.None);

            var snapshot = (JObject)response.Payload["snapshot"]!;
            Assert.IsFalse(snapshot.Value<bool>("hasDocument"));
            Assert.AreEqual(string.Empty, snapshot.Value<string>("documentName"));
            Assert.AreEqual(0, snapshot.Value<int>("selectionCount"));
            Assert.AreEqual(0, ((JArray)snapshot["objectTypes"]!).Count);
        }

        [TestMethod]
        public async Task DetectToolRuntimeNoSelectionKeepsDocumentName()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                DocumentName = "空选区文档.cdr",
                ShapeIds = Array.Empty<int>(),
                ShapeTypes = Array.Empty<int>(),
                ShapeTypeNames = Array.Empty<string>()
            };
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-snapshot-3",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CenterObjects,
                    ["mode"] = "group"
                }
            }, CancellationToken.None);

            Assert.AreEqual(RuntimeState.NoSelection.ToString(), response.Payload.Value<string>("runtimeState"));
            var snapshot = (JObject)response.Payload["snapshot"]!;
            Assert.IsTrue(snapshot.Value<bool>("hasDocument"));
            Assert.AreEqual("空选区文档.cdr", snapshot.Value<string>("documentName"));
            Assert.AreEqual(0, snapshot.Value<int>("selectionCount"));
            Assert.AreEqual(0, ((JArray)snapshot["objectTypes"]!).Count);
        }

        [TestMethod]
        public async Task DetectToolRuntimeRefreshesSnapshotWhenDocumentAndSelectionChange()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                DocumentName = "第一份.cdr",
                ShapeIds = new[] { 21 },
                ShapeTypes = new[] { 1 },
                ShapeTypeNames = new[] { "cdrRectangleShape" }
            };
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var request = new RequestDto
            {
                RequestId = "runtime-snapshot-4",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CenterObjects,
                    ["mode"] = "group"
                }
            };

            var first = await service.ExecuteAsync(request, CancellationToken.None);
            adapter.DocumentName = "第二份.cdr";
            adapter.ShapeIds = new[] { 31, 32 };
            adapter.ShapeTypes = new[] { 2, 6 };
            adapter.ShapeTypeNames = new[] { "cdrEllipseShape", "cdrTextShape" };
            var second = await service.ExecuteAsync(request, CancellationToken.None);

            var firstSnapshot = (JObject)first.Payload["snapshot"]!;
            var secondSnapshot = (JObject)second.Payload["snapshot"]!;
            Assert.AreEqual("第一份.cdr", firstSnapshot.Value<string>("documentName"));
            Assert.AreEqual(1, firstSnapshot.Value<int>("selectionCount"));
            Assert.AreEqual("第二份.cdr", secondSnapshot.Value<string>("documentName"));
            Assert.AreEqual(2, secondSnapshot.Value<int>("selectionCount"));
            CollectionAssert.AreEqual(new[] { "椭圆", "文本" }, ((JArray)secondSnapshot["objectTypes"]!).Values<string>().ToArray());
        }

        [TestMethod]
        public async Task DetectToolRuntimeBatchLayoutKeepsTemplateCountSeparateFromLiveSnapshot()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                DocumentName = "模板文档.cdr",
                ShapeIds = new[] { 99 },
                ShapeTypes = new[] { 1 },
                ShapeTypeNames = new[] { "cdrRectangleShape" }
            };
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var payload = CreateBatchLayoutPayload();
            payload["targetAction"] = Actions.BatchLayout;
            payload.Remove("rows");
            payload["rowCount"] = 3;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-snapshot-layout",
                Action = Actions.DetectToolRuntime,
                Payload = payload
            }, CancellationToken.None);

            var snapshot = (JObject)response.Payload["snapshot"]!;
            Assert.AreEqual(3, response.Payload.Value<int>("selectionCount"));
            Assert.AreEqual(1, snapshot.Value<int>("selectionCount"));
            Assert.AreEqual("模板文档.cdr", snapshot.Value<string>("documentName"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeRejectsPageCenterWithMultipleSelection()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-3",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CenterObjects,
                    ["mode"] = "page"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Error.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeRejectsNormalizeWithoutAnySize()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-4",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject { ["targetAction"] = Actions.NormalizeSize }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Error.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeReturnsReadyForBatchLayout()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var payload = CreateBatchLayoutPayload();
            payload["targetAction"] = Actions.BatchLayout;
            payload.Remove("rows");
            payload["rowCount"] = 3;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-layout-ready",
                Action = Actions.DetectToolRuntime,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Ready.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(3, response.Payload.Value<int>("selectionCount"));
            Assert.AreEqual(3, response.Payload.Value<int>("rowCount"));
            Assert.AreEqual(0, adapter.CanResolveCalls);
        }

        [TestMethod]
        public async Task DetectToolRuntimeRejectsBatchLayoutDuplicateShapeBinding()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var payload = CreateBatchLayoutPayload();
            payload["targetAction"] = Actions.BatchLayout;
            payload["bindings"] = new JArray
            {
                new JObject { ["field"] = "编号", ["targetType"] = "text", ["shapeIds"] = new JArray(1) },
                new JObject { ["field"] = "姓名", ["targetType"] = "text", ["shapeIds"] = new JArray(1) }
            };

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-layout-duplicate-shape-binding",
                Action = Actions.DetectToolRuntime,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoTargetObject.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeRejectsBatchLayoutWithoutRows()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var payload = CreateBatchLayoutPayload();
            payload["targetAction"] = Actions.BatchLayout;
            payload["rows"] = new JArray();

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-layout-empty",
                Action = Actions.DetectToolRuntime,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoTargetObject.ToString(), response.Payload.Value<string>("runtimeState"));
        }

        [TestMethod]
        public async Task DetectToolRuntimeRejectsBatchLayoutInvalidAutoPageStartPage()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));
            var payload = CreateBatchLayoutPayload();
            payload["targetAction"] = Actions.BatchLayout;
            payload["autoPageStartPage"] = 1000;

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-layout-invalid-start",
                Action = Actions.DetectToolRuntime,
                Payload = payload
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.Error.ToString(), response.Payload.Value<string>("runtimeState"));
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.Payload.Value<string>("errorCode"));
        }

        [TestMethod]
        public async Task SmartTranslatePureTextSelectionSkipsOcrImageCapture()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true)
            {
                ShapeSnapshots = new[]
                {
                    new CorelShapeSnapshot(1, false, false, isText: true),
                    new CorelShapeSnapshot(2, false, false, isText: true)
                }
            };
            var service = new SmartTranslateService(
                adapter,
                new SelectionSnapshotService(adapter),
                new FakeTranslationClient(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());

            var response = await service.ReadSelectionTextAsync(new RequestDto
            {
                RequestId = "smart-ocr-text-selection",
                Action = Actions.SmartTranslateReadSelectionText,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("alreadyText", response.Payload.Value<string>("recognitionMode"));
            Assert.AreEqual(0, adapter.CaptureSelectionImageCalls);
        }

        [TestMethod]
        public void SmartTranslateOcrLayoutNormalizationSupportsUnitBounds()
        {
            var method = typeof(SmartTranslateService).GetMethod(
                "NormalizeOcrLayoutLines",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(IReadOnlyList<SmartTranslateOcrTextLine>), typeof(int), typeof(int) },
                null);
            Assert.IsNotNull(method);
            var lines = new[]
            {
                new SmartTranslateOcrTextLine("A", 0.1, 0.2, 0.4, 0.08, 0.9, "#111111")
            };

            var normalized = (IReadOnlyList<SmartTranslateOcrTextLine>)method!.Invoke(null, new object[] { lines, 1000, 500 })!;

            Assert.AreEqual(100, normalized[0].Left, 0.001);
            Assert.AreEqual(100, normalized[0].Top, 0.001);
            Assert.AreEqual(400, normalized[0].Width, 0.001);
            Assert.AreEqual(40, normalized[0].Height, 0.001);
        }

        [TestMethod]
        public void SmartTranslateOcrLayoutNormalizationSupportsExplicitThousandBounds()
        {
            var method = typeof(SmartTranslateService).GetMethod(
                "NormalizeOcrLayoutLines",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(IReadOnlyList<SmartTranslateOcrTextLine>), typeof(int), typeof(int), typeof(string) },
                null);
            Assert.IsNotNull(method);
            var lines = new[]
            {
                new SmartTranslateOcrTextLine("A", 100, 200, 400, 80, 0.9, "#111111")
            };

            var normalized = (IReadOnlyList<SmartTranslateOcrTextLine>)method!.Invoke(null, new object[] { lines, 1000, 500, "normalized_0_1000" })!;

            Assert.AreEqual(100, normalized[0].Left, 0.001);
            Assert.AreEqual(100, normalized[0].Top, 0.001);
            Assert.AreEqual(400, normalized[0].Width, 0.001);
            Assert.AreEqual(40, normalized[0].Height, 0.001);
        }

        [TestMethod]
        public async Task DetectToolRuntimeRequiresCleanupConfirmation()
        {
            var adapter = new FakeCorelDocumentAdapter(hasOpenDocument: true);
            var service = new DetectToolRuntimeService(adapter, new SelectionSnapshotService(adapter));

            var response = await service.ExecuteAsync(new RequestDto
            {
                RequestId = "runtime-5",
                Action = Actions.DetectToolRuntime,
                Payload = new JObject
                {
                    ["targetAction"] = Actions.CleanupRedundant,
                    ["confirmed"] = false
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(RuntimeState.NoTargetObject.ToString(), response.Payload.Value<string>("runtimeState"));
        }

        private static JObject CreateBatchLayoutPayload()
        {
            return new JObject
            {
                ["perRow"] = 3,
                ["pageMargin"] = 2,
                ["horizontalSpacing"] = 3,
                ["verticalSpacing"] = 2,
                ["imageFit"] = "fill",
                ["autoPage"] = true,
                ["autoPageStartPage"] = 2,
                ["groupLayouts"] = true,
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
            };
        }

        private sealed class FakeTranslationClient : ITranslationClient
        {
            public Task<SmartTranslateResult> TranslateAsync(SmartTranslateOptions options, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateResult("translated", options.Provider, options.Model));
            }

            public Task<SmartTranslateResult> ExtractTextFromImageAsync(SmartTranslateOptions options, string imageData, string mimeType, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateResult("recognized", options.Provider, options.Model));
            }

            public Task TestConnectionAsync(SmartTranslateOptions options, CancellationToken token)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class FakeCorelDocumentAdapter : ICorelDocumentAdapter
        {
            public FakeCorelDocumentAdapter(bool hasOpenDocument)
            {
                HasOpenDocument = hasOpenDocument;
            }

            public bool HasOpenDocument { get; }
            public int ConvertCalls { get; private set; }
            public int CenterCalls { get; private set; }
            public int NormalizeCalls { get; private set; }
            public int CleanupCalls { get; private set; }
            public int BatchExportCalls { get; private set; }
            public int BatchLayoutCalls { get; private set; }
            public int BatchLayoutBindCalls { get; private set; }
            public int FontReadCalls { get; private set; }
            public int FontReadSelectionTextCalls { get; private set; }
            public int FontApplyCalls { get; private set; }
            public int CanResolveCalls { get; private set; }
            public int BatchLayoutSnapshotCalls { get; private set; }
            public int CaptureSelectionImageCalls { get; private set; }
            public int CleanupRemoved { get; set; }
            public bool CanResolveSnapshot { get; set; } = true;
            public string DocumentName { get; set; } = string.Empty;
            public IReadOnlyList<int> ShapeIds { get; set; } = new[] { 1, 2, 3 };
            public IReadOnlyList<int> ShapeTypes { get; set; } = new[] { 1, 2, 3 };
            public IReadOnlyList<string> ShapeTypeNames { get; set; } = new[] { "cdrRectangleShape", "cdrEllipseShape", "cdrCurveShape" };
            public IReadOnlyList<CorelShapeSnapshot> ShapeSnapshots { get; set; } = new[]
            {
                new CorelShapeSnapshot(1, false, false, isText: true),
                new CorelShapeSnapshot(2, false, false, hasOutline: true),
                new CorelShapeSnapshot(3, true, false)
            };
            public ConvertTextResult? ConvertResult { get; set; }
            public Exception? ThrowOnConvert { get; set; }
            public Exception? ThrowOnCenter { get; set; }
            public Exception? ThrowOnNormalize { get; set; }
            public Exception? ThrowOnCleanup { get; set; }
            public Exception? ThrowOnBatchExport { get; set; }
            public Exception? ThrowOnBatchLayout { get; set; }
            public ToolRange? LastSnapshotRange { get; private set; }
            public SelectionSnapshot? LastSnapshotSelectionSnapshot { get; private set; }
            public ToolRange? LastConvertRange { get; private set; }
            public SelectionSnapshot? LastConvertSelectionSnapshot { get; private set; }
            public ConvertTextOptions? LastConvertOptions { get; private set; }
            public string? LastCenterMode { get; private set; }
            public NormalizeSizeOptions? LastNormalizeOptions { get; private set; }
            public BatchExportOptions? LastBatchExportOptions { get; private set; }
            public SelectionSnapshot? LastBatchLayoutSelectionSnapshot { get; private set; }
            public BatchLayoutOptions? LastBatchLayoutOptions { get; private set; }
            public SelectionSnapshot? LastBatchLayoutBindSelectionSnapshot { get; private set; }
            public string? LastBatchLayoutBindField { get; private set; }
            public string? LastBatchLayoutBindTargetType { get; private set; }
            public FontManagerApplyOptions? LastFontApplyOptions { get; private set; }

            public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
            {
                var shapes = new List<SelectionShapeSnapshot>();
                for (var index = 0; index < ShapeIds.Count; index++)
                {
                    var shapeType = index < ShapeTypes.Count ? ShapeTypes[index] : 0;
                    var typeName = index < ShapeTypeNames.Count ? ShapeTypeNames[index] : string.Empty;
                    shapes.Add(new SelectionShapeSnapshot(ShapeIds[index], shapeType, typeName));
                }

                return Task.FromResult(new SelectionSnapshot(DocumentName, shapes));
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                LastSnapshotRange = range;
                LastSnapshotSelectionSnapshot = selectionSnapshot;
                return Task.FromResult(ShapeSnapshots);
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                BatchLayoutSnapshotCalls++;
                LastSnapshotRange = ToolRange.Selection;
                LastSnapshotSelectionSnapshot = selectionSnapshot;
                return Task.FromResult(ShapeSnapshots);
            }

            public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                CanResolveCalls++;
                return Task.FromResult(CanResolveSnapshot && selectionSnapshot.ShapeIds.Count > 0);
            }

            public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
            {
                ConvertCalls++;
                LastConvertRange = range;
                LastConvertSelectionSnapshot = selectionSnapshot;
                LastConvertOptions = options;
                if (ThrowOnConvert != null)
                {
                    throw ThrowOnConvert;
                }

                var result = ConvertResult ?? new ConvertTextResult(2, 1, 3, 1, 1, 0);
                progress(result);
                return Task.FromResult(result);
            }

            public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
            {
                CenterCalls++;
                LastCenterMode = mode;
                if (ThrowOnCenter != null)
                {
                    throw ThrowOnCenter;
                }

                return Task.FromResult(selectionSnapshot.ShapeIds.Count);
            }

            public Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token)
            {
                NormalizeCalls++;
                LastNormalizeOptions = options;
                if (ThrowOnNormalize != null)
                {
                    throw ThrowOnNormalize;
                }

                return Task.FromResult(selectionSnapshot.ShapeIds.Count);
            }

            public Task<int> CleanupRedundantAsync(CancellationToken token)
            {
                CleanupCalls++;
                if (ThrowOnCleanup != null)
                {
                    throw ThrowOnCleanup;
                }

                return Task.FromResult(CleanupRemoved);
            }

            public Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token)
            {
                return Task.FromResult(new BatchExportDocumentInfo(
                    "Demo.cdr",
                    "Demo",
                    System.IO.Path.GetTempPath(),
                    12));
            }

            public Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token)
            {
                BatchExportCalls++;
                LastBatchExportOptions = options;
                if (ThrowOnBatchExport != null)
                {
                    throw ThrowOnBatchExport;
                }

                IReadOnlyList<string> files = new[]
                {
                    System.IO.Path.Combine(options.OutputFolder, "export-001." + options.Format.ToLowerInvariant()),
                    System.IO.Path.Combine(options.OutputFolder, "export-002." + options.Format.ToLowerInvariant())
                };
                progress(files.Count, files.Count, files[files.Count - 1]);
                return Task.FromResult(new BatchExportResult(files.Count, options.OutputFolder, files));
            }

            public Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token)
            {
                BatchLayoutCalls++;
                LastBatchLayoutSelectionSnapshot = selectionSnapshot;
                LastBatchLayoutOptions = options;
                if (ThrowOnBatchLayout != null)
                {
                    throw ThrowOnBatchLayout;
                }

                progress(new BatchLayoutProgress(options.Rows.Count, options.Rows.Count, 1));
                return Task.FromResult(new BatchLayoutResult(options.Rows.Count, options.Rows.Count, 1));
            }

            public Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token)
            {
                progress(new BannerBatchMakeProgress(options.TotalQuantity, options.TotalQuantity, options.TotalQuantity));
                return Task.FromResult(new BannerBatchMakeResult(options.TotalQuantity, options.Rows.Count, options.TotalQuantity));
            }

            public Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token)
            {
                BatchLayoutBindCalls++;
                LastBatchLayoutBindSelectionSnapshot = selectionSnapshot;
                LastBatchLayoutBindField = field;
                LastBatchLayoutBindTargetType = targetType;
                return Task.CompletedTask;
            }

            public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                FontReadCalls++;
                IReadOnlyList<FontManagerDocumentFont> fonts = new[]
                {
                    new FontManagerDocumentFont("Arial", 2, new[] { 1 })
                };
                return Task.FromResult(fonts);
            }

            public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
            {
                IReadOnlyList<FontManagerAvailableFont> fonts = new[]
                {
                    new FontManagerAvailableFont("Arial", "Arial", string.Empty)
                };
                return Task.FromResult(fonts);
            }

            public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                FontReadSelectionTextCalls++;
                return Task.FromResult("Demo text");
            }

            public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                FontApplyCalls++;
                LastFontApplyOptions = options;
                return Task.FromResult(new FontManagerApplyResult(1, 1));
            }

            public Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token)
            {
                return Task.FromResult(new FontManagerCreateDocumentFontListResult(1, fonts.Count));
            }

            public Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateApplyResult(1, 1));
            }

            public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateInsertResult(1));
            }

            public Task<SmartTranslateInsertResult> InsertRecognizedTextLayoutAsync(IReadOnlyList<SmartTranslateOcrTextLine> lines, SelectionSnapshot selectionSnapshot, int imageWidth, int imageHeight, double selectionLeft, double selectionTop, double selectionWidth, double selectionHeight, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateInsertResult(0));
            }

            public Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                CaptureSelectionImageCalls++;
                return Task.FromResult(new SmartTranslateCaptureResult(string.Empty, string.Empty));
            }
        }
    }
}
