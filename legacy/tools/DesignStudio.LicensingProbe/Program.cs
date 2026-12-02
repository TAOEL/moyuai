using System;
using System.IO;

namespace DesignStudio.LicensingProbe
{
    // Command-line probe. Offline authorization has been retired; the only
    // supported mode is the online Cloud probe.
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 2 && string.Equals(args[0], "--cloud", StringComparison.Ordinal))
            {
                return CloudProbe.Run(args[1]);
            }
            Console.WriteLine("Usage: DesignStudio.LicensingProbe --cloud <config.json>");
            Console.WriteLine("Offline authorization has been removed; there is no offline probe.");
            return 2;
        }
    }
}
