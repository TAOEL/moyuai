using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class RapidOcrProcessClient : ILocalOcrClient
    {
        private const int DefaultTimeoutMs = 90000;
        private readonly string _runtimeRoot;
        private readonly ILogger? _logger;

        public RapidOcrProcessClient(string runtimeRoot, ILogger? logger = null)
        {
            _runtimeRoot = Path.GetFullPath(runtimeRoot ?? string.Empty);
            _logger = logger;
            _logger?.Info(
                "RapidOCR runtime resolved: root=" + _runtimeRoot
                + ", available=" + IsAvailable.ToString());
        }

        public bool IsAvailable
        {
            get
            {
                return File.Exists(Path.Combine(_runtimeRoot, "python.exe"))
                    && File.Exists(Path.Combine(_runtimeRoot, "rapidocr_worker.py"));
            }
        }

        public async Task<SmartTranslateResult> ExtractTextFromImageAsync(
            string imageData,
            string mimeType,
            bool autoCorrect,
            CancellationToken token)
        {
            if (!IsAvailable)
            {
                throw new InvalidOperationException("本地 OCR 组件未安装，请重新安装 Moyu.Cdr 后重试。");
            }

            if (string.IsNullOrWhiteSpace(imageData))
            {
                throw new InvalidOperationException("本地 OCR 没有收到可识别的图像。");
            }

            var tempDirectory = Path.Combine(Path.GetTempPath(), "Moyu.Cdr", "RapidOCR");
            Directory.CreateDirectory(tempDirectory);
            var imagePath = Path.Combine(tempDirectory, Guid.NewGuid().ToString("N") + ResolveExtension(mimeType));

            try
            {
                File.WriteAllBytes(imagePath, Convert.FromBase64String(imageData));
                var payload = await RunWorkerAsync(imagePath, autoCorrect, token).ConfigureAwait(false);
                return ParseResult(payload);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("本地 OCR 收到的图像数据无效。", ex);
            }
            finally
            {
                TryDelete(imagePath);
            }
        }

        private async Task<string> RunWorkerAsync(string imagePath, bool autoCorrect, CancellationToken token)
        {
            var pythonPath = Path.Combine(_runtimeRoot, "python.exe");
            var workerPath = Path.Combine(_runtimeRoot, "rapidocr_worker.py");
            var startInfo = new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = BuildWorkerArguments(workerPath, imagePath, autoCorrect),
                WorkingDirectory = _runtimeRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true })
            {
                if (!process.Start())
                {
                    throw new InvalidOperationException("本地 OCR Worker 无法启动。");
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                var waitTask = Task.Run(() => process.WaitForExit());
                var timeoutTask = Task.Delay(DefaultTimeoutMs, token);
                var completed = await Task.WhenAny(waitTask, timeoutTask).ConfigureAwait(false);

                if (completed != waitTask)
                {
                    TryKill(process);
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException("本地 OCR 识别超时，请检查图像尺寸或本地 OCR 组件。");
                }

                var output = await outputTask.ConfigureAwait(false);
                var error = await errorTask.ConfigureAwait(false);
                if (process.ExitCode != 0)
                {
                    _logger?.Warn("RapidOCR Worker failed: " + error.Trim());
                    throw new InvalidOperationException(
                        string.IsNullOrWhiteSpace(error)
                            ? "本地 OCR Worker 执行失败。"
                            : "本地 OCR Worker 执行失败：" + error.Trim());
                }

                if (string.IsNullOrWhiteSpace(output))
                {
                    throw new InvalidOperationException("本地 OCR Worker 返回了空结果。");
                }

                return output.Trim();
            }
        }

        private static SmartTranslateResult ParseResult(string output)
        {
            JObject json;
            try
            {
                json = JObject.Parse(output);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("本地 OCR Worker 返回的 JSON 无效。", ex);
            }

            if (json.Value<bool?>("ok") == false)
            {
                throw new InvalidOperationException(json.Value<string>("error") ?? "本地 OCR 返回失败。");
            }

            var imageWidth = json["image_size"]?.Value<int?>("width") ?? 0;
            var imageHeight = json["image_size"]?.Value<int?>("height") ?? 0;
            var lines = new List<OcrTextLine>();

            foreach (var item in json["items"] as JArray ?? new JArray())
            {
                var text = (item.Value<string>("text") ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                var polygon = ReadPolygon(item["polygon"]);
                var bbox = item["bbox"] as JObject;
                var left = bbox?.Value<double?>("x") ?? 0;
                var top = bbox?.Value<double?>("y") ?? 0;
                var width = bbox?.Value<double?>("w") ?? 0;
                var height = bbox?.Value<double?>("h") ?? 0;

                if (polygon.Count > 0)
                {
                    left = polygon.Min(point => point.X);
                    top = polygon.Min(point => point.Y);
                    width = polygon.Max(point => point.X) - left;
                    height = polygon.Max(point => point.Y) - top;
                }

                if (width <= 0 || height <= 0)
                {
                    continue;
                }

                lines.Add(new OcrTextLine(
                    text,
                    left,
                    top,
                    width,
                    height,
                    item.Value<double?>("score") ?? 0,
                    string.Empty,
                    polygon));
            }

            var document = new OcrDocument(
                imageWidth,
                imageHeight,
                "pixel_top_left",
                lines,
                "RapidOCR");

            var outputText = string.Join(Environment.NewLine, lines.Select(line => line.Text));
            return new SmartTranslateResult(outputText, "RapidOCR", "PP-OCRv5", document);
        }

        private static IReadOnlyList<OcrPoint> ReadPolygon(JToken? token)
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

        private static string ResolveExtension(string mimeType)
        {
            return string.Equals(mimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase)
                ? ".jpg"
                : string.Equals(mimeType, "image/webp", StringComparison.OrdinalIgnoreCase)
                    ? ".webp"
                    : ".png";
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string BuildWorkerArguments(string workerPath, string imagePath, bool autoCorrect)
        {
            return "-I " + QuoteArgument(workerPath)
                + " --image " + QuoteArgument(imagePath)
                + " --auto-correct " + (autoCorrect ? "true" : "false");
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch
            {
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
