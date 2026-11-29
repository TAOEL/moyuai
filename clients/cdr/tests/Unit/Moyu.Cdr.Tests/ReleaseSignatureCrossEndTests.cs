using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ReleaseSignatureCrossEndTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        [TestMethod]
        public void MetadataFixtureMatchesServerCanonicalAndSignature()
        {
            var fixture = ReadFixture();
            var metadata = ReleaseMetadataCodec.Parse(ToJson(fixture["metadata"]));

            CollectionAssert.AreEqual(
                Convert.FromBase64String((string)fixture["metadataCanonicalBase64"]),
                ReleaseMetadataCodec.Canonicalize(metadata));
            Assert.AreEqual((string)fixture["metadataDigest"], ReleaseJson.Sha256Hex(ReleaseMetadataCodec.Canonicalize(metadata)));
            Assert.IsTrue(ReleaseSignatureVerifier.VerifyMetadata(metadata, (string)fixture["metadataPublicKeyPem"]));
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyMetadata(metadata, (string)fixture["wrongPublicKeyPem"]));
        }

        [TestMethod]
        public void ExplicitTrialChannelIsParsedButUnknownChannelsAreRejected()
        {
            var fixture = ReadFixture();
            var metadata = (IDictionary<string, object>)fixture["metadata"];
            metadata["channel"] = "trial";
            var parsed = ReleaseMetadataCodec.Parse(ToJson(metadata));
            Assert.AreEqual("trial", parsed.Channel);
            metadata["channel"] = "canary";
            AssertReleaseInvalid(() => ReleaseMetadataCodec.Parse(ToJson(metadata)), "RELEASE_METADATA_INVALID");
        }

        [TestMethod]
        public void ManifestFixtureMatchesServerCanonicalAndSignature()
        {
            var fixture = ReadFixture();
            var manifest = PackageManifestCodec.Parse(ToJson(fixture["manifest"]));

            CollectionAssert.AreEqual(
                Convert.FromBase64String((string)fixture["manifestCanonicalBase64"]),
                PackageManifestCodec.Canonicalize(manifest));
            Assert.AreEqual((string)fixture["manifestDigest"], PackageManifestCodec.Digest(manifest));
            Assert.IsTrue(ReleaseSignatureVerifier.VerifyPackageManifest(manifest, (string)fixture["manifestPublicKeyPem"]));
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyPackageManifest(manifest, (string)fixture["wrongPublicKeyPem"]));
        }

        [TestMethod]
        public void TamperedFixtureContentsFailClosed()
        {
            var fixture = ReadFixture();
            var metadata = ReleaseMetadataCodec.Parse(ToJson(fixture["metadata"]));
            var manifest = PackageManifestCodec.Parse(ToJson(fixture["manifest"]));

            var tamperedMetadata = ReleaseMetadataCodec.Parse(ToJson(fixture["tamperedMetadata"]));
            var tamperedManifest = PackageManifestCodec.Parse(ToJson(fixture["tamperedManifest"]));
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyMetadata(tamperedMetadata, (string)fixture["metadataPublicKeyPem"]));
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyPackageManifest(tamperedManifest, (string)fixture["manifestPublicKeyPem"]));
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyMetadataKeyBinding(tamperedMetadata, manifest));
            Assert.IsTrue(ReleaseSignatureVerifier.VerifyMetadataKeyBinding(metadata, manifest));
        }

        [TestMethod]
        public void PackageHashAndManifestBindingMatchFixture()
        {
            var fixture = ReadFixture();
            var metadata = ReleaseMetadataCodec.Parse(ToJson(fixture["metadata"]));
            var manifest = PackageManifestCodec.Parse(ToJson(fixture["manifest"]));
            var packageMap = (IDictionary<string, object>)fixture["package"];
            var bytes = Convert.FromBase64String((string)packageMap["bytesBase64"]);

            Assert.IsTrue(ReleaseSignatureVerifier.VerifyPackageBytes(metadata, bytes));
            Assert.IsTrue(ReleaseSignatureVerifier.VerifyPackageManifestDigest(metadata, manifest));
            bytes[0] = (byte)(bytes[0] ^ 0x01);
            Assert.IsFalse(ReleaseSignatureVerifier.VerifyPackageBytes(metadata, bytes));
        }

        [TestMethod]
        public void WebUiJavascriptIsAllowedButOtherJavascriptIsRejected()
        {
            Assert.AreEqual("App/WebUI/assets/index.js", PackageManifestCodec.NormalizePath("App/WebUI/assets/index.js", "file path"));
            AssertReleaseInvalid(() => PackageManifestCodec.NormalizePath("App/tools/evil.js", "file path"), "PACKAGE_MANIFEST_INVALID");
        }

        [TestMethod]
        public void PathTraversalAndUnknownFieldsAreRejectedBeforeSignatureUse()
        {
            var fixture = ReadFixture();
            var manifest = (IDictionary<string, object>)fixture["manifest"];
            var files = (object[])manifest["files"];
            var first = (IDictionary<string, object>)files[0];
            first["path"] = "../evil.dll";
            AssertReleaseInvalid(() => PackageManifestCodec.Parse(ToJson(manifest)), "PACKAGE_MANIFEST_INVALID");

            var metadata = (IDictionary<string, object>)ReadFixture()["metadata"];
            metadata["unexpected"] = "value";
            AssertReleaseInvalid(() => ReleaseMetadataCodec.Parse(ToJson(metadata)), "RELEASE_METADATA_INVALID");
        }

        private static void AssertReleaseInvalid(Action action, string code)
        {
            try
            {
                action();
                Assert.Fail("expected ReleaseContractException");
            }
            catch (ReleaseContractException exception)
            {
                Assert.AreEqual(code, exception.Code);
            }
        }

        private static IDictionary<string, object> ReadFixture()
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestData", "release-signature-v1.json");
            Assert.IsTrue(File.Exists(path), "missing cross-end fixture: " + path);
            return (IDictionary<string, object>)Serializer.DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
        }

        private static string ToJson(object value)
        {
            return Serializer.Serialize(value);
        }
    }
}
