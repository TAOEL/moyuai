using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Licensing
{
    // Device private key is generated once per user profile and protected with DPAPI.
    public sealed class DeviceKeyStore
    {
        private static readonly byte[] Entropy =
            Encoding.UTF8.GetBytes("Moyu.Cdr.DeviceKey.v1");
        // 旧品牌加密盐只用于一次性搬运旧设备密钥，保住服务器端已注册的设备身份。
        private static readonly byte[] LegacyEntropy =
            Encoding.UTF8.GetBytes("DesignStudio.Cdr2024.DeviceKey.v1");
        private static readonly string LegacyFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesignStudio",
            "Licensing",
            "device-key.dat");

        private readonly string _path;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();
        private RSACryptoServiceProvider _key;

        // legacyPath 仅供回归测试显式注入；默认路径才会自动寻找旧品牌设备密钥。
        public DeviceKeyStore(string path = null, string legacyPath = null)
        {
            _path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr",
                "Licensing",
                "device-key.dat");
            var legacy = legacyPath ?? (path == null ? LegacyFilePath : null);
            if (legacy != null)
            {
                LegacyStateMigration.TryMigrate(legacy, _path, LegacyEntropy, Entropy);
            }
        }

        public string FilePath
        {
            get { return _path; }
        }

        public RSACryptoServiceProvider GetOrCreate()
        {
            if (_key != null)
            {
                return _key;
            }
            if (File.Exists(_path))
            {
                var encrypted = File.ReadAllBytes(_path);
                var plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                var document = _serializer.Deserialize<DeviceKeyDocument>(Encoding.UTF8.GetString(plaintext));
                if (document == null || string.IsNullOrEmpty(document.PrivateKeyXml))
                {
                    throw new CryptographicException("Device key document is invalid");
                }
                var loaded = new RSACryptoServiceProvider();
                loaded.FromXmlString(document.PrivateKeyXml);
                _key = loaded;
                return _key;
            }

            var created = new RSACryptoServiceProvider(2048);
            var xml = created.ToXmlString(true);
            var payload = Encoding.UTF8.GetBytes(_serializer.Serialize(new DeviceKeyDocument { PrivateKeyXml = xml }));
            var protectedBytes = ProtectedData.Protect(payload, Entropy, DataProtectionScope.CurrentUser);
            AtomicFile.WriteAllBytes(_path, protectedBytes);
            _key = created;
            return _key;
        }

        public string PublicKeyBase64()
        {
            var parameters = GetOrCreate().ExportParameters(false);
            var pem = RsaPem.ToSubjectPublicKeyInfoPem(parameters);
            var builder = new StringBuilder();
            foreach (var line in pem.Replace("\r", string.Empty).Split('\n'))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("-----", StringComparison.Ordinal))
                {
                    builder.Append(trimmed);
                }
            }
            return builder.ToString();
        }

        public string Fingerprint()
        {
            return RsaPem.FingerprintOfPublicKeyBase64(PublicKeyBase64());
        }

        public string SignCanonical(string canonical)
        {
            var signature = GetOrCreate().SignData(
                Encoding.UTF8.GetBytes(canonical),
                "SHA256");
            return Convert.ToBase64String(signature);
        }

        public static bool VerifyCanonical(string publicKeyBase64, string canonical, string signatureBase64)
        {
            try
            {
                var pem = "-----BEGIN PUBLIC KEY-----\n" +
                          publicKeyBase64 +
                          "\n-----END PUBLIC KEY-----\n";
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.ImportParameters(RsaPem.ParseSubjectPublicKeyInfo(pem));
                    return rsa.VerifyData(
                        Encoding.UTF8.GetBytes(canonical),
                        "SHA256",
                        Convert.FromBase64String(signatureBase64));
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private sealed class DeviceKeyDocument
        {
            public string PrivateKeyXml { get; set; }
        }
    }
}
