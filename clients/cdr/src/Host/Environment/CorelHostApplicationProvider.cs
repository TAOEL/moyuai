using System;

namespace Moyu.Cdr.Host.Environment
{
    internal static class CorelHostApplicationProvider
    {
        private static readonly object Sync = new object();
        private static object? s_application;

        public static object? Current
        {
            get
            {
                lock (Sync)
                {
                    return s_application;
                }
            }
        }

        public static bool HasApplication => Current != null;

        public static void Set(object? application)
        {
            lock (Sync)
            {
                s_application = application;
            }
        }

        public static void Clear(object? expectedApplication = null)
        {
            lock (Sync)
            {
                if (expectedApplication != null && !ReferenceEquals(s_application, expectedApplication))
                {
                    return;
                }

                s_application = null;
            }
        }
    }
}
