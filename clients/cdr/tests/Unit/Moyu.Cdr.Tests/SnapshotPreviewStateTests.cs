using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels.Components;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class SnapshotPreviewStateTests
    {
        [TestMethod]
        public void SnapshotPreviewStateShowsRealDocumentAndMixedTypesFromPayload()
        {
            var payload = CreatePayload(
                hasDocument: true,
                documentName: "宿主真实文档.cdr",
                selectionCount: 3,
                objectTypes: new[] { "矩形", "椭圆" });

            var state = SnapshotPreviewState.FromPayload(payload);

            Assert.AreEqual("宿主真实文档.cdr", state.DocumentText);
            Assert.AreEqual("3 个对象", state.SelectionText);
            Assert.AreEqual("矩形、椭圆", state.TypeText);
            Assert.AreEqual("实时快照", state.StatusText);
            Assert.IsFalse(state.IsFailure);
            StringAssert.StartsWith(state.UpdatedText, "更新 ");
        }

        [TestMethod]
        public void SnapshotPreviewStateShowsNoDocumentAndDoesNotKeepOldValues()
        {
            var state = SnapshotPreviewState.FromPayload(CreatePayload(
                hasDocument: false,
                documentName: string.Empty,
                selectionCount: 0,
                objectTypes: new string[0]));

            Assert.AreEqual("无文档", state.DocumentText);
            Assert.AreEqual("0 个对象", state.SelectionText);
            Assert.AreEqual("—", state.TypeText);
            Assert.AreEqual("无文档", state.StatusText);
        }

        [TestMethod]
        public void SnapshotPreviewStateShowsSingleSelection()
        {
            var state = SnapshotPreviewState.FromPayload(CreatePayload(
                hasDocument: true,
                documentName: "单选.cdr",
                selectionCount: 1,
                objectTypes: new[] { "矩形" }));

            Assert.AreEqual("单选.cdr", state.DocumentText);
            Assert.AreEqual("1 个对象", state.SelectionText);
            Assert.AreEqual("矩形", state.TypeText);
            Assert.AreEqual("实时快照", state.StatusText);
        }

        [TestMethod]
        public void SnapshotPreviewStateShowsEmptySelectionWithDocumentName()
        {
            var state = SnapshotPreviewState.FromPayload(CreatePayload(
                hasDocument: true,
                documentName: "空选区.cdr",
                selectionCount: 0,
                objectTypes: new string[0]));

            Assert.AreEqual("空选区.cdr", state.DocumentText);
            Assert.AreEqual("0 个对象", state.SelectionText);
            Assert.AreEqual("—", state.TypeText);
            Assert.AreEqual("无选区", state.StatusText);
            Assert.AreEqual(SnapshotPreviewTone.Warning, state.Tone);
        }

        [TestMethod]
        public void SnapshotPreviewStateShowsUnknownTypeInsteadOfGuessing()
        {
            var state = SnapshotPreviewState.FromPayload(CreatePayload(
                hasDocument: true,
                documentName: "未知类型.cdr",
                selectionCount: 2,
                objectTypes: new string[0]));

            Assert.AreEqual("未知类型", state.TypeText);
            Assert.AreEqual("已读取（类型未知）", state.StatusText);
        }

        [TestMethod]
        public void SnapshotPreviewStateFailureClearsOldValuesAndMarksError()
        {
            var state = SnapshotPreviewState.Failure("读取失败：宿主暂不可用");

            Assert.AreEqual("—", state.DocumentText);
            Assert.AreEqual("—", state.SelectionText);
            Assert.AreEqual("—", state.TypeText);
            Assert.AreEqual("更新时间 —", state.UpdatedText);
            Assert.AreEqual("读取失败：宿主暂不可用", state.StatusText);
            Assert.AreEqual(SnapshotPreviewTone.Error, state.Tone);
            Assert.IsTrue(state.IsFailure);
        }

        [TestMethod]
        public void SnapshotPreviewStateMissingSnapshotIsFailure()
        {
            var state = SnapshotPreviewState.FromPayload(new JObject());

            Assert.IsTrue(state.IsFailure);
            Assert.AreEqual("—", state.DocumentText);
            Assert.AreEqual("—", state.SelectionText);
            StringAssert.Contains(state.StatusText, "读取失败");
        }

        [TestMethod]
        public void SnapshotPreviewStateRefreshingClearsPreviousSnapshot()
        {
            var state = SnapshotPreviewState.Refreshing();

            Assert.AreEqual("读取中…", state.DocumentText);
            Assert.AreEqual("—", state.SelectionText);
            Assert.AreEqual("—", state.TypeText);
            Assert.AreEqual("更新时间 —", state.UpdatedText);
            Assert.AreEqual(SnapshotPreviewTone.Busy, state.Tone);
        }

        private static JObject CreatePayload(
            bool hasDocument,
            string documentName,
            int selectionCount,
            string[] objectTypes)
        {
            var types = new JArray();
            foreach (var objectType in objectTypes)
            {
                types.Add(objectType);
            }

            return new JObject
            {
                ["snapshot"] = new JObject
                {
                    ["hasDocument"] = hasDocument,
                    ["documentName"] = documentName,
                    ["selectionCount"] = selectionCount,
                    ["objectTypes"] = types,
                    ["objectTypeCount"] = objectTypes.Length,
                    ["updatedAt"] = "2026-12-05T08:00:00.0000000Z"
                }
            };
        }
    }
}
