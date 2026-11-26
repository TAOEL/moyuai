using System.Reflection;
using System.Net.Http;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Tools.SmartTranslate;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class OpenAICompatibleTranslationClientTests
    {
        [TestMethod]
        public void KimiK2TextRequestsUseProviderRequiredTemperature()
        {
            var body = InvokeBuildTextRequestBody(new SmartTranslateOptions
            {
                Provider = "Kimi (K2.6)",
                Model = "kimi-k2.6",
                Mode = "QuickTranslate",
                InputText = "hello"
            });

            Assert.AreEqual(1.0, body.Value<double>("temperature"));
        }

        [TestMethod]
        public void KimiK2ImageRequestsUseProviderRequiredTemperature()
        {
            var body = InvokeBuildImageTextRequestBody(new SmartTranslateOptions
            {
                Provider = "Kimi (K2.6)",
                Model = "kimi-k2.6"
            });

            Assert.AreEqual(1.0, body.Value<double>("temperature"));
        }

        [TestMethod]
        public void CustomProviderKimiK2RequestsStillUseRequiredTemperature()
        {
            var body = InvokeBuildImageTextRequestBody(new SmartTranslateOptions
            {
                Provider = "自定义模型",
                Model = "kimi-k2.7-code"
            });

            Assert.AreEqual(1.0, body.Value<double>("temperature"));
        }

        [TestMethod]
        public void NonKimiModelsKeepOriginalTemperatures()
        {
            var translate = InvokeBuildTextRequestBody(new SmartTranslateOptions
            {
                Provider = "DeepSeek (V4)",
                Model = "deepseek-chat",
                Mode = "QuickTranslate",
                InputText = "hello"
            });
            var polish = InvokeBuildTextRequestBody(new SmartTranslateOptions
            {
                Provider = "DeepSeek (V4)",
                Model = "deepseek-chat",
                Mode = "Polish",
                InputText = "hello"
            });
            var image = InvokeBuildImageTextRequestBody(new SmartTranslateOptions
            {
                Provider = "MiniMax (M3)",
                Model = "MiniMax-M3"
            });

            Assert.AreEqual(0.2, translate.Value<double>("temperature"));
            Assert.AreEqual(0.7, polish.Value<double>("temperature"));
            Assert.AreEqual(0.1, image.Value<double>("temperature"));
        }

        [TestMethod]
        public void OpenAiBaseEndpointIsExpandedToChatCompletions()
        {
            var endpoint = InvokeResolveEndpoint(new SmartTranslateOptions
            {
                Endpoint = "https://api.deepseek.com/v1"
            }, "chat/completions");

            Assert.AreEqual("https://api.deepseek.com/v1/chat/completions", endpoint);
        }

        [TestMethod]
        public void RootOpenAiEndpointIsExpandedToVersionedChatCompletions()
        {
            var endpoint = InvokeResolveEndpoint(new SmartTranslateOptions
            {
                Endpoint = "https://api.openai.com"
            }, "chat/completions");

            Assert.AreEqual("https://api.openai.com/v1/chat/completions", endpoint);
        }

        [TestMethod]
        public void ProviderBaseEndpointsAreExpandedToChatCompletions()
        {
            Assert.AreEqual(
                "https://api.minimax.io/v1/chat/completions",
                InvokeResolveEndpoint(new SmartTranslateOptions
                {
                    Endpoint = "https://api.minimax.io/v1"
                }, "chat/completions"));
            Assert.AreEqual(
                "https://ark.cn-beijing.volces.com/api/v3/chat/completions",
                InvokeResolveEndpoint(new SmartTranslateOptions
                {
                    Endpoint = "https://ark.cn-beijing.volces.com/api/v3"
                }, "chat/completions"));
            Assert.AreEqual(
                "https://open.bigmodel.cn/api/paas/v4/chat/completions",
                InvokeResolveEndpoint(new SmartTranslateOptions
                {
                    Endpoint = "https://open.bigmodel.cn/api/paas/v4"
                }, "chat/completions"));
            Assert.AreEqual(
                "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions",
                InvokeResolveEndpoint(new SmartTranslateOptions
                {
                    Endpoint = "https://dashscope.aliyuncs.com/compatible-mode/v1"
                }, "chat/completions"));
        }

        [TestMethod]
        public void CompleteChatCompletionEndpointIsNotExpandedAgain()
        {
            var endpoint = InvokeResolveEndpoint(new SmartTranslateOptions
            {
                Endpoint = "https://apihub.agnes-ai.com/v1/chat/completions"
            }, "chat/completions");

            Assert.AreEqual("https://apihub.agnes-ai.com/v1/chat/completions", endpoint);
        }

        [TestMethod]
        public void CompleteChatCompletionEndpointResolvesModelsEndpoint()
        {
            var endpoint = OpenAICompatibleTranslationClient.NormalizeEndpointForUi(
                "https://apihub.agnes-ai.com/v1/chat/completions",
                "models");

            Assert.AreEqual("https://apihub.agnes-ai.com/v1/models", endpoint);
        }

        [TestMethod]
        public void ConnectionTestRequestUsesTinyOpenAiChatCompletionBody()
        {
            var method = typeof(OpenAICompatibleTranslationClient).GetMethod("BuildConnectionTestRequestBody", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            var body = (JObject)method!.Invoke(null, new object[]
            {
                new SmartTranslateOptions
                {
                    Model = "deepseek-chat"
                }
            })!;

            Assert.AreEqual("deepseek-chat", body.Value<string>("model"));
            Assert.IsNull(body["temperature"]);
            Assert.IsNull(body["max_tokens"]);
            Assert.AreEqual("Reply with OK only.", body["messages"]![0]!["content"]!.Value<string>());
            Assert.AreEqual("OK", body["messages"]![1]!["content"]!.Value<string>());
        }

        [TestMethod]
        public void OcrLayoutJsonResponseParsesTextAndLineBounds()
        {
            var method = GetTryParseOcrLayoutMethod(3);
            Assert.IsNotNull(method);
            var args = new object[]
            {
                "```json\n{\"text\":\"A\\nB\",\"lines\":[{\"text\":\"A\",\"left\":10,\"top\":20,\"width\":80,\"height\":18,\"confidence\":0.95,\"color\":\"#111111\"},{\"text\":\"B\",\"left\":12,\"top\":50,\"width\":70,\"height\":20}]}\n```",
                string.Empty,
                null!
            };

            var parsed = (bool)method!.Invoke(null, args)!;
            var text = (string)args[1];
            var lines = (System.Collections.Generic.IReadOnlyList<Moyu.Cdr.Core.Host.SmartTranslateOcrTextLine>)args[2]!;

            Assert.IsTrue(parsed);
            Assert.AreEqual("A\nB", text);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(10, lines[0].Left);
            Assert.AreEqual(18, lines[0].Height);
            Assert.AreEqual("#111111", lines[0].Color);
        }

        [TestMethod]
        public void OcrLayoutJsonResponseParsesBoxPolygonAndCoordinateSystem()
        {
            var method = GetTryParseOcrLayoutMethod(4);
            Assert.IsNotNull(method);
            var args = new object[]
            {
                "{\"text\":\"A\\nB\",\"coordinateSystem\":\"normalized_0_1000\",\"lines\":[{\"text\":\"A\",\"bbox\":[10,20,110,50]},{\"text\":\"B\",\"polygon\":[[12,60],[102,60],[102,84],[12,84]]}]}",
                string.Empty,
                null!,
                string.Empty
            };

            var parsed = (bool)method!.Invoke(null, args)!;
            var lines = (System.Collections.Generic.IReadOnlyList<SmartTranslateOcrTextLine>)args[2]!;

            Assert.IsTrue(parsed);
            Assert.AreEqual("normalized_0_1000", args[3]);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(10, lines[0].Left);
            Assert.AreEqual(100, lines[0].Width);
            Assert.AreEqual(12, lines[1].Left);
            Assert.AreEqual(24, lines[1].Height);
        }

        [TestMethod]
        public void ProxyAddressWithoutSchemeUsesHttp()
        {
            var proxy = InvokeResolveProxy("127.0.0.1:7890");

            Assert.IsNotNull(proxy);
            Assert.AreEqual(new System.Uri("http://127.0.0.1:7890/"), proxy!.GetProxy(new System.Uri("https://example.test")));
        }

        private static JObject InvokeBuildTextRequestBody(SmartTranslateOptions options)
        {
            var method = typeof(OpenAICompatibleTranslationClient).GetMethod("BuildTextRequestBody", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            return (JObject)method!.Invoke(null, new object[] { options })!;
        }

        private static JObject InvokeBuildImageTextRequestBody(SmartTranslateOptions options)
        {
            var method = typeof(OpenAICompatibleTranslationClient).GetMethod("BuildImageTextRequestBody", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            return (JObject)method!.Invoke(null, new object[] { options, "aGVsbG8=", "image/png" })!;
        }

        private static string InvokeResolveEndpoint(SmartTranslateOptions options, string defaultRoute)
        {
            var method = typeof(OpenAICompatibleTranslationClient).GetMethod("ResolveEndpoint", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            return (string)method!.Invoke(null, new object[] { options.Endpoint })!;
        }

        private static System.Net.IWebProxy? InvokeResolveProxy(string proxy)
        {
            var method = typeof(OpenAICompatibleTranslationClient).GetMethod("ResolveProxy", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            return (System.Net.IWebProxy?)method!.Invoke(null, new object[] { proxy });
        }

        private static MethodInfo GetTryParseOcrLayoutMethod(int parameterCount)
        {
            return typeof(OpenAICompatibleTranslationClient)
                .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(method => method.Name == "TryParseOcrLayout" && method.GetParameters().Length == parameterCount);
        }
    }
}
