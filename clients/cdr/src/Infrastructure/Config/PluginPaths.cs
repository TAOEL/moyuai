using System;
using System.IO;

namespace Moyu.Cdr.Infrastructure.Config
{
    public static class PluginPaths
    {
        public const string ProductDirectoryName = "Moyu.Cdr";
        public const string ConfigDirectoryName = "Config";
        public const string LogsDirectoryName = "Logs";
        public const string SettingsFileName = "settings.json";

        // 旧品牌目录名：更名后首次启动把旧设置复制到新目录，旧目录保留不删，老用户配置不丢。
        public const string LegacyProductDirectoryName = "QiTuCDR";

        public static void MigrateLegacySettings()
        {
            MigrateLegacySettings(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }

        // 重载供单元测试注入临时目录；生产走上面的无参版本，避免测试污染真实用户配置目录。
        public static void MigrateLegacySettings(string localAppDataRoot)
        {
            var legacySettings = Path.Combine(
                localAppDataRoot,
                LegacyProductDirectoryName,
                ConfigDirectoryName,
                SettingsFileName);
            var target = Path.Combine(
                localAppDataRoot,
                ProductDirectoryName,
                ConfigDirectoryName,
                SettingsFileName);
            if (File.Exists(legacySettings) && !File.Exists(target))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(legacySettings, target);
            }
        }

        public static string GetRootDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                ProductDirectoryName);
        }

        public static string GetConfigDirectory()
        {
            return Path.Combine(GetRootDirectory(), ConfigDirectoryName);
        }

        public static string GetLogDirectory()
        {
            return Path.Combine(GetRootDirectory(), LogsDirectoryName);
        }

        public static string GetSettingsFilePath()
        {
            return Path.Combine(GetConfigDirectory(), SettingsFileName);
        }
    }
}
