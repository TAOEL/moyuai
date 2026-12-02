using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class PluginConfigStoreTests
    {
        [TestMethod]
        public void AiModelsNormalizeMigratesLegacySmartTranslateModelWhenConfigured()
        {
            var config = new Moyu.Cdr.Infrastructure.Config.PluginConfig();
            config.SmartTranslate.Provider = "DeepSeek";
            config.SmartTranslate.Endpoint = "https://api.deepseek.com/v1/chat/completions";
            config.SmartTranslate.Model = "deepseek-chat";
            config.SmartTranslate.ApiFormat = "OpenAI";
            config.SmartTranslate.SetApiKey("legacy-key");

            config.Normalize();

            Assert.AreEqual(1, config.AiModels.CustomModels.Count);
            Assert.AreEqual("deepseek-chat", config.AiModels.CustomModels[0].ModelId);
            Assert.AreEqual("OpenAI", config.AiModels.CustomModels[0].ApiFormat);
            Assert.AreEqual("legacy-key", config.AiModels.CustomModels[0].GetApiKey());
            Assert.AreEqual(config.AiModels.CustomModels[0].Id, config.AiModels.DefaultCustomModelId);
            CollectionAssert.Contains(config.AiModels.CustomModels[0].Capabilities, Moyu.Cdr.Infrastructure.Config.AiModelCapabilities.TextTranslate);
            Assert.AreEqual(config.AiModels.CustomModels[0].Id, config.SmartTranslate.SelectedTranslationCustomModelId);
        }

        [TestMethod]
        public void AiModelsNormalizeMigratesLegacyVisionModelAsOcrCapability()
        {
            var config = new Moyu.Cdr.Infrastructure.Config.PluginConfig();
            config.SmartTranslate.VisionProvider = "Kimi";
            config.SmartTranslate.VisionEndpoint = "https://api.moonshot.cn/v1/chat/completions";
            config.SmartTranslate.VisionModel = "kimi-k2.6";
            config.SmartTranslate.SetVisionApiKey("vision-key");

            config.Normalize();

            var model = config.AiModels.CustomModels.Find(item => item.HasCapability(Moyu.Cdr.Infrastructure.Config.AiModelCapabilities.VisionOcr));
            Assert.IsNotNull(model);
            Assert.AreEqual("kimi-k2.6", model!.ModelId);
            Assert.AreEqual("vision-key", model.GetApiKey());
            Assert.AreEqual(model.Id, config.SmartTranslate.SelectedOcrCustomModelId);
        }

        [TestMethod]
        public void CustomAiModelNormalizeKeepsModelMappingsAndAddsPrimaryModel()
        {
            var model = new Moyu.Cdr.Infrastructure.Config.CustomAiModelConfig
            {
                ModelId = "deepseek-chat",
                ModelMappings =
                {
                    new Moyu.Cdr.Infrastructure.Config.AiModelMappingConfig("V4 Pro", "deepseek-v4-pro", 64000)
                }
            };

            model.Normalize();

            Assert.AreEqual(2, model.ModelMappings.Count);
            Assert.AreEqual("deepseek-chat", model.ModelMappings[0].RequestModel);
            Assert.AreEqual("deepseek-v4-pro", model.ModelMappings[1].RequestModel);
            Assert.AreEqual(64000, model.ModelMappings[1].ContextWindow);
        }

        [TestMethod]
        public void CloudConfigNormalizesUrlAndKeepsProductDefault()
        {
            var config = new Moyu.Cdr.Infrastructure.Config.PluginConfig();
            Assert.AreEqual("http://127.0.0.1:3000", config.Cloud.BaseUrl);
            Assert.AreEqual("prod_moyu", config.Cloud.ProductId);

            config.Cloud.BaseUrl = "  https://cloud.example.test/  ";
            config.Cloud.ProductId = "  ";
            config.Normalize();

            Assert.AreEqual("https://cloud.example.test", config.Cloud.BaseUrl);
            Assert.AreEqual("prod_moyu", config.Cloud.ProductId);
        }
    }
}
