using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Moyu.Cdr.Infrastructure.Shell
{
    public static class ExplorerFolderService
    {
        private const int WindowShowRestore = 9;

        public static string NormalizeFolderPath(string folder)
        {
            var fullPath = Path.GetFullPath(folder.Trim());
            var root = Path.GetPathRoot(fullPath);
            if (!string.IsNullOrEmpty(root) && string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }

            return fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        public static void OpenOrActivate(string folder)
        {
            var normalizedFolder = NormalizeFolderPath(folder);
            if (TryActivateExistingExplorerFolder(normalizedFolder))
            {
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = QuoteArgument(normalizedFolder),
                WindowStyle = ProcessWindowStyle.Normal
            });

            TryActivateExplorerFolderWithRetry(normalizedFolder);
        }

        private static bool TryActivateExplorerFolderWithRetry(string normalizedFolder)
        {
            for (var attempt = 0; attempt < 12; attempt++)
            {
                Thread.Sleep(100);
                if (TryActivateExistingExplorerFolder(normalizedFolder))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryActivateExistingExplorerFolder(string normalizedFolder)
        {
            object? shell = null;
            object? windows = null;
            try
            {
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null)
                {
                    return false;
                }

                shell = Activator.CreateInstance(shellType);
                if (shell == null)
                {
                    return false;
                }

                dynamic shellDynamic = shell;
                windows = shellDynamic.Windows();
                if (windows == null)
                {
                    return false;
                }

                dynamic windowsDynamic = windows;
                var count = Convert.ToInt32(windowsDynamic.Count);
                for (var index = 0; index < count; index++)
                {
                    object? window = null;
                    try
                    {
                        window = windowsDynamic.Item(index);
                        if (window == null)
                        {
                            continue;
                        }

                        var folderPath = TryGetExplorerFolderPath(window);
                        if (!string.Equals(folderPath, normalizedFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var hwnd = TryGetExplorerWindowHandle(window);
                        if (hwnd == IntPtr.Zero)
                        {
                            return false;
                        }

                        RestoreAndActivateWindow(hwnd);
                        return true;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        ReleaseComObject(window);
                    }
                }
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseComObject(windows);
                ReleaseComObject(shell);
            }

            return false;
        }

        private static string? TryGetExplorerFolderPath(object window)
        {
            object? document = null;
            object? folder = null;
            object? self = null;
            try
            {
                dynamic windowDynamic = window;
                document = windowDynamic.Document;
                dynamic documentDynamic = document;
                folder = documentDynamic.Folder;
                dynamic folderDynamic = folder;
                self = folderDynamic.Self;
                dynamic selfDynamic = self;
                string? path = selfDynamic.Path as string;
                if (path == null || path.Trim().Length == 0)
                {
                    return null;
                }

                return NormalizeFolderPath(path);
            }
            catch
            {
                return null;
            }
            finally
            {
                ReleaseComObject(self);
                ReleaseComObject(folder);
                ReleaseComObject(document);
            }
        }

        private static IntPtr TryGetExplorerWindowHandle(object window)
        {
            try
            {
                dynamic windowDynamic = window;
                var hwnd = Convert.ToInt64(windowDynamic.HWND);
                return hwnd == 0 ? IntPtr.Zero : new IntPtr(hwnd);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        private static void RestoreAndActivateWindow(IntPtr hwnd)
        {
            ShowWindow(hwnd, WindowShowRestore);
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }

        private static void ReleaseComObject(object? value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                Marshal.ReleaseComObject(value);
            }
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
