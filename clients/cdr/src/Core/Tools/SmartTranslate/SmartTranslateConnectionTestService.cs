using System;
using System.Threading;
using System.Threading.Tasks;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateConnectionTestService
    {
        private readonly ITranslationClient _client;

        public SmartTranslateConnectionTestService(ITranslationClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public async Task<SmartTranslateConnectionTestResult> TestAsync(SmartTranslateOptions options, CancellationToken token)
        {
            if (options == null)
            {
                return SmartTranslateConnectionTestResult.Fail("模型配置为空。");
            }

            try
            {
                await _client.TestConnectionAsync(new SmartTranslateOptions
                {
                    Mode = "QuickTranslate",
                    SourceLanguage = "auto",
                    TargetLanguage = "en",
                    InputText = "hello",
                    Provider = options.Provider,
                    Endpoint = options.Endpoint,
                    Model = options.Model,
                    ApiKey = options.ApiKey,
                    ApiFormat = options.ApiFormat,
                    HttpProxy = options.HttpProxy
                }, token).ConfigureAwait(false);

                return SmartTranslateConnectionTestResult.Ok();
            }
            catch (OperationCanceledException)
            {
                return SmartTranslateConnectionTestResult.Fail("连接测试已超时或取消。");
            }
            catch (Exception ex)
            {
                return SmartTranslateConnectionTestResult.Fail(NormalizeMessage(ex.Message));
            }
        }

        private static string NormalizeMessage(string message)
        {
            var text = (message ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return "连接测试失败，请检查接口地址、模型 ID 和 API Key。";
            }

            return text.Length > 220 ? text.Substring(0, 220) + "..." : text;
        }
    }

    public sealed class SmartTranslateConnectionTestResult
    {
        private SmartTranslateConnectionTestResult(bool success, string message)
        {
            Success = success;
            Message = message ?? string.Empty;
        }

        public bool Success { get; }
        public string Message { get; }

        public static SmartTranslateConnectionTestResult Ok()
        {
            return new SmartTranslateConnectionTestResult(true, "连接成功。");
        }

        public static SmartTranslateConnectionTestResult Fail(string message)
        {
            return new SmartTranslateConnectionTestResult(false, message);
        }
    }
}
