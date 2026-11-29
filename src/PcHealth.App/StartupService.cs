using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using PcHealth.Core;
using PcHealth.Core.Startup;

namespace PcHealth.App;

/// <summary>One program that starts when you sign in to Windows.</summary>
public sealed record StartupEntry(
    string Name,
    string Command,
    string Location,
    string? Publisher,
    bool IsEnabled,
    bool NeedsAdmin,
    RegistryHive ApprovedHive,
    string ApprovedKey,
    string ApprovedValueName);

/// <summary>
/// Lists startup programs and turns them on or off. It never deletes or edits
/// a program's own startup entry: it only flips the same on/off switch that
/// Task Manager's Startup tab uses, so every change can be undone there too.
/// </summary>
public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunKey32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    private readonly ActionLog _log;

    public StartupService(ActionLog log)
    {
        _log = log;
    }

    public IReadOnlyList<StartupEntry> List()
    {
        var entries = new List<StartupEntry>();

        AddRegistry(entries, RegistryHive.CurrentUser, RunKey, Approved + "Run", "Registry (you)", needsAdmin: false);
        AddRegistry(entries, RegistryHive.LocalMachine, RunKey, Approved + "Run", "Registry (all users)", needsAdmin: true);
        AddRegistry(entries, RegistryHive.LocalMachine, RunKey32, Approved + "Run32", "Registry (all users, 32-bit)", needsAdmin: true);

        AddFolder(entries, Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            RegistryHive.CurrentUser, "Startup folder (you)", needsAdmin: false);
        AddFolder(entries, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            RegistryHive.LocalMachine, "Startup folder (all users)", needsAdmin: true);

        return entries
            .OrderByDescending(e => e.IsEnabled)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        using var root = RegistryKey.OpenBaseKey(entry.ApprovedHive, RegistryView.Registry64);
        using var key = root.CreateSubKey(entry.ApprovedKey, writable: true);
        var value = enabled ? StartupApproval.EnabledValue() : StartupApproval.DisabledValue(DateTime.UtcNow);
        key.SetValue(entry.ApprovedValueName, value, RegistryValueKind.Binary);

        _log.Write(enabled ? "startup-enable" : "startup-disable", new
        {
            name = entry.Name,
            command = entry.Command,
            location = entry.Location,
        });
    }

    private static void AddRegistry(
        List<StartupEntry> entries, RegistryHive hive, string runKey, string approvedKey, string location, bool needsAdmin)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var run = root.OpenSubKey(runKey);
            if (run is null)
            {
                return;
            }
            using var approved = root.OpenSubKey(approvedKey);

            foreach (var name in run.GetValueNames())
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                var command = run.GetValue(name)?.ToString() ?? "";
                var flag = approved?.GetValue(name) as byte[];
                entries.Add(new StartupEntry(
                    name, command, location, PublisherOf(StartupApproval.ExecutablePath(command)),
                    StartupApproval.IsEnabled(flag), needsAdmin, hive, approvedKey, name));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // Unreadable keys are skipped.
        }
    }

    private static void AddFolder(
        List<StartupEntry> entries, string folder, RegistryHive hive, string location, bool needsAdmin)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        string approvedKey = Approved + "StartupFolder";
        RegistryKey? approved = null;
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            approved = root.OpenSubKey(approvedKey);

            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var flag = approved?.GetValue(fileName) as byte[];
                entries.Add(new StartupEntry(
                    Path.GetFileNameWithoutExtension(file), file, location, null,
                    StartupApproval.IsEnabled(flag), needsAdmin, hive, approvedKey, fileName));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
        finally
        {
            approved?.Dispose();
        }
    }

    private static string? PublisherOf(string? exe)
    {
        try
        {
            if (exe is not null && File.Exists(exe))
            {
                var company = FileVersionInfo.GetVersionInfo(exe).CompanyName;
                return string.IsNullOrWhiteSpace(company) ? null : company.Trim();
            }
        }
        catch
        {
        }
        return null;
    }
}
