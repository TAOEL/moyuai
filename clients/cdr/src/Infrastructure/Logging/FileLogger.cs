using System;
using System.IO;
using Moyu.Cdr.Infrastructure.Config;

namespace Moyu.Cdr.Infrastructure.Logging
{
    public sealed class FileLogger : ILogger
    {
        private static readonly object Sync = new object();
        private readonly string _logFile;

        public FileLogger(string? baseDirectory = null)
        {
            var root = baseDirectory ?? PluginPaths.GetLogDirectory();

            Directory.CreateDirectory(root);
            _logFile = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd") + ".log");
        }

        public void Info(string message) => Write("INFO", message, null);

        public void Warn(string message) => Write("WARN", message, null);

        public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

        private void Write(string level, string message, Exception? exception)
        {
            var line = $"{DateTimeOffset.Now:O} [{level}] {message}";
            if (exception != null)
            {
                line += Environment.NewLine + exception;
            }

            try
            {
                lock (Sync)
                {
                    using (var stream = new FileStream(_logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    using (var writer = new StreamWriter(stream))
                    {
                        writer.WriteLine(line);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
