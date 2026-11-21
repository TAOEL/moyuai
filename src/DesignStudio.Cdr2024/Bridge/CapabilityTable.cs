using System;
using System.Collections.Generic;

namespace DesignStudio.Cdr2024.Bridge
{
    internal sealed class CapabilityTable
    {
        internal const string DiagnosticOverrideVariable = "DESIGNSTUDIO_DISABLED_CAPABILITIES";

        private static readonly string[] AllCommands =
        {
            "host.getSnapshot",
            "host.createRectangle",
            "host.modifySelection",
            "events.subscribe",
            "events.unsubscribe",
            "font.list",
            "text.list",
            "text.replaceFont",
            "text.fitSize",
            "text.setFillColor"
        };

        private readonly HashSet<string> _enabled;

        private CapabilityTable(HashSet<string> enabled)
        {
            _enabled = enabled;
        }

        internal bool HasOverride
        {
            get { return _enabled.Count != AllCommands.Length; }
        }

        internal static CapabilityTable Cdr2024()
        {
            var enabled = new HashSet<string>(StringComparer.Ordinal);
            foreach (var command in AllCommands)
            {
                enabled.Add(command);
            }

#if DESIGNSTUDIO_M2_DEGRADE_CREATE
            // Test-only build: exercises the real-host UI downgrade path.
            enabled.Remove("host.createRectangle");
#endif

            // Diagnostic-only override. It can only remove capabilities, never add them.
            // Used by the M2 temporary-host test to exercise the UI downgrade path.
            var overrideValue = Environment.GetEnvironmentVariable(DiagnosticOverrideVariable);
            if (!string.IsNullOrWhiteSpace(overrideValue))
            {
                foreach (var raw in overrideValue.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var command = raw.Trim();
                    if (Array.IndexOf(AllCommands, command) >= 0)
                    {
                        enabled.Remove(command);
                    }
                }
            }

            return new CapabilityTable(enabled);
        }

        internal string[] Commands()
        {
            var commands = new List<string>(_enabled.Count);
            foreach (var command in AllCommands)
            {
                if (_enabled.Contains(command))
                {
                    commands.Add(command);
                }
            }
            return commands.ToArray();
        }

        internal bool IsKnownCommand(string command)
        {
            return Array.IndexOf(AllCommands, command) >= 0;
        }

        internal bool IsEnabled(string command)
        {
            return _enabled.Contains(command);
        }
    }
}
