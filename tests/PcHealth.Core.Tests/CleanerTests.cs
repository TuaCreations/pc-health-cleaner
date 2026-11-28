using PcHealth.Core;
using PcHealth.Core.Cleaners;

namespace PcHealth.Core.Tests;

public class ScanTargetTests
{
    [Fact]
    public void Non_recursive_single_file_target_allows_only_that_file()
    {
        using var dir = new TempDir();
        var dump = dir.File("MEMORY.DMP");
        var other = dir.File("explorer.exe");
        var nested = dir.File("System32/MEMORY.DMP");
        var target = new ScanTarget(dir.Path, "dump", "MEMORY.DMP", Recurse: false);

        Assert.True(SafetyGuard.IsSafeToRemove(dump, [target], out _));
        Assert.False(SafetyGuard.IsSafeToRemove(other, [target], out _));
        Assert.False(SafetyGuard.IsSafeToRemove(nested, [target], out _));
    }

    [Fact]
    public void Pattern_target_rejects_files_that_do_not_match()
    {
        using var dir = new TempDir();
        var target = new ScanTarget(dir.Path, "dumps", "*.dmp");

        Assert.True(SafetyGuard.IsSafeToRemove(dir.File("a/app.dmp"), [target], out _));
        Assert.False(SafetyGuard.IsSafeToRemove(dir.File("a/notes.txt"), [target], out _));
    }
}

public class CleanerTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime DaysAgo(double days) => Now.AddDays(-days);

    private static async Task<List<string>> ScanNames(ICleaner cleaner, string root) =>
        (await cleaner.ScanAsync(CancellationToken.None)).Items
            .Select(i => Path.GetRelativePath(root, i.Path).Replace('\\', '/'))
            .OrderBy(p => p)
            .ToList();

    [Fact]
    public async Task Temp_files_only_older_than_two_days()
    {
        using var dir = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        dir.File("Temp/old.tmp", lastWriteUtc: DaysAgo(5));
        dir.File("Temp/fresh.tmp", lastWriteUtc: DaysAgo(0.5));
        dir.File("Windows/Temp/old.log", lastWriteUtc: DaysAgo(30));
        dir.File("Windows/notepad.exe", lastWriteUtc: DaysAgo(30));

        var names = await ScanNames(new TempFilesCleaner(folders, () => Now), dir.Path);

        Assert.Equal(["Temp/old.tmp", "Windows/Temp/old.log"], names);
    }

    [Fact]
    public async Task Temp_files_do_not_follow_symlinked_folders()
    {
        using var dir = new TempDir();
        using var elsewhere = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        Directory.CreateDirectory(folders.UserTemp);
        elsewhere.File("photo.jpg", lastWriteUtc: DaysAgo(30));
        if (!TempDir.TryCreateSymlink(Path.Combine(folders.UserTemp, "link"), elsewhere.Path)) return;

        Assert.Empty(await ScanNames(new TempFilesCleaner(folders, () => Now), dir.Path));
    }

    [Fact]
    public async Task Browser_cache_takes_only_cache_folders()
    {
        using var dir = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        var chrome = "LocalAppData/Google/Chrome/User Data";
        dir.File($"{chrome}/Default/Cache/Cache_Data/f_0001", lastWriteUtc: DaysAgo(3));
        dir.File($"{chrome}/Profile 2/Code Cache/js/abc", lastWriteUtc: DaysAgo(3));
        dir.File($"{chrome}/ShaderCache/data_0", lastWriteUtc: DaysAgo(3));
        // Must never be touched:
        dir.File($"{chrome}/Default/History", lastWriteUtc: DaysAgo(3));
        dir.File($"{chrome}/Default/Login Data", lastWriteUtc: DaysAgo(3));
        dir.File($"{chrome}/Default/Bookmarks", lastWriteUtc: DaysAgo(3));
        dir.File($"{chrome}/Default/Network/Cookies", lastWriteUtc: DaysAgo(3));
        // Written minutes ago, so an open browser may be using it:
        dir.File($"{chrome}/Default/Cache/Cache_Data/f_0002", lastWriteUtc: Now.AddMinutes(-5));

        var ff = "LocalAppData/Mozilla/Firefox/Profiles/abc.default-release";
        dir.File($"{ff}/cache2/entries/XYZ", lastWriteUtc: DaysAgo(3));

        var names = await ScanNames(new BrowserCacheCleaner(folders, () => Now), dir.Path);

        Assert.Equal(
        [
            $"{chrome}/Default/Cache/Cache_Data/f_0001",
            $"{chrome}/Profile 2/Code Cache/js/abc",
            $"{chrome}/ShaderCache/data_0",
            $"{ff}/cache2/entries/XYZ",
        ], names);
    }

    [Fact]
    public async Task Windows_update_keeps_last_ten_days()
    {
        using var dir = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        dir.File("Windows/SoftwareDistribution/Download/abc/update.cab", lastWriteUtc: DaysAgo(40));
        dir.File("Windows/SoftwareDistribution/Download/def/update.cab", lastWriteUtc: DaysAgo(3));
        dir.File("Windows/SoftwareDistribution/DataStore/DataStore.edb", lastWriteUtc: DaysAgo(40));

        var names = await ScanNames(new WindowsUpdateCleaner(folders, () => Now), dir.Path);

        Assert.Equal(["Windows/SoftwareDistribution/Download/abc/update.cab"], names);
    }

    [Fact]
    public async Task Crash_dumps_include_memory_dmp_but_nothing_else_in_windows()
    {
        using var dir = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        dir.File("Windows/MEMORY.DMP", lastWriteUtc: DaysAgo(5));
        dir.File("Windows/Minidump/112826-1.dmp", lastWriteUtc: DaysAgo(5));
        dir.File("Windows/explorer.exe", lastWriteUtc: DaysAgo(5));
        dir.File("Windows/System32/config.dmp", lastWriteUtc: DaysAgo(5));
        dir.File("LocalAppData/CrashDumps/app.exe.1234.dmp", lastWriteUtc: DaysAgo(5));
        dir.File("LocalAppData/CrashDumps/readme.txt", lastWriteUtc: DaysAgo(5));
        dir.File("ProgramData/Microsoft/Windows/WER/ReportArchive/r1/Report.wer", lastWriteUtc: DaysAgo(5));

        var names = await ScanNames(new CrashDumpCleaner(folders, () => Now), dir.Path);

        Assert.Equal(
        [
            "LocalAppData/CrashDumps/app.exe.1234.dmp",
            "ProgramData/Microsoft/Windows/WER/ReportArchive/r1/Report.wer",
            "Windows/MEMORY.DMP",
            "Windows/Minidump/112826-1.dmp",
        ], names);
    }

    [Fact]
    public async Task Thumbnail_cache_takes_only_cache_databases()
    {
        using var dir = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        var explorer = "LocalAppData/Microsoft/Windows/Explorer";
        dir.File($"{explorer}/thumbcache_256.db", lastWriteUtc: DaysAgo(1));
        dir.File($"{explorer}/iconcache_32.db", lastWriteUtc: DaysAgo(1));
        dir.File($"{explorer}/ExplorerStartupLog.etl", lastWriteUtc: DaysAgo(1));

        var names = await ScanNames(new ThumbnailCacheCleaner(folders, () => Now), dir.Path);

        Assert.Equal([$"{explorer}/iconcache_32.db", $"{explorer}/thumbcache_256.db"], names);
    }

    [Fact]
    public async Task Engine_refuses_cleaner_items_before_any_scan()
    {
        using var dir = new TempDir();
        using var logs = new TempDir();
        var folders = KnownFolders.Under(dir.Path);
        var file = dir.File("Temp/old.tmp", lastWriteUtc: DaysAgo(5));
        var cleaner = new TempFilesCleaner(folders, () => Now);
        var engine = new CleanEngine([cleaner], new RecordingRemover(), new ActionLog(logs.Path));
        var forged = new ScanItem(cleaner.Id, file, new FileInfo(file).Length, File.GetLastWriteTimeUtc(file), "forged");

        Assert.Equal(CleanOutcome.SkippedUnsafe, engine.Clean([forged]).Results.Single().Outcome);

        await engine.ScanAsync();
        Assert.Equal(CleanOutcome.Removed, engine.Clean([forged]).Results.Single().Outcome);
    }
}
