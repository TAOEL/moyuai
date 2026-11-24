using System;
using System.IO;
using System.Text;

namespace DesignStudio.Cdr2024.Logging
{
    internal static class PocLog
    {
        private static readonly object Sync = new object();
        private static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesignStudio",
            "Logs");

        internal static string LogPath
        {
            get { return Path.Combine(LogDirectory, "cdr2024-poc.log"); }
        }

        internal static void Info(string category, string message)
        {
            Write("INFO", category, message, null);
        }

        internal static void Error(string category, string message, Exception exception)
        {
            Write("ERROR", category, message, exception);
        }

        private static void Write(string level, string category, string message, Exception exception)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(LogDirectory);
                    var line = new StringBuilder()
                        .Append(DateTimeOffset.Now.ToString("o"))
                        .Append(" [").Append(level).Append("] ")
                        .Append(category).Append(": ")
                        .Append(message ?? string.Empty);
                    if (exception != null)
                    {
                        line.Append(" | ").Append(exception.GetType().FullName)
                            .Append(": ").Append(exception.Message);
                    }
                    File.AppendAllText(LogPath, line.Append(Environment.NewLine).ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // Logging must never terminate the CorelDRAW host.
            }
        }
    }
}
