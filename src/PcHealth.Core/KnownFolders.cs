namespace PcHealth.Core;

/// <summary>
/// The system folders cleaners look in. Passed in rather than read directly so
/// tests can point cleaners at a throwaway folder.
/// </summary>
public sealed record KnownFolders(
    string LocalAppData,
    string RoamingAppData,
    string ProgramData,
    string Windows,
    string UserTemp)
{
    public static KnownFolders Current { get; } = new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Path.GetTempPath());

    /// <summary>All folders under one base, for tests.</summary>
    public static KnownFolders Under(string root) => new(
        Path.Combine(root, "LocalAppData"),
        Path.Combine(root, "RoamingAppData"),
        Path.Combine(root, "ProgramData"),
        Path.Combine(root, "Windows"),
        Path.Combine(root, "Temp"));
}
