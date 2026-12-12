using System.Globalization;

namespace Fwdtt.Installation;

internal static class InstallerExitEvent
{
    internal static string Name(int processId, long started) =>
        string.Format(CultureInfo.InvariantCulture, @"Global\Fwdtt.InstallerExit.v1.{0}.{1}", processId, started);
}
