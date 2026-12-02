using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.Environment
{
    internal static class CorelApplicationResolver
    {
        public static object? TryResolveCurrentVersionApplication(ILogger logger, int attempts = 1, int retryDelayMs = 0)
        {
            var majorVersion = DetectCurrentCorelMajorVersion();
            if (string.IsNullOrWhiteSpace(majorVersion))
            {
                logger.Warn("CorelDRAW application resolver skipped: current process version could not be detected.");
                return null;
            }

            var targetMajorVersion = majorVersion ?? string.Empty;
            var safeAttempts = Math.Max(1, attempts);
            for (var attempt = 1; attempt <= safeAttempts; attempt++)
            {
                var resolved = TryGetActiveObject("CorelDRAW.Application." + targetMajorVersion, logger)
                    ?? TryGetActiveObject("CorelDRAW.Graphic." + targetMajorVersion, logger)
                    ?? TryGetVersionMatchedActiveObject("CorelDRAW.Application", targetMajorVersion, logger)
                    ?? TryGetFromRunningObjectTable(targetMajorVersion, logger);

                if (resolved != null)
                {
                    return resolved;
                }

                if (attempt < safeAttempts && retryDelayMs > 0)
                {
                    Thread.Sleep(retryDelayMs);
                }
            }

            logger.Warn("CorelDRAW application resolver did not find version " + targetMajorVersion + " after " + safeAttempts + " attempt(s).");
            return null;
        }

        private static string? DetectCurrentCorelMajorVersion()
        {
            try
            {
                var path = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(path))
                {
                    return null;
                }

                var marker = "CorelDRAW Graphics Suite\\";
                var index = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                {
                    return null;
                }

                var start = index + marker.Length;
                var end = path.IndexOf('\\', start);
                return end > start ? path.Substring(start, end - start) : null;
            }
            catch
            {
                return null;
            }
        }

        private static object? TryGetActiveObject(string progId, ILogger logger)
        {
            try
            {
                var application = Marshal.GetActiveObject(progId);
                if (application == null)
                {
                    return null;
                }

                if (!HasCurrentProcessMainWindow(application))
                {
                    logger.Warn("CorelDRAW application resolver rejected " + progId + " because it does not belong to the current CorelDRAW process.");
                    ReleaseComObject(application);
                    return null;
                }

                logger.Info("CorelDRAW application resolver connected: " + progId);
                return application;
            }
            catch (Exception ex)
            {
                logger.Warn("CorelDRAW application resolver failed for " + progId + ": " + ex.Message);
                return null;
            }
        }

        private static object? TryGetVersionMatchedActiveObject(string progId, string majorVersion, ILogger logger)
        {
            object? application = null;

            try
            {
                application = Marshal.GetActiveObject(progId);
                if (application == null)
                {
                    return null;
                }

                if (HasCurrentProcessMainWindow(application))
                {
                    logger.Info("CorelDRAW application resolver connected through version-matched ProgID: " + progId);
                    return application;
                }

                logger.Warn("CorelDRAW application resolver rejected " + progId + " because it does not belong to the current CorelDRAW process/version " + majorVersion + ".");
                ReleaseComObject(application);
                return null;
            }
            catch (Exception ex)
            {
                logger.Warn("CorelDRAW application resolver failed for version-matched " + progId + ": " + ex.Message);
                ReleaseComObject(application);
                return null;
            }
        }

        private static object? TryGetFromRunningObjectTable(string majorVersion, ILogger logger)
        {
            IRunningObjectTable? rot = null;
            IEnumMoniker? enumMoniker = null;
            IBindCtx? bindContext = null;

            try
            {
                GetRunningObjectTable(0, out rot);
                CreateBindCtx(0, out bindContext);
                rot.EnumRunning(out enumMoniker);

                var monikers = new IMoniker[1];
                while (enumMoniker.Next(1, monikers, IntPtr.Zero) == 0)
                {
                    var moniker = monikers[0];
                    try
                    {
                        var displayName = GetDisplayName(bindContext, moniker);
                        rot.GetObject(moniker, out var candidate);
                        if (candidate == null)
                        {
                            continue;
                        }

                        if (!HasCurrentProcessMainWindow(candidate))
                        {
                            if (!string.IsNullOrWhiteSpace(displayName)
                                && displayName.IndexOf("Corel", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                logger.Warn("CorelDRAW ROT candidate rejected: " + displayName);
                            }

                            ReleaseComObject(candidate);
                            continue;
                        }

                        logger.Info("CorelDRAW application resolver connected through ROT: " + displayName);
                        return candidate;
                    }
                    catch (Exception ex)
                    {
                        logger.Warn("CorelDRAW ROT candidate skipped: " + ex.Message);
                    }
                    finally
                    {
                        ReleaseComObject(moniker);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn("CorelDRAW ROT resolver failed: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(enumMoniker);
                ReleaseComObject(bindContext);
                ReleaseComObject(rot);
            }

            return null;
        }

        private static bool HasCurrentProcessMainWindow(object candidate)
        {
            try
            {
                dynamic app = candidate;
                var handleValue = app.MainWindowHandle;
                var handle = ToIntPtr(handleValue);
                if (handle == IntPtr.Zero)
                {
                    return false;
                }

                uint processId;
                GetWindowThreadProcessId(handle, out processId);
                return processId == (uint)Process.GetCurrentProcess().Id;
            }
            catch
            {
                return false;
            }
        }

        private static IntPtr ToIntPtr(object? value)
        {
            if (value == null)
            {
                return IntPtr.Zero;
            }

            if (value is IntPtr pointer)
            {
                return pointer;
            }

            try
            {
                return new IntPtr(Convert.ToInt64(value));
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        private static string GetDisplayName(IBindCtx? bindContext, IMoniker moniker)
        {
            if (bindContext == null)
            {
                return string.Empty;
            }

            try
            {
                moniker.GetDisplayName(bindContext, null, out var displayName);
                return displayName ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void ReleaseComObject(object? value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                Marshal.ReleaseComObject(value);
            }
        }

        [DllImport("ole32.dll", PreserveSig = false)]
        private static extern void GetRunningObjectTable(int reserved, out IRunningObjectTable prot);

        [DllImport("ole32.dll", PreserveSig = false)]
        private static extern void CreateBindCtx(int reserved, out IBindCtx ppbc);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}
