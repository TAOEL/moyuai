using System;
using System.IO;
using System.Security.Cryptography;

namespace Moyu.Cdr.Licensing
{
    // 旧品牌目录（DesignStudio）到墨鱼目录的一次性状态搬运。
    // 为什么是复制而不是移动：旧插件的文件归旧插件所有，退役前不删除；
    // 迁移失败时保留旧文件，调用方按“没有旧状态”回退（重新登录/新建设备），不阻塞宿主启动。
    internal static class LegacyStateMigration
    {
        public static bool TryMigrate(
            string legacyPath,
            string targetPath,
            byte[] legacyEntropy,
            byte[] targetEntropy)
        {
            try
            {
                if (string.IsNullOrEmpty(legacyPath) || string.IsNullOrEmpty(targetPath))
                {
                    return false;
                }
                if (File.Exists(targetPath) || !File.Exists(legacyPath))
                {
                    return false;
                }
                var plaintext = ProtectedData.Unprotect(
                    File.ReadAllBytes(legacyPath), legacyEntropy, DataProtectionScope.CurrentUser);
                AtomicFile.WriteAllBytes(
                    targetPath,
                    ProtectedData.Protect(plaintext, targetEntropy, DataProtectionScope.CurrentUser));
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
