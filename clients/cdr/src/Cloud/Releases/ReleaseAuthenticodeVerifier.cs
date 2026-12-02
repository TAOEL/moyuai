using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Moyu.Cdr.Cloud.Releases
{
    public sealed class AuthenticodeCheck
    {
        public bool IsValid { get; set; }
        public string SignerThumbprint { get; set; }
        public string SignerSubject { get; set; }
        public string ErrorCode { get; set; }
        public string ErrorMessage { get; set; }
    }

    public interface IAuthenticodeVerifier
    {
        AuthenticodeCheck Verify(string filePath);
    }

    // Windows 原生 WinVerifyTrust 只负责“文件签名是否可信”，签名者身份由
    // 调用方用 allow-list 指纹再判一次，避免只凭证书链信任任意 CA 签发者。
    public sealed class WinVerifyTrustAuthenticodeVerifier : IAuthenticodeVerifier
    {
        private static readonly Guid GenericVerifyV2 =
            new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        public AuthenticodeCheck Verify(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !System.IO.File.Exists(filePath))
            {
                return new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = "FILE_NOT_FOUND",
                    ErrorMessage = "installer file does not exist"
                };
            }

            var result = VerifyTrust(filePath);
            if (result != 0)
            {
                return new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = ErrorCodeOf(result),
                    ErrorMessage = "WinVerifyTrust returned 0x" + result.ToString("X8")
                };
            }

            try
            {
                var certificate = X509Certificate.CreateFromSignedFile(filePath);
                var certificate2 = new X509Certificate2(certificate.GetRawCertData());
                return new AuthenticodeCheck
                {
                    IsValid = true,
                    SignerThumbprint = Sha256Hex(certificate2.RawData),
                    SignerSubject = certificate2.Subject
                };
            }
            catch (CryptographicException exception)
            {
                return new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = "SIGNER_CERTIFICATE_UNAVAILABLE",
                    ErrorMessage = exception.Message
                };
            }
        }

        private static uint VerifyTrust(string filePath)
        {
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                pcwszFilePath = Marshal.StringToHGlobalUni(filePath),
                hFile = IntPtr.Zero,
                pgKnownSubject = IntPtr.Zero
            };
            var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            var dataPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                dwUIChoice = 2,
                fdwRevocationChecks = 0,
                dwUnionChoice = 1,
                pFile = fileInfoPtr,
                dwStateAction = 1,
                dwProvFlags = 0x00001010 // cache-only + no network revocation
            };
            try
            {
                Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
                Marshal.StructureToPtr(data, dataPtr, false);
                var action = GenericVerifyV2;
                var result = WinVerifyTrust(IntPtr.Zero, ref action, dataPtr);
                data = (WINTRUST_DATA)Marshal.PtrToStructure(dataPtr, typeof(WINTRUST_DATA));
                data.dwStateAction = 2;
                Marshal.StructureToPtr(data, dataPtr, false);
                WinVerifyTrust(IntPtr.Zero, ref action, dataPtr);
                return result;
            }
            finally
            {
                if (fileInfo.pcwszFilePath != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(fileInfo.pcwszFilePath);
                }
                Marshal.FreeHGlobal(fileInfoPtr);
                Marshal.FreeHGlobal(dataPtr);
            }
        }

        private static string ErrorCodeOf(uint result)
        {
            switch (result)
            {
                case 0x800B0100: return "UNSIGNED";
                case 0x80096010: return "BAD_DIGEST";
                case 0x800B0101: return "CERT_EXPIRED";
                case 0x800B0109: return "UNTRUSTED_ROOT";
                case 0x800B010A: return "CHAINING_FAILED";
                case 0x800B0110: return "EXPLICIT_DISTRUST";
                default: return "TRUST_FAILED";
            }
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var builder = new System.Text.StringBuilder(hash.Length * 2);
                foreach (var value in hash)
                {
                    builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = true)]
        private static extern uint WinVerifyTrust(
            IntPtr hwnd,
            ref Guid actionId,
            IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public IntPtr pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            // Win8+ 的 WINTRUST_DATA 末尾还有 pSignatureSettings；漏掉会让
            // cbStruct 小于系统预期，真实签名文件可能被误判为验证失败。
            public IntPtr pSignatureSettings;
        }
    }
}
