using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DesignStudio.Cdr2024.Licensing
{
    // Minimal RSA SubjectPublicKeyInfo (PEM) reader/writer for .NET Framework 4.8.
    // The server distributes public keys as SPKI PEM, which net48 cannot import directly.
    internal static class RsaPem
    {
        private static readonly byte[] RsaAlgorithmOid = { 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01 };

        public static RSAParameters ParseSubjectPublicKeyInfo(string pem)
        {
            if (string.IsNullOrWhiteSpace(pem))
            {
                throw new CryptographicException("PEM is empty");
            }
            var body = new StringBuilder();
            foreach (var line in pem.Replace("\r", string.Empty).Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("-----", StringComparison.Ordinal))
                {
                    continue;
                }
                body.Append(trimmed);
            }
            var der = Convert.FromBase64String(body.ToString());
            var offset = 0;
            var outer = ReadElement(der, ref offset);
            if (outer.Tag != 0x30)
            {
                throw new CryptographicException("SPKI is not a sequence");
            }
            var outerOffset = 0;
            var algorithm = ReadElement(outer.Content, ref outerOffset);
            if (algorithm.Tag != 0x30)
            {
                throw new CryptographicException("SPKI algorithm is missing");
            }
            var algorithmOffset = 0;
            var oid = ReadElement(algorithm.Content, ref algorithmOffset);
            if (oid.Tag != 0x06 || !BytesEqual(oid.Content, RsaAlgorithmOid))
            {
                throw new CryptographicException("SPKI algorithm is not rsaEncryption");
            }
            var bitString = ReadElement(outer.Content, ref outerOffset);
            if (bitString.Tag != 0x03 || bitString.Content.Length <= 1 || bitString.Content[0] != 0)
            {
                throw new CryptographicException("SPKI public key bit string is invalid");
            }
            var keyBytes = new byte[bitString.Content.Length - 1];
            Buffer.BlockCopy(bitString.Content, 1, keyBytes, 0, keyBytes.Length);
            var keyOffset = 0;
            var rsaSequence = ReadElement(keyBytes, ref keyOffset);
            if (rsaSequence.Tag != 0x30)
            {
                throw new CryptographicException("SPKI RSA key is not a sequence");
            }
            var rsaOffset = 0;
            var modulus = ReadElement(rsaSequence.Content, ref rsaOffset);
            var exponent = ReadElement(rsaSequence.Content, ref rsaOffset);
            if (modulus.Tag != 0x02 || exponent.Tag != 0x02)
            {
                throw new CryptographicException("SPKI RSA modulus or exponent is invalid");
            }
            return new RSAParameters
            {
                Modulus = TrimIntegerLeadingZeros(modulus.Content),
                Exponent = TrimIntegerLeadingZeros(exponent.Content)
            };
        }

        public static string ToSubjectPublicKeyInfoPem(RSAParameters parameters)
        {
            var rsaPublic = WrapSequence(
                EncodeInteger(parameters.Modulus),
                EncodeInteger(parameters.Exponent));
            var algorithm = WrapSequence(EncodeOid(), new byte[] { 0x05, 0x00 });
            var bitString = WrapTag(0x03, Concat(new byte[] { 0x00 }, rsaPublic));
            var der = WrapSequence(algorithm, bitString);
            var builder = new StringBuilder();
            builder.AppendLine("-----BEGIN PUBLIC KEY-----");
            var base64 = Convert.ToBase64String(der);
            for (var index = 0; index < base64.Length; index += 64)
            {
                builder.AppendLine(base64.Substring(index, Math.Min(64, base64.Length - index)));
            }
            builder.AppendLine("-----END PUBLIC KEY-----");
            return builder.ToString();
        }

        public static string FingerprintOfPublicKeyBase64(string publicKeyBase64)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(publicKeyBase64));
                return ToHex(hash);
            }
        }

        public static string ToHex(byte[] value)
        {
            var builder = new StringBuilder(value.Length * 2);
            foreach (var item in value)
            {
                builder.Append(item.ToString("x2"));
            }
            return builder.ToString();
        }

        private static byte[] EncodeInteger(byte[] value)
        {
            var trimmed = TrimIntegerLeadingZeros(value);
            if (trimmed[0] >= 0x80)
            {
                var padded = new byte[trimmed.Length + 1];
                padded[0] = 0;
                Buffer.BlockCopy(trimmed, 0, padded, 1, trimmed.Length);
                return WrapTag(0x02, padded);
            }
            return WrapTag(0x02, trimmed);
        }

        private static byte[] EncodeOid()
        {
            return WrapTag(0x06, RsaAlgorithmOid);
        }

        private static byte[] TrimIntegerLeadingZeros(byte[] value)
        {
            var index = 0;
            while (index < value.Length - 1 && value[index] == 0)
            {
                index += 1;
            }
            var result = new byte[value.Length - index];
            Buffer.BlockCopy(value, index, result, 0, result.Length);
            return result;
        }

        private static DerElement ReadElement(byte[] data, ref int offset)
        {
            if (offset >= data.Length)
            {
                throw new CryptographicException("Unexpected end of DER data");
            }
            var tag = data[offset++];
            if (offset >= data.Length)
            {
                throw new CryptographicException("Missing DER length");
            }
            var firstLength = data[offset++];
            var length = (int)firstLength;
            if ((firstLength & 0x80) != 0)
            {
                var count = firstLength & 0x7F;
                if (count == 0 || count > 4 || offset + count > data.Length)
                {
                    throw new CryptographicException("Unsupported DER length");
                }
                length = 0;
                for (var index = 0; index < count; index++)
                {
                    length = (length << 8) | data[offset++];
                }
            }
            if (length < 0 || offset + length > data.Length)
            {
                throw new CryptographicException("DER length exceeds the payload");
            }
            var content = new byte[length];
            Buffer.BlockCopy(data, offset, content, 0, length);
            offset += length;
            return new DerElement { Tag = tag, Content = content };
        }

        private static byte[] WrapSequence(params byte[][] values)
        {
            return WrapTag(0x30, Concat(values));
        }

        private static byte[] WrapTag(byte tag, byte[] content)
        {
            return Concat(new[] { tag }, EncodeLength(content.Length), content);
        }

        private static byte[] EncodeLength(int length)
        {
            if (length < 0x80)
            {
                return new[] { (byte)length };
            }
            var bytes = new List<byte>();
            var value = length;
            while (value > 0)
            {
                bytes.Insert(0, (byte)(value & 0xFF));
                value >>= 8;
            }
            var result = new byte[bytes.Count + 1];
            result[0] = (byte)(0x80 | bytes.Count);
            for (var index = 0; index < bytes.Count; index++)
            {
                result[index + 1] = bytes[index];
            }
            return result;
        }

        private static byte[] Concat(params byte[][] values)
        {
            var length = 0;
            foreach (var value in values)
            {
                length += value.Length;
            }
            var result = new byte[length];
            var offset = 0;
            foreach (var value in values)
            {
                Buffer.BlockCopy(value, 0, result, offset, value.Length);
                offset += value.Length;
            }
            return result;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }
            for (var index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }
            return true;
        }

        private sealed class DerElement
        {
            public byte Tag { get; set; }
            public byte[] Content { get; set; }
        }
    }
}
