using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Tools.Fonts;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class FontManagerServiceTests
    {
        [TestMethod]
        public async Task ReadDocumentFontsReturnsNoDocumentWhenNoDocumentIsOpen()
        {
            var service = CreateService(new FakeCorelDocumentAdapter(false));

            var response = await service.ReadDocumentFontsAsync(new RequestDto
            {
                RequestId = "font-read-empty",
                Action = Actions.FontManagerReadDocumentFonts,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.NoDocument, response.ErrorCode);
        }

        [TestMethod]
        public async Task ReadDocumentFontsReturnsFontListAndTotals()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                DocumentFonts = new[]
                {
                    new FontManagerDocumentFont("Microsoft YaHei UI", 3, new[] { 1, 2 }),
                    new FontManagerDocumentFont("Arial", 1, new[] { 2 })
                }
            };
            var service = CreateService(adapter);

            var response = await service.ReadDocumentFontsAsync(new RequestDto
            {
                RequestId = "font-read",
                Action = Actions.FontManagerReadDocumentFonts,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(2, response.Payload.Value<int>("totalFamilies"));
            Assert.AreEqual(4, response.Payload.Value<int>("totalTextCount"));
            var fonts = (JArray)response.Payload["fonts"]!;
            Assert.AreEqual("Arial", fonts[0]!.Value<string>("family"));
            Assert.AreEqual(1, fonts[0]!.Value<int>("count"));
            CollectionAssert.AreEqual(new[] { 2 }, fonts[0]!["pageNumbers"]!.Values<int>().ToArray());
        }

        [TestMethod]
        public async Task ReadAvailableFontsReturnsCdrFontListWithoutOpenDocumentRequirement()
        {
            var adapter = new FakeCorelDocumentAdapter(false)
            {
                AvailableFonts = new[] 
                {
                    new FontManagerAvailableFont("Arial", "Arial Bold", "Bold"),
                    new FontManagerAvailableFont("Microsoft YaHei UI", "Microsoft YaHei UI", string.Empty)
                }
            };
            var service = CreateService(adapter);

            var response = await service.ReadAvailableFontsAsync(new RequestDto
            {
                RequestId = "font-available",
                Action = Actions.FontManagerReadAvailableFonts,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(2, response.Payload.Value<int>("totalFonts"));
            Assert.AreEqual(1, adapter.AvailableFontReadCalls);
            var fonts = (JArray)response.Payload["fonts"]!;
            Assert.AreEqual("Arial", fonts[0]!.Value<string>("family"));
            Assert.AreEqual("Arial Bold", fonts[0]!.Value<string>("displayName"));
            Assert.AreEqual("Bold", fonts[0]!.Value<string>("styleName"));
        }

        [TestMethod]
        public async Task ReadAvailableFontsSkipsVerticalFontNames()
        {
            var adapter = new FakeCorelDocumentAdapter(false)
            {
                AvailableFonts = new[]
                {
                    new FontManagerAvailableFont("Arial", "Arial", string.Empty),
                    new FontManagerAvailableFont("@SimSun", "@SimSun", string.Empty)
                }
            };
            var service = CreateService(adapter);

            var response = await service.ReadAvailableFontsAsync(new RequestDto
            {
                RequestId = "font-available-vertical",
                Action = Actions.FontManagerReadAvailableFonts,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, response.Payload.Value<int>("totalFonts"));
            var fonts = (JArray)response.Payload["fonts"]!;
            Assert.AreEqual("Arial", fonts[0]!.Value<string>("displayName"));
        }

        [TestMethod]
        public async Task ApplySelectionFontCapturesSelectionAndAllowsEmptySourceFont()
        {
            var adapter = new FakeCorelDocumentAdapter(true);
            var service = CreateService(adapter);

            var response = await service.ApplyFontAsync(new RequestDto
            {
                RequestId = "font-apply-selection",
                Action = Actions.FontManagerApplyFont,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Selection.ToString(),
                    ["targetFont"] = "Arial"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.ApplyFontCalls);
            Assert.IsNotNull(adapter.LastApplyFontSelectionSnapshot);
            Assert.AreEqual(ToolRange.Selection, adapter.LastApplyFontOptions!.Range);
            Assert.AreEqual("Arial", adapter.LastApplyFontOptions.TargetFont);
            Assert.IsNull(adapter.LastApplyFontOptions.SourceFont);
        }

        [TestMethod]
        public async Task ApplySelectionFontRejectsEmptySelection()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                ShapeIds = Array.Empty<int>()
            };
            var service = CreateService(adapter);

            var response = await service.ApplyFontAsync(new RequestDto
            {
                RequestId = "font-apply-selection-empty",
                Action = Actions.FontManagerApplyFont,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Selection.ToString(),
                    ["targetFont"] = "Arial"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.ApplyFontCalls);
        }

        [TestMethod]
        public async Task ApplySelectionFontDoesNotPreRejectWhenSnapshotResolveCheckWouldFail()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                CanResolveSelectionSnapshot = false
            };
            var service = CreateService(adapter);

            var response = await service.ApplyFontAsync(new RequestDto
            {
                RequestId = "font-apply-selection-resolve-false",
                Action = Actions.FontManagerApplyFont,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Selection.ToString(),
                    ["targetFont"] = "Arial"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(0, adapter.CanResolveSelectionSnapshotCalls);
            Assert.AreEqual(1, adapter.ApplyFontCalls);
            Assert.IsNotNull(adapter.LastApplyFontSelectionSnapshot);
        }

        [TestMethod]
        public async Task ApplyDocumentFontRequiresSourceFont()
        {
            var service = CreateService(new FakeCorelDocumentAdapter(true));

            var response = await service.ApplyFontAsync(new RequestDto
            {
                RequestId = "font-apply-document-invalid",
                Action = Actions.FontManagerApplyFont,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Document.ToString(),
                    ["targetFont"] = "Arial"
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
        }

        [TestMethod]
        public async Task ApplyDocumentFontPassesSourceAndTargetFonts()
        {
            var adapter = new FakeCorelDocumentAdapter(true);
            var service = CreateService(adapter);

            var response = await service.ApplyFontAsync(new RequestDto
            {
                RequestId = "font-apply-document",
                Action = Actions.FontManagerApplyFont,
                Payload = new JObject
                {
                    ["range"] = ToolRange.Document.ToString(),
                    ["sourceFont"] = "SimSun",
                    ["targetFont"] = "Arial"
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.ApplyFontCalls);
            Assert.IsNull(adapter.LastApplyFontSelectionSnapshot);
            Assert.AreEqual(ToolRange.Document, adapter.LastApplyFontOptions!.Range);
            Assert.AreEqual("SimSun", adapter.LastApplyFontOptions.SourceFont);
            Assert.AreEqual("Arial", adapter.LastApplyFontOptions.TargetFont);
            Assert.AreEqual(2, response.Payload.Value<int>("updatedTextCount"));
            Assert.AreEqual(5, response.Payload.Value<int>("scannedTextCount"));
        }

        [TestMethod]
        public async Task ReadSelectionTextCapturesSelectionAndReturnsText()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                SelectionText = "示例文字"
            };
            var service = CreateService(adapter);

            var response = await service.ReadSelectionTextAsync(new RequestDto
            {
                RequestId = "font-selection-text",
                Action = Actions.FontManagerReadSelectionText,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("示例文字", response.Payload.Value<string>("text"));
            Assert.AreEqual(1, adapter.ReadSelectionTextCalls);
        }

        [TestMethod]
        public async Task ReadSelectionTextRejectsEmptySelection()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                ShapeIds = Array.Empty<int>(),
                SelectionText = "示例文字"
            };
            var service = CreateService(adapter);

            var response = await service.ReadSelectionTextAsync(new RequestDto
            {
                RequestId = "font-selection-text-empty",
                Action = Actions.FontManagerReadSelectionText,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EmptySelection, response.ErrorCode);
            Assert.AreEqual(0, adapter.ReadSelectionTextCalls);
        }

        [TestMethod]
        public async Task ReadSelectionTextDoesNotPreRejectWhenSnapshotResolveCheckWouldFail()
        {
            var adapter = new FakeCorelDocumentAdapter(true)
            {
                CanResolveSelectionSnapshot = false,
                SelectionText = "示例文字"
            };
            var service = CreateService(adapter);

            var response = await service.ReadSelectionTextAsync(new RequestDto
            {
                RequestId = "font-selection-text-resolve-false",
                Action = Actions.FontManagerReadSelectionText,
                Payload = new JObject()
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("示例文字", response.Payload.Value<string>("text"));
            Assert.AreEqual(0, adapter.CanResolveSelectionSnapshotCalls);
            Assert.AreEqual(1, adapter.ReadSelectionTextCalls);
        }

        [TestMethod]
        public async Task CreateDocumentFontListRequiresSelectedFonts()
        {
            var service = CreateService(new FakeCorelDocumentAdapter(true));

            var response = await service.CreateDocumentFontListAsync(new RequestDto
            {
                RequestId = "font-list-empty",
                Action = Actions.BatchReplaceFontCreateDocumentList,
                Payload = new JObject
                {
                    ["fonts"] = new JArray()
                }
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
        }

        [TestMethod]
        public async Task CreateDocumentFontListPassesSelectedFontsToAdapter()
        {
            var adapter = new FakeCorelDocumentAdapter(true);
            var service = CreateService(adapter);

            var response = await service.CreateDocumentFontListAsync(new RequestDto
            {
                RequestId = "font-list-create",
                Action = Actions.BatchReplaceFontCreateDocumentList,
                Payload = new JObject
                {
                    ["fonts"] = new JArray
                    {
                        new JObject
                        {
                            ["family"] = "Arial",
                            ["count"] = 2,
                            ["pageNumbers"] = new JArray(1, 3)
                        }
                    }
                }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, adapter.CreateDocumentFontListCalls);
            Assert.AreEqual("Arial", adapter.LastCreatedDocumentFonts.Single().Family);
            Assert.AreEqual(1, response.Payload.Value<int>("createdShapeCount"));
            Assert.AreEqual(1, response.Payload.Value<int>("totalFamilies"));
        }

        private static FontManagerService CreateService(FakeCorelDocumentAdapter adapter)
        {
            return new FontManagerService(adapter, new SelectionSnapshotService(adapter), new EventBus(), new MemoryLogger());
        }

        private sealed class FakeCorelDocumentAdapter : ICorelDocumentAdapter
        {
            public FakeCorelDocumentAdapter(bool hasOpenDocument)
            {
                HasOpenDocument = hasOpenDocument;
            }

            public bool HasOpenDocument { get; }
            public IReadOnlyList<int> ShapeIds { get; set; } = new[] { 1, 2 };
            public IReadOnlyList<FontManagerAvailableFont> AvailableFonts { get; set; } = Array.Empty<FontManagerAvailableFont>();
            public IReadOnlyList<FontManagerDocumentFont> DocumentFonts { get; set; } = Array.Empty<FontManagerDocumentFont>();
            public string SelectionText { get; set; } = string.Empty;
            public bool CanResolveSelectionSnapshot { get; set; } = true;
            public int AvailableFontReadCalls { get; private set; }
            public int CanResolveSelectionSnapshotCalls { get; private set; }
            public int ApplyFontCalls { get; private set; }
            public int ReadSelectionTextCalls { get; private set; }
            public int CreateDocumentFontListCalls { get; private set; }
            public FontManagerApplyOptions? LastApplyFontOptions { get; private set; }
            public SelectionSnapshot? LastApplyFontSelectionSnapshot { get; private set; }
            public IReadOnlyList<FontManagerDocumentFont> LastCreatedDocumentFonts { get; private set; } = Array.Empty<FontManagerDocumentFont>();

            public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
            {
                return Task.FromResult(new SelectionSnapshot(ShapeIds));
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                return Task.FromResult<IReadOnlyList<CorelShapeSnapshot>>(Array.Empty<CorelShapeSnapshot>());
            }

            public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
            {
                return Task.FromResult<IReadOnlyList<CorelShapeSnapshot>>(Array.Empty<CorelShapeSnapshot>());
            }

            public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                CanResolveSelectionSnapshotCalls++;
                return Task.FromResult(CanResolveSelectionSnapshot && selectionSnapshot.ShapeIds.Count > 0);
            }

            public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
            {
                return Task.FromResult(new ConvertTextResult(0, 0, 0));
            }

            public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
            {
                return Task.FromResult(0);
            }

            public Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token)
            {
                return Task.FromResult(0);
            }

            public Task<int> CleanupRedundantAsync(CancellationToken token)
            {
                return Task.FromResult(0);
            }

            public Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token)
            {
                return Task.FromResult(new BatchExportDocumentInfo(string.Empty, string.Empty, string.Empty));
            }

            public Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token)
            {
                return Task.FromResult(new BatchExportResult(0, options.OutputFolder, Array.Empty<string>()));
            }

            public Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token)
            {
                return Task.CompletedTask;
            }

            public Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token)
            {
                return Task.FromResult(new BatchLayoutResult(0, 0, 0));
            }

            public Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token)
            {
                return Task.FromResult(new BannerBatchMakeResult(0, options.Rows.Count, 0));
            }

            public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                return Task.FromResult(DocumentFonts);
            }

            public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
            {
                AvailableFontReadCalls++;
                return Task.FromResult(AvailableFonts);
            }

            public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                ReadSelectionTextCalls++;
                return Task.FromResult(SelectionText);
            }

            public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
            {
                ApplyFontCalls++;
                LastApplyFontOptions = options;
                LastApplyFontSelectionSnapshot = selectionSnapshot;
                return Task.FromResult(new FontManagerApplyResult(2, 5));
            }

            public Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token)
            {
                CreateDocumentFontListCalls++;
                LastCreatedDocumentFonts = fonts;
                return Task.FromResult(new FontManagerCreateDocumentFontListResult(1, fonts.Count));
            }

            public Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateApplyResult(0, 0));
            }

            public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateInsertResult(0));
            }

            public Task<SmartTranslateInsertResult> InsertRecognizedTextLayoutAsync(IReadOnlyList<SmartTranslateOcrTextLine> lines, SelectionSnapshot selectionSnapshot, int imageWidth, int imageHeight, double selectionLeft, double selectionTop, double selectionWidth, double selectionHeight, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateInsertResult(0));
            }

            public Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
            {
                return Task.FromResult(new SmartTranslateCaptureResult(string.Empty, string.Empty));
            }
        }
    }
}
