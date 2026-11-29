using System.Text.RegularExpressions;

namespace PcHealth.Core.Health;

public static partial class PowerCfg
{
    /// <summary>
    /// Reads the plan name from <c>powercfg /getactivescheme</c> output, e.g.
    /// "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)".
    /// </summary>
    public static string? ParseActiveScheme(string output)
    {
        var match = SchemeName().Match(output);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    [GeneratedRegex(@"[0-9a-fA-F\-]{36}\s+\((.+)\)")]
    private static partial Regex SchemeName();
}
