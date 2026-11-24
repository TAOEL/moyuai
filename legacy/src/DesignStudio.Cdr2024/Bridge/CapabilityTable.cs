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

        // 自动化冒烟专用命令：建空白文档、造美术字。
        // 为什么单独列：它们只服务于 selftest 通道，正常版面板不该看到，也不该有人误用。
        private static readonly string[] DevCommands =
        {
            "host.devCreateDocument",
            "host.devCreateText",
            "host.devWriteSelftestResult"
        };

        private readonly HashSet<string> _enabled;
        private readonly string[] _known;

        private CapabilityTable(HashSet<string> enabled, string[] known)
        {
            _enabled = enabled;
            _known = known;
        }

        internal bool HasOverride
        {
            get { return _enabled.Count != _known.Length; }
        }

        internal static CapabilityTable Cdr2024(bool includeDevCommands = false)
        {
            var known = new List<string>(AllCommands);
            if (includeDevCommands)
            {
                known.AddRange(DevCommands);
            }

            var enabled = new HashSet<string>(StringComparer.Ordinal);
            foreach (var command in known)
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
                    if (known.Contains(command))
                    {
                        enabled.Remove(command);
                    }
                }
            }

            return new CapabilityTable(enabled, known.ToArray());
        }

        internal string[] Commands()
        {
            var commands = new List<string>(_enabled.Count);
            foreach (var command in _known)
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
            return Array.IndexOf(_known, command) >= 0;
        }

        internal bool IsEnabled(string command)
        {
            return _enabled.Contains(command);
        }
    }
}
