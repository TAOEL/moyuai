using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：生产构建的唯一模块信任根是随云客户端程序集编译/签名的内置材料，
    // 不从模块目录、keyring 缓存或普通环境变量读取。D-04/D-05 审批前内置材料
    // 为空，加载会明确 fail-closed，而不是退回“有文件就信”的路径。
    public static class ModuleRootTrust
    {
        private const string ProductionResourceName = "Moyu.Cdr.Cloud.Trust.root-keys.json";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string LoadProductionRootsJson()
        {
            var assembly = typeof(ModuleRootTrust).Assembly;
            using (var stream = assembly.GetManifestResourceStream(ProductionResourceName))
            {
                if (stream == null)
                {
                    throw new ModuleTrustException(
                        "MODULE_ROOT_KEYS_UNAVAILABLE",
                        "built-in module root public keys are missing");
                }
                using (var reader = new StreamReader(stream, Utf8NoBom, true))
                {
                    var json = reader.ReadToEnd();
                    EnsureUsable(json);
                    return json;
                }
            }
        }

        private static void EnsureUsable(string json)
        {
            IDictionary<string, object> roots;
            try
            {
                roots = Serializer.DeserializeObject(json) as IDictionary<string, object>;
            }
            catch (Exception exception)
            {
                throw new ModuleTrustException(
                    "MODULE_ROOT_KEYS_INVALID",
                    "built-in module root public keys are malformed: " + exception.Message);
            }
            if (roots == null || roots.Count == 0)
            {
                throw new ModuleTrustException(
                    "MODULE_ROOT_KEYS_UNAVAILABLE",
                    "built-in module root public keys are empty; production trust material is not approved");
            }
        }
    }
}
