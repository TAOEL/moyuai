using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace DesignStudio.Cdr2024.Cloud
{
    // Small JSON helpers. The Cloud contract uses lowerCamelCase names, while C#
    // properties are PascalCase; parsing by explicit key avoids serializer
    // ambiguity and keeps error handling in one place.
    public static class CloudJson
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static Dictionary<string, object> ParseObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new CloudApiException("INVALID_RESPONSE", "Cloud response body is empty", 0, null);
            }
            var value = Serializer.DeserializeObject(json);
            var document = value as Dictionary<string, object>;
            if (document == null)
            {
                throw new CloudApiException("INVALID_RESPONSE", "Cloud response is not a JSON object", 0, null);
            }
            return document;
        }

        public static string Serialize(object value)
        {
            return Serializer.Serialize(value);
        }

        public static string GetString(IDictionary<string, object> source, string key)
        {
            var value = Get(source, key);
            if (value == null) return null;
            if (value is string) return (string)value;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static int GetInt(IDictionary<string, object> source, string key, int fallback = 0)
        {
            var value = Get(source, key);
            if (value == null) return fallback;
            if (value is int) return (int)value;
            if (value is long) return (int)(long)value;
            if (value is decimal) return (int)(decimal)value;
            if (value is double) return (int)(double)value;
            int parsed;
            return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback;
        }

        public static long GetLong(IDictionary<string, object> source, string key, long fallback = 0)
        {
            var value = Get(source, key);
            if (value == null) return fallback;
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            if (value is decimal) return (long)(decimal)value;
            if (value is double) return (long)(double)value;
            long parsed;
            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback;
        }

        public static bool GetBool(IDictionary<string, object> source, string key, bool fallback = false)
        {
            var value = Get(source, key);
            if (value == null) return fallback;
            if (value is bool) return (bool)value;
            bool parsed;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback;
        }

        public static IDictionary<string, object> GetObject(IDictionary<string, object> source, string key)
        {
            var value = Get(source, key);
            return value as IDictionary<string, object>;
        }

        public static IList<object> GetArray(IDictionary<string, object> source, string key)
        {
            var value = Get(source, key);
            return value as IList<object>;
        }

        public static object Get(IDictionary<string, object> source, string key)
        {
            if (source == null || key == null) return null;
            object value;
            return source.TryGetValue(key, out value) ? value : null;
        }
    }
}
