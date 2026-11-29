namespace PcHealth.Core.Startup;

/// <summary>
/// Windows (and Task Manager's Startup tab) records whether each startup
/// program is enabled in a small binary value under
/// <c>Explorer\StartupApproved</c>. The program's own entry is left exactly as
/// it was, so disabling is always reversible. This class reads and writes
/// that value the same way Task Manager does.
/// </summary>
public static class StartupApproval
{
    /// <summary>
    /// No value means enabled. Otherwise the low bit of the first byte is the
    /// switch: 0x02 / 0x06 enabled, 0x03 / 0x07 disabled.
    /// </summary>
    public static bool IsEnabled(byte[]? value) => value is null || value.Length == 0 || (value[0] & 1) == 0;

    public static byte[] EnabledValue() => [0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>Disabled flag plus the time it was disabled, which Task Manager shows.</summary>
    public static byte[] DisabledValue(DateTime utcNow)
    {
        var value = new byte[12];
        value[0] = 0x03;
        BitConverter.GetBytes(utcNow.ToFileTimeUtc()).CopyTo(value, 4);
        return value;
    }

    /// <summary>
    /// Pulls the program path out of a startup command line, e.g.
    /// <c>"C:\Program Files\App\app.exe" --minimized</c> or
    /// <c>C:\Tools\tool.exe /background</c>.
    /// </summary>
    public static string? ExecutablePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        if (text.StartsWith('"'))
        {
            int end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : text.Trim('"');
        }

        int exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0)
        {
            return text[..(exe + 4)];
        }

        int space = text.IndexOf(' ');
        return space > 0 ? text[..space] : text;
    }
}
