using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using DesignStudio.Cdr2024.Licensing;

namespace DesignStudio.Cdr2024.Cloud
{
    // Access and refresh tokens are only kept in a DPAPI-protected file owned by
    // the current Windows user. They are never exposed to WebView or logs.
    public sealed class CloudSessionStore
    {
        private static readonly byte[] Entropy =
            Encoding.UTF8.GetBytes("DesignStudio.Cdr2024.CloudSession.v1");

        private readonly string _path;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        public CloudSessionStore(string path = null)
        {
            _path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesignStudio",
                "Cloud",
                "session.dat");
        }

        public string FilePath
        {
            get { return _path; }
        }

        public CloudSessionState Load()
        {
            if (!File.Exists(_path))
            {
                return null;
            }
            var encrypted = File.ReadAllBytes(_path);
            var plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            var state = _serializer.Deserialize<CloudSessionState>(Encoding.UTF8.GetString(plaintext));
            if (state == null)
            {
                throw new CryptographicException("Cloud session document is invalid");
            }
            return state;
        }

        public void Save(CloudSessionState state)
        {
            if (state == null) throw new ArgumentNullException("state");
            state.UpdatedAt = DateTime.UtcNow;
            var payload = Encoding.UTF8.GetBytes(_serializer.Serialize(state));
            var protectedBytes = ProtectedData.Protect(payload, Entropy, DataProtectionScope.CurrentUser);
            AtomicFile.WriteAllBytes(_path, protectedBytes);
        }

        public void Clear()
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
    }
}
