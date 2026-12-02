using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.ReleaseIntegration
{
    /*
     * 跨端集成探针：不 mock 任何网络环节和验签环节。
     * 只做一件事——用生产同一套客户端类型，从真实 HTTP 服务端完成一次
     * “发现更新 → 拉清单 sidecar → 下载 → 完整性/Authenticode 校验”。
     *
     * 退出码：0 = 与 --expect 一致；1 = 不符合（供 e2e 判定）。
     */
    internal static class Program
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        private static int Main(string[] args)
        {
            var options = Parse(args);
            try
            {
                var result = Run(options);
                return Report(true, result, options);
            }
            catch (ReleaseContractException exception)
            {
                return Report(false, exception.Code, options);
            }
            catch (ReleaseManifestSourceException exception)
            {
                return Report(false, exception.Code, options);
            }
            catch (ReleaseDownloadException exception)
            {
                return Report(false, exception.Code, options);
            }
            catch (Exception exception)
            {
                return Report(false, "UNEXPECTED:" + exception.GetType().Name + ":" + exception.Message, options);
            }
        }

        private static string Run(IDictionary<string, string> options)
        {
            var baseUrl = Require(options, "base-url");
            var productId = Value(options, "product", "prod_moyu");
            var channel = Value(options, "channel", "stable");
            var rootTrustPath = Require(options, "root-trust");
            var packageDirectory = Require(options, "package-dir");
            var policy = Value(options, "policy", "required");

            // 根信任仍然只来自随包发布的 root trust 文件，不允许探针自带公钥绕过。
            var rootTrust = ReleaseRootTrust.Parse(File.ReadAllText(rootTrustPath, Encoding.UTF8));
            var trustStore = new ReleaseTrustStore(rootTrust);
            var feed = new HttpReleaseFeedSource(baseUrl, 15000, true);
            var manifests = new HttpReleaseManifestSource(baseUrl, 15000, true);

            var keyring = trustStore.LoadAndVerify(feed.FetchKeyring());
            var latestJson = feed.FetchLatest(productId, channel, null, null);
            var latest = (IDictionary<string, object>)Serializer.DeserializeObject(latestJson);
            var metadata = ReleaseMetadataCodec.Parse(
                Serializer.Serialize((IDictionary<string, object>)latest["metadata"]));

            var metadataKey = trustStore.MetadataKeyPem(keyring, metadata);
            if (metadataKey == null)
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_KEY_UNAVAILABLE",
                    "release metadata key is not usable");
            }
            if (!ReleaseSignatureVerifier.VerifyMetadata(metadata, metadataKey))
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_SIGNATURE_INVALID",
                    "release metadata signature is invalid");
            }

            var downloader = new ReleaseDownloader(
                new HttpReleaseArtifactSource(60000, true), 1, 64 * 1024, true);
            var verifier = new ReleaseIntegrityVerifier(trustStore, new WinVerifyTrustAuthenticodeVerifier());
            var service = new ReleasePackageAcquisitionService(
                feed, manifests, trustStore, downloader, verifier);

            var thumbprints = new List<string>();
            string configured;
            if (options.TryGetValue("thumbprint", out configured) && !string.IsNullOrWhiteSpace(configured))
            {
                thumbprints.Add(configured);
            }

            var acquired = service.Acquire(
                new Uri(baseUrl.TrimEnd('/') + "/"),
                metadata,
                packageDirectory,
                string.Equals(policy, "trial", StringComparison.OrdinalIgnoreCase)
                    ? AuthenticodePolicy.AllowUnsignedForTrialTestBuild
                    : AuthenticodePolicy.Required,
                thumbprints,
                null,
                CancellationToken.None);

            return "OK:" + acquired.PackagePath + "|" +
                   acquired.Metadata.Version + "|" +
                   acquired.Metadata.PackageManifestSha256 + "|" +
                   acquired.Manifest.Files.Count;
        }

        private static int Report(bool ok, string result, IDictionary<string, string> options)
        {
            var expectedOk = string.Equals(Value(options, "expect", "ok"), "ok", StringComparison.OrdinalIgnoreCase);
            Console.WriteLine(ok
                ? "{\"ok\":true,\"result\":\"" + Escape(result) + "\"}"
                : "{\"ok\":false,\"error\":\"" + Escape(result) + "\"}");
            if (expectedOk) return ok ? 0 : 1;
            // expect=error:CODE
            var expected = Value(options, "expect", string.Empty);
            var expectedCode = expected.StartsWith("error:", StringComparison.OrdinalIgnoreCase)
                ? expected.Substring("error:".Length)
                : expected;
            return !ok && string.Equals(result, expectedCode, StringComparison.Ordinal)
                ? 0
                : 1;
        }

        private static IDictionary<string, string> Parse(string[] args)
        {
            var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < args.Length; index++)
            {
                var key = args[index];
                if (!key.StartsWith("--", StringComparison.Ordinal)) continue;
                var name = key.Substring(2);
                if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    options[name] = args[++index];
                }
                else
                {
                    options[name] = "true";
                }
            }
            return options;
        }

        private static string Require(IDictionary<string, string> options, string name)
        {
            var value = Value(options, name, null);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("missing --" + name);
            }
            return value;
        }

        private static string Value(IDictionary<string, string> options, string name, string fallback)
        {
            string value;
            return options.TryGetValue(name, out value) ? value : fallback;
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n");
        }
    }
}
