using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DesignStudio.Cdr2024.Bridge
{
    internal sealed class BridgeRequest
    {
        public string ProtocolVersion { get; set; }
        public string HostSessionId { get; set; }
        public string RequestId { get; set; }
        public string Command { get; set; }
        public Dictionary<string, object> Payload { get; set; }
    }

    internal sealed class RgbColor
    {
        private static readonly Regex HexPattern =
            new Regex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant);

        internal RgbColor(int red, int green, int blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }

        internal int Red { get; private set; }
        internal int Green { get; private set; }
        internal int Blue { get; private set; }

        internal string ToHex()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "#{0:X2}{1:X2}{2:X2}",
                Red,
                Green,
                Blue);
        }

        internal static RgbColor Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !HexPattern.IsMatch(value.Trim()))
            {
                throw new Host.HostException(
                    "INVALID_COLOR",
                    "颜色必须是 #RRGGBB 格式：" + (value ?? "null"));
            }

            var hex = value.Trim();
            return new RgbColor(
                Convert.ToInt32(hex.Substring(1, 2), 16),
                Convert.ToInt32(hex.Substring(3, 2), 16),
                Convert.ToInt32(hex.Substring(5, 2), 16));
        }
    }

    internal static class BridgeJson
    {
        internal static JavaScriptSerializer CreateSerializer()
        {
            return new JavaScriptSerializer
            {
                MaxJsonLength = 4 * 1024 * 1024,
                RecursionLimit = 32
            };
        }

        internal static double RequiredNumber(BridgeRequest request, string name)
        {
            var value = OptionalNumber(request, name);
            if (!value.HasValue)
            {
                throw new Host.HostException("INVALID_ARGUMENT", "缺少有效数值参数：" + name);
            }
            return value.Value;
        }

        internal static double? OptionalNumber(BridgeRequest request, string name)
        {
            object raw;
            if (request.Payload == null || !request.Payload.TryGetValue(name, out raw) || raw == null)
            {
                return null;
            }

            if (raw is string && string.IsNullOrWhiteSpace((string)raw))
            {
                return null;
            }

            return ConvertNumber(raw, name);
        }

        internal static string RequiredString(BridgeRequest request, string name, int maxLength)
        {
            var value = OptionalString(request, name);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new Host.HostException("INVALID_ARGUMENT", "缺少文本参数：" + name);
            }
            if (value.Length > maxLength)
            {
                throw new Host.HostException("INVALID_ARGUMENT", name + " 超过长度上限 " + maxLength + "。");
            }
            return value;
        }

        internal static string OptionalString(BridgeRequest request, string name)
        {
            object raw;
            if (request.Payload == null || !request.Payload.TryGetValue(name, out raw) || raw == null)
            {
                return null;
            }
            if (!(raw is string))
            {
                throw new Host.HostException("INVALID_ARGUMENT", name + " 必须是字符串。");
            }
            var value = ((string)raw).Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }

        internal static bool OptionalBool(BridgeRequest request, string name, bool defaultValue)
        {
            object raw;
            if (request.Payload == null || !request.Payload.TryGetValue(name, out raw) || raw == null)
            {
                return defaultValue;
            }
            if (raw is bool)
            {
                return (bool)raw;
            }
            if (raw is string)
            {
                var text = ((string)raw).Trim();
                if (bool.TryParse(text, out var parsed))
                {
                    return parsed;
                }
            }
            throw new Host.HostException("INVALID_ARGUMENT", name + " 必须是布尔值。");
        }

        internal static int? OptionalInt(BridgeRequest request, string name)
        {
            var value = OptionalNumber(request, name);
            if (!value.HasValue)
            {
                return null;
            }
            if (Math.Abs(value.Value - Math.Round(value.Value)) > 0.000001)
            {
                throw new Host.HostException("INVALID_ARGUMENT", name + " 必须是整数。");
            }
            return Convert.ToInt32(Math.Round(value.Value));
        }

        internal static int OptionalInt(BridgeRequest request, string name, int defaultValue)
        {
            var value = OptionalInt(request, name);
            return value.HasValue ? value.Value : defaultValue;
        }

        internal static string OptionalEnum(
            BridgeRequest request,
            string name,
            string defaultValue,
            params string[] allowed)
        {
            var value = OptionalString(request, name);
            if (value == null)
            {
                return defaultValue;
            }
            var normalized = value.ToLowerInvariant();
            foreach (var candidate in allowed)
            {
                if (string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
            throw new Host.HostException(
                "INVALID_ARGUMENT",
                name + " 仅支持：" + string.Join(" / ", allowed));
        }

        internal static RgbColor RequiredColor(BridgeRequest request, string name)
        {
            var value = RequiredString(request, name, 16);
            return RgbColor.Parse(value);
        }

        internal static double? OptionalNestedNumber(BridgeRequest request, string objectName, string fieldName)
        {
            object rawObject;
            if (request.Payload == null ||
                !request.Payload.TryGetValue(objectName, out rawObject) ||
                rawObject == null)
            {
                return null;
            }

            var map = rawObject as Dictionary<string, object>;
            if (map == null)
            {
                throw new Host.HostException("INVALID_ARGUMENT", objectName + " 必须是对象。");
            }

            object raw;
            if (!map.TryGetValue(fieldName, out raw) || raw == null)
            {
                return null;
            }
            if (raw is string && string.IsNullOrWhiteSpace((string)raw))
            {
                return null;
            }
            return ConvertNumber(raw, objectName + "." + fieldName);
        }

        private static double ConvertNumber(object raw, string name)
        {
            try
            {
                return Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            }
            catch (Exception exception)
            {
                throw new Host.HostException("INVALID_ARGUMENT", "参数必须是数值：" + name, exception);
            }
        }
    }
}
