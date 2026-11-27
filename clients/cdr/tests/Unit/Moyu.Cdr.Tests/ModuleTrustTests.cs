using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ModuleTrustTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        private static IDictionary<string, object> Fixture()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "TestData", "module-signature-v1.json");
            Assert.IsTrue(File.Exists(path), "shared module signature fixture is missing: " + path);
            return (IDictionary<string, object>)Serializer.DeserializeObject(File.ReadAllText(path));
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (var value in bytes) builder.Append(value.ToString("x2"));
            return builder.ToString();
        }

        [TestMethod]
        public void ManifestCanonicalBytesMatchNodeFixedVector()
        {
            var fixture = Fixture();
            var manifestJson = Serializer.Serialize(fixture["manifest"]);
            var manifest = ModuleManifestCodec.Parse(manifestJson);
            Assert.AreEqual((string)fixture["manifestCanonicalHex"], ToHex(ModuleManifestCodec.Canonicalize(manifest)));
        }

        [TestMethod]
        public void ManifestAcceptsNodeAndDotNetPssSignatures()
        {
            var fixture = Fixture();
            var manifest = ModuleManifestCodec.Parse(Serializer.Serialize(fixture["manifest"]));
            foreach (var raw in (object[])fixture["manifestSignatureVectors"])
            {
                var vector = (IDictionary<string, object>)raw;
                manifest.Signature = (string)vector["signature"];
                Assert.IsTrue(
                    ModuleSignatureVerifier.VerifyManifest(manifest, (string)vector["publicKeySpki"]),
                    "failed manifest signature vector: " + vector["label"]);
            }
        }

        [TestMethod]
        public void KeyringCanonicalBytesAndRootSignaturesMatchNodeFixedVector()
        {
            var fixture = Fixture();
            var keyring = ModuleKeyringCodec.Parse(Serializer.Serialize(fixture["keyring"]));
            var canonical = ModuleKeyringCodec.Canonicalize(keyring);
            Assert.AreEqual((string)fixture["keyringCanonicalHex"], ToHex(canonical));
            foreach (var raw in (object[])fixture["keyringRootSignatureVectors"])
            {
                var vector = (IDictionary<string, object>)raw;
                keyring.RootSignature.Value = (string)vector["signature"];
                var roots = new Dictionary<string, string>
                {
                    { (string)vector["rootKeyId"], (string)vector["publicKeySpki"] }
                };
                Assert.IsTrue(
                    ModuleKeyringCodec.VerifyRootSignature(keyring, roots),
                    "failed keyring root signature vector: " + vector["label"]);
            }
        }
    }
}
