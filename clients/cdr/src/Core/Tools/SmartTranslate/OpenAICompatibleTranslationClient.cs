using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class OpenAICompatibleTranslationClient : ITranslationClient
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(45);

        public async Task<SmartTranslateResult> TranslateAsync(SmartTranslateOptions options, CancellationToken token)
        {
            return await SendAsync(options, BuildTextRequestBody(options), token).ConfigureAwait(false);
        }

        public async Task<SmartTranslateResult> ExtractTextFromImageAsync(SmartTranslateOptions options, string imageData, string mimeType, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(imageData))
            {
                throw new InvalidOperationException("Screenshot image data is empty.");
            }

            return await SendAsync(options, BuildImageTextRequestBody(options, imageData, mimeType), token, parseOcrLayout: true).ConfigureAwait(false);
        }

        public async Task TestConnectionAsync(SmartTranslateOptions options, CancellationToken token)
        {
            ValidateOptions(options);

            using (var client = CreateHttpClient(options))
            using (var request = new HttpRequestMessage(HttpMethod.Post, ResolveEndpoint(options.Endpoint)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                request.Content = new StringContent(BuildConnectionTestRequestBody(options).ToString(), Encoding.UTF8, "application/json");

                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(FormatHttpError("连接测试失败", response.StatusCode, body));
                    }
                }
            }
        }

        public static async Task<long> ProbeEndpointAsync(string endpoint, string httpProxy, CancellationToken token)
        {
            var url = ResolveBaseEndpoint(endpoint);
            var watch = Stopwatch.StartNew();
            using (var client = CreateHttpClient(new SmartTranslateOptions { HttpProxy = httpProxy }))
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
            {
                watch.Stop();
                if ((int)response.StatusCode >= 500)
                {
                    throw new InvalidOperationException("Endpoint probe failed: HTTP " + (int)response.StatusCode);
                }

                return watch.ElapsedMilliseconds;
            }
        }

        public static async Task<IReadOnlyList<string>> FetchModelsAsync(SmartTranslateOptions options, CancellationToken token)
        {
            ValidateEndpointAndKey(options);
            using (var client = CreateHttpClient(options))
            using (var request = new HttpRequestMessage(HttpMethod.Get, ResolveModelsEndpoint(options.Endpoint)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(FormatHttpError("获取模型列表失败", response.StatusCode, body));
                    }

                    var json = JObject.Parse(body);
                    var values = new List<string>();
                    foreach (var item in json["data"] as JArray ?? new JArray())
                    {
                        var id = (item["id"]?.Value<string>() ?? string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(id) && !values.Contains(id))
                        {
                            values.Add(id);
                        }
                    }

                    return values;
                }
            }
        }

        private static async Task<SmartTranslateResult> SendAsync(SmartTranslateOptions options, JObject requestBody, CancellationToken token, bool parseOcrLayout = false)
        {
            ValidateOptions(options);

            using (var client = CreateHttpClient(options))
            using (var request = new HttpRequestMessage(HttpMethod.Post, ResolveEndpoint(options.Endpoint)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                request.Content = new StringContent(requestBody.ToString(), Encoding.UTF8, "application/json");

                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(FormatHttpError("模型请求失败", response.StatusCode, body));
                    }

                    var json = JObject.Parse(body);
                    var content = json["choices"]?[0]?["message"]?["content"]?.Value<string>() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        throw new InvalidOperationException("Translation response was empty.");
                    }

                    if (parseOcrLayout && TryParseOcrLayout(content, out var text, out var lines, out var coordinateSystem))
                    {
                        return new SmartTranslateResult(text, options.Provider, options.Model, lines, coordinateSystem);
                    }

                    return new SmartTranslateResult(content.Trim(), options.Provider, options.Model);
                }
            }
        }

        private static void ValidateOptions(SmartTranslateOptions options)
        {
            if (options == null)
            {
                throw new InvalidOperationException("Translation options are not configured.");
            }

            if (string.IsNullOrWhiteSpace(options.Endpoint))
            {
                throw new InvalidOperationException("Translation endpoint is not configured.");
            }

            if (string.IsNullOrWhiteSpace(options.Model))
            {
                throw new InvalidOperationException("Translation model is not configured.");
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new InvalidOperationException("Translation API key is not configured.");
            }
        }

        private static void ValidateEndpointAndKey(SmartTranslateOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.Endpoint))
            {
                throw new InvalidOperationException("Endpoint is not configured.");
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new InvalidOperationException("API key is not configured.");
            }
        }

        private static JObject BuildTextRequestBody(SmartTranslateOptions options)
        {
            var messages = new JArray
            {
                new JObject
                {
                    ["role"] = "system",
                    ["content"] = BuildSystemPrompt(options)
                }
            };

            foreach (var message in options.Messages)
            {
                if (!string.IsNullOrWhiteSpace(message.Content))
                {
                    messages.Add(new JObject
                    {
                        ["role"] = string.IsNullOrWhiteSpace(message.Role) ? "user" : message.Role,
                        ["content"] = message.Content
                    });
                }
            }

            messages.Add(new JObject
            {
                ["role"] = "user",
                ["content"] = string.IsNullOrWhiteSpace(options.Prompt) ? options.InputText : options.Prompt + Environment.NewLine + options.InputText
            });

            return new JObject
            {
                ["model"] = options.Model,
                ["messages"] = messages,
                ["temperature"] = ResolveTemperature(options, string.Equals(options.Mode, "Polish", StringComparison.OrdinalIgnoreCase) ? 0.7 : 0.2)
            };
        }

        private static JObject BuildImageTextRequestBody(SmartTranslateOptions options, string imageData, string mimeType)
        {
            var safeMimeType = string.IsNullOrWhiteSpace(mimeType) ? "image/png" : mimeType.Trim();
            return new JObject
            {
                ["model"] = options.Model,
                ["messages"] = new JArray
                {
                    new JObject
                    {
                        ["role"] = "system",
                        ["content"] = "You are an OCR assistant for CorelDRAW screenshots. Extract readable text exactly and return strict JSON with real pixel bounds for each visual text line."
                    },
                    new JObject
                    {
                        ["role"] = "user",
                        ["content"] = new JArray
                        {
                            new JObject
                            {
                                ["type"] = "text",
                                ["text"] = "Return JSON only with this shape: {\"text\":\"recognized lines joined by \\n\",\"coordinateSystem\":\"pixel\",\"lines\":[{\"text\":\"line text\",\"left\":number,\"top\":number,\"width\":number,\"height\":number,\"confidence\":number,\"color\":\"#000000\"}]}. Prefer actual pixel bounds in the input image, origin at top-left. If the model cannot use pixels, set coordinateSystem to normalized_0_1, normalized_0_100, or normalized_0_1000. Use one item per visual text line, not one item for the whole paragraph."
                            },
                            new JObject
                            {
                                ["type"] = "image_url",
                                ["image_url"] = new JObject
                                {
                                    ["url"] = "data:" + safeMimeType + ";base64," + imageData
                                }
                            }
                        }
                    }
                },
                ["temperature"] = ResolveTemperature(options, 0.1)
            };
        }

        private static JObject BuildConnectionTestRequestBody(SmartTranslateOptions options)
        {
            return new JObject
            {
                ["model"] = options.Model,
                ["messages"] = new JArray
                {
                    new JObject
                    {
                        ["role"] = "system",
                        ["content"] = "Reply with OK only."
                    },
                    new JObject
                    {
                        ["role"] = "user",
                        ["content"] = "OK"
                    }
                }
            };
        }

        private static bool TryParseOcrLayout(string content, out string text, out IReadOnlyList<SmartTranslateOcrTextLine> lines)
        {
            return TryParseOcrLayout(content, out text, out lines, out _);
        }

        private static bool TryParseOcrLayout(string content, out string text, out IReadOnlyList<SmartTranslateOcrTextLine> lines, out string coordinateSystem)
        {
            text = string.Empty;
            lines = new List<SmartTranslateOcrTextLine>();
            coordinateSystem = string.Empty;
            var jsonText = ExtractJsonObjectText(content);
            if (string.IsNullOrWhiteSpace(jsonText))
            {
                return false;
            }

            try
            {
                var json = JObject.Parse(jsonText);
                text = (json.Value<string>("text") ?? string.Empty).Trim();
                coordinateSystem = (json.Value<string>("coordinateSystem") ?? json.Value<string>("coordinate_system") ?? string.Empty).Trim();
                var parsedLines = new List<SmartTranslateOcrTextLine>();
                foreach (var item in json["lines"] as JArray ?? new JArray())
                {
                    var lineText = (item.Value<string>("text") ?? string.Empty).Trim();
                    if (!TryReadOcrLineBounds(item, out var left, out var top, out var width, out var height))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(lineText) || width <= 0 || height <= 0)
                    {
                        continue;
                    }

                    parsedLines.Add(new SmartTranslateOcrTextLine(
                        lineText,
                        left,
                        top,
                        width,
                        height,
                        item.Value<double?>("confidence") ?? 0,
                        item.Value<string>("color") ?? string.Empty,
                        ReadOcrPolygon(item["polygon"])));
                }

                if (string.IsNullOrWhiteSpace(text) && parsedLines.Count > 0)
                {
                    text = string.Join(Environment.NewLine, parsedLines.Select(item => item.Text));
                }

                lines = parsedLines;
                return !string.IsNullOrWhiteSpace(text);
            }
            catch
            {
                text = string.Empty;
                lines = new List<SmartTranslateOcrTextLine>();
                coordinateSystem = string.Empty;
                return false;
            }
        }

        private static bool TryReadOcrLineBounds(JToken item, out double left, out double top, out double width, out double height)
        {
            left = 0;
            top = 0;
            width = 0;
            height = 0;

            var obj = item as JObject;
            if (obj == null)
            {
                return false;
            }

            if (TryReadRectProperties(obj, out left, out top, out width, out height))
            {
                return true;
            }

            foreach (var key in new[] { "bounds", "box", "bbox", "boundingBox", "bounding_box", "rect" })
            {
                if (TryReadBoundsToken(obj[key], key, out left, out top, out width, out height))
                {
                    return true;
                }
            }

            foreach (var key in new[] { "polygon", "poly", "vertices", "points" })
            {
                if (TryReadPolygonToken(obj[key], out left, out top, out width, out height))
                {
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<OcrPoint> ReadOcrPolygon(JToken? token)
        {
            var points = new List<OcrPoint>();
            foreach (var item in token as JArray ?? new JArray())
            {
                if (item is not JArray point || point.Count < 2)
                {
                    continue;
                }

                points.Add(new OcrPoint(
                    point[0]?.Value<double>() ?? 0,
                    point[1]?.Value<double>() ?? 0));
            }

            return points;
        }

        private static bool TryReadRectProperties(JObject obj, out double left, out double top, out double width, out double height)
        {
            left = ReadFirstNumber(obj, "left", "x", "x1", "xmin", "minX");
            top = ReadFirstNumber(obj, "top", "y", "y1", "ymin", "minY");
            width = ReadFirstNumber(obj, "width", "w");
            height = ReadFirstNumber(obj, "height", "h");

            if (width > 0 && height > 0)
            {
                return true;
            }

            var right = ReadFirstNumber(obj, "right", "x2", "xmax", "maxX");
            var bottom = ReadFirstNumber(obj, "bottom", "y2", "ymax", "maxY");
            if (right > left && bottom > top)
            {
                width = right - left;
                height = bottom - top;
                return true;
            }

            left = 0;
            top = 0;
            width = 0;
            height = 0;
            return false;
        }

        private static bool TryReadBoundsToken(JToken? token, string key, out double left, out double top, out double width, out double height)
        {
            left = 0;
            top = 0;
            width = 0;
            height = 0;
            if (token == null)
            {
                return false;
            }

            var obj = token as JObject;
            if (obj != null)
            {
                return TryReadRectProperties(obj, out left, out top, out width, out height)
                    || TryReadPolygonToken(token, out left, out top, out width, out height);
            }

            var array = token as JArray;
            if (array == null)
            {
                return false;
            }

            var flatNumbers = array
                .Where(value => value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
                .Select(value => value.Value<double>())
                .ToList();
            if (flatNumbers.Count == 4)
            {
                left = flatNumbers[0];
                top = flatNumbers[1];
                var third = flatNumbers[2];
                var fourth = flatNumbers[3];
                if (IsEndpointRectKey(key) && third > left && fourth > top)
                {
                    width = third - left;
                    height = fourth - top;
                }
                else
                {
                    width = third;
                    height = fourth;
                }

                return width > 0 && height > 0;
            }

            return TryReadPolygonToken(token, out left, out top, out width, out height);
        }

        private static bool TryReadPolygonToken(JToken? token, out double left, out double top, out double width, out double height)
        {
            left = 0;
            top = 0;
            width = 0;
            height = 0;
            if (token == null)
            {
                return false;
            }

            var points = new List<Tuple<double, double>>();
            var array = token as JArray;
            if (array != null)
            {
                var flatNumbers = array
                    .Where(value => value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
                    .Select(value => value.Value<double>())
                    .ToList();
                if (flatNumbers.Count >= 8 && flatNumbers.Count % 2 == 0)
                {
                    for (var i = 0; i < flatNumbers.Count; i += 2)
                    {
                        points.Add(Tuple.Create(flatNumbers[i], flatNumbers[i + 1]));
                    }
                }
                else
                {
                    foreach (var value in array)
                    {
                        TryAddPoint(value, points);
                    }
                }
            }
            else
            {
                TryAddPoint(token, points);
            }

            if (points.Count == 0)
            {
                return false;
            }

            var minX = points.Min(point => point.Item1);
            var minY = points.Min(point => point.Item2);
            var maxX = points.Max(point => point.Item1);
            var maxY = points.Max(point => point.Item2);
            left = minX;
            top = minY;
            width = maxX - minX;
            height = maxY - minY;
            return width > 0 && height > 0;
        }

        private static void TryAddPoint(JToken value, IList<Tuple<double, double>> points)
        {
            var array = value as JArray;
            if (array != null && array.Count >= 2)
            {
                var x = array[0].Value<double?>();
                var y = array[1].Value<double?>();
                if (x.HasValue && y.HasValue)
                {
                    points.Add(Tuple.Create(x.Value, y.Value));
                }

                return;
            }

            var obj = value as JObject;
            if (obj != null)
            {
                var x = ReadFirstNumber(obj, "x", "left");
                var y = ReadFirstNumber(obj, "y", "top");
                if (x != 0 || y != 0 || obj["x"] != null || obj["left"] != null)
                {
                    points.Add(Tuple.Create(x, y));
                }
            }
        }

        private static double ReadFirstNumber(JObject obj, params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = obj[key];
                if (value == null)
                {
                    continue;
                }

                var number = value.Value<double?>();
                if (number.HasValue)
                {
                    return number.Value;
                }
            }

            return 0;
        }

        private static bool IsEndpointRectKey(string key)
        {
            return key.IndexOf("bbox", StringComparison.OrdinalIgnoreCase) >= 0
                || key.IndexOf("bounding", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ExtractJsonObjectText(string content)
        {
            var text = (content ?? string.Empty).Trim();
            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            return start >= 0 && end > start ? text.Substring(start, end - start + 1) : string.Empty;
        }

        private static string FormatHttpError(string prefix, HttpStatusCode statusCode, string body)
        {
            var status = (int)statusCode;
            var hint = status == 401
                ? "API Key 无效或无权限。"
                : status == 402
                ? "账户余额不足或未开通计费。"
                : status == 403
                ? "API Key 没有访问该模型的权限。"
                : status == 404
                ? "请求地址或模型 ID 不存在。"
                : status == 429
                ? "请求过快或额度受限。"
                : "请检查请求地址、模型 ID 和 API Key。";
            var text = (body ?? string.Empty).Trim();
            if (text.Length > 180)
            {
                text = text.Substring(0, 180) + "...";
            }

            return prefix + "：HTTP " + status + "，" + hint + (string.IsNullOrWhiteSpace(text) ? string.Empty : " " + text);
        }

        private static double ResolveTemperature(SmartTranslateOptions options, double fallback)
        {
            return IsKimiK2Model(options) ? 1 : fallback;
        }

        private static bool IsKimiK2Model(SmartTranslateOptions options)
        {
            var model = options.Model ?? string.Empty;
            return model.IndexOf("kimi-k2", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string BuildSystemPrompt(SmartTranslateOptions options)
        {
            if (string.Equals(options.Mode, "Polish", StringComparison.OrdinalIgnoreCase))
            {
                return "You are a professional Chinese design-copy editor. Polish the user text, keep meaning accurate, and return only the polished copy.";
            }

            return "You are a professional translation assistant. Translate from "
                + options.SourceLanguage
                + " to "
                + options.TargetLanguage
                + ". Preserve line breaks and punctuation intent. Return only the translated text.";
        }

        public static string NormalizeEndpointForUi(string endpoint, string defaultRoute)
        {
            var endpointText = (endpoint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(endpointText) || string.IsNullOrWhiteSpace(defaultRoute))
            {
                return endpointText;
            }

            if (!Uri.TryCreate(endpointText, UriKind.Absolute, out var uri))
            {
                return endpointText;
            }

            var route = defaultRoute.Trim('/');
            var path = uri.AbsolutePath.TrimEnd('/');
            if (path.EndsWith("/" + route, StringComparison.OrdinalIgnoreCase) || string.Equals(path, "/" + route, StringComparison.OrdinalIgnoreCase))
            {
                return endpointText;
            }

            var appendPath = GetEndpointAppendPath(path, route);
            if (string.IsNullOrWhiteSpace(appendPath))
            {
                return endpointText;
            }

            return new UriBuilder(uri)
            {
                Path = appendPath
            }.Uri.ToString();
        }

        private static string ResolveEndpoint(string endpoint)
        {
            return NormalizeEndpointForUi(endpoint, "chat/completions");
        }

        private static string ResolveModelsEndpoint(string endpoint)
        {
            return NormalizeEndpointForUi(endpoint, "models");
        }

        private static string ResolveBaseEndpoint(string endpoint)
        {
            var text = (endpoint ?? string.Empty).Trim();
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            {
                throw new InvalidOperationException("Endpoint address is invalid.");
            }

            return new UriBuilder(uri) { Path = "/", Query = string.Empty, Fragment = string.Empty }.Uri.ToString();
        }

        private static string GetEndpointAppendPath(string path, string route)
        {
            var normalizedPath = (path ?? string.Empty).Trim('/');
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                return "v1/" + route;
            }

            if (string.Equals(route, "models", StringComparison.OrdinalIgnoreCase)
                && normalizedPath.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return normalizedPath.Substring(0, normalizedPath.Length - "/chat/completions".Length).TrimEnd('/') + "/models";
            }

            if (IsKnownApiBasePath(normalizedPath))
            {
                return normalizedPath + "/" + route;
            }

            return string.Empty;
        }

        private static bool IsKnownApiBasePath(string path)
        {
            var normalized = (path ?? string.Empty).Trim('/').ToLowerInvariant();
            if (normalized == "v1"
                || normalized == "v1beta"
                || normalized == "v2"
                || normalized == "v3"
                || normalized == "v4")
            {
                return true;
            }

            return normalized.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/v2", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/v3", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/v4", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/compatible-mode/v1", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/api/v3", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/api/paas/v4", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/api/coding/paas/v4", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/paas/v4", StringComparison.OrdinalIgnoreCase);
        }

        private static HttpClient CreateHttpClient(SmartTranslateOptions options)
        {
            var proxy = ResolveProxy(options.HttpProxy);
            if (proxy == null)
            {
                return new HttpClient { Timeout = RequestTimeout };
            }

            return new HttpClient(new HttpClientHandler
            {
                UseProxy = true,
                Proxy = proxy
            })
            {
                Timeout = RequestTimeout
            };
        }

        private static IWebProxy? ResolveProxy(string proxy)
        {
            var text = (proxy ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (!text.Contains("://"))
            {
                text = "http://" + text;
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            {
                throw new InvalidOperationException("HTTP proxy address is invalid.");
            }

            return new WebProxy(uri);
        }
    }
}
