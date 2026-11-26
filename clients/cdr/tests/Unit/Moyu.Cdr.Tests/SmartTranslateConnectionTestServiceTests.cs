using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Core.Tools.SmartTranslate;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class SmartTranslateConnectionTestServiceTests
    {
        [TestMethod]
        public async Task TestAsyncCallsTranslationClientWithLightweightProbe()
        {
            var client = new FakeTranslationClient();
            var service = new SmartTranslateConnectionTestService(client);

            var result = await service.TestAsync(new SmartTranslateOptions
            {
                Provider = "DeepSeek",
                Endpoint = "https://api.deepseek.com/v1/chat/completions",
                Model = "deepseek-chat",
                ApiKey = "sk-demo",
                ApiFormat = "OpenAI",
                HttpProxy = "127.0.0.1:7890"
            }, CancellationToken.None);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(0, client.TranslateCallCount);
            Assert.AreEqual(1, client.TestCallCount);
            Assert.AreEqual("QuickTranslate", client.LastOptions!.Mode);
            Assert.AreEqual("hello", client.LastOptions.InputText);
            Assert.AreEqual("DeepSeek", client.LastOptions.Provider);
            Assert.AreEqual("deepseek-chat", client.LastOptions.Model);
            Assert.AreEqual("sk-demo", client.LastOptions.ApiKey);
            Assert.AreEqual("OpenAI", client.LastOptions.ApiFormat);
            Assert.AreEqual("127.0.0.1:7890", client.LastOptions.HttpProxy);
        }

        [TestMethod]
        public async Task TestAsyncReturnsFailureWhenClientThrows()
        {
            var service = new SmartTranslateConnectionTestService(new FakeTranslationClient(new InvalidOperationException("401 Unauthorized")));

            var result = await service.TestAsync(new SmartTranslateOptions
            {
                Endpoint = "https://example.test/v1/chat/completions",
                Model = "demo",
                ApiKey = "bad-key"
            }, CancellationToken.None);

            Assert.IsFalse(result.Success);
            StringAssert.Contains(result.Message, "401 Unauthorized");
        }

        [TestMethod]
        public async Task TestAsyncReturnsFailureWhenCanceled()
        {
            var source = new CancellationTokenSource();
            source.Cancel();
            var service = new SmartTranslateConnectionTestService(new FakeTranslationClient());

            var result = await service.TestAsync(new SmartTranslateOptions
            {
                Endpoint = "https://example.test/v1/chat/completions",
                Model = "demo",
                ApiKey = "demo-key"
            }, source.Token);

            Assert.IsFalse(result.Success);
            StringAssert.Contains(result.Message, "取消");
        }

        private sealed class FakeTranslationClient : ITranslationClient
        {
            private readonly Exception? _exception;

            public FakeTranslationClient(Exception? exception = null)
            {
                _exception = exception;
            }

            public int TranslateCallCount { get; private set; }
            public int TestCallCount { get; private set; }
            public SmartTranslateOptions? LastOptions { get; private set; }

            public Task<SmartTranslateResult> TranslateAsync(SmartTranslateOptions options, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                TranslateCallCount++;
                LastOptions = options;
                if (_exception != null)
                {
                    throw _exception;
                }

                return Task.FromResult(new SmartTranslateResult("OK", options.Provider, options.Model));
            }

            public Task<SmartTranslateResult> ExtractTextFromImageAsync(SmartTranslateOptions options, string imageData, string mimeType, CancellationToken token)
            {
                throw new NotSupportedException();
            }

            public Task TestConnectionAsync(SmartTranslateOptions options, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                TestCallCount++;
                LastOptions = options;
                if (_exception != null)
                {
                    throw _exception;
                }

                return Task.CompletedTask;
            }
        }
    }
}
