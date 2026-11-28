using PcHealth.Core;
using PcHealth.Core.Cleaners;

namespace PcHealth.Core.Tests;

public class SafetyGuardTests
{
    [Fact]
    public void Allows_file_inside_root()
    {
        using var dir = new TempDir();
        var file = dir.File("a/b.tmp");
        Assert.True(SafetyGuard.IsSafeToRemove(file, [dir.Path], out _));
    }

    [Fact]
    public void Rejects_file_outside_root()
    {
        using var dir = new TempDir();
        using var other = new TempDir();
        var file = other.File("b.tmp");
        Assert.False(SafetyGuard.IsSafeToRemove(file, [dir.Path], out _));
    }

    [Fact]
    public void Rejects_the_root_itself()
    {
        using var dir = new TempDir();
        Assert.False(SafetyGuard.IsSafeToRemove(dir.Path, [dir.Path], out _));
    }

    [Fact]
    public void Rejects_sibling_folder_with_same_prefix()
    {
        using var dir = new TempDir();
        var sibling = dir.Path + "-evil";
        Directory.CreateDirectory(sibling);
        try
        {
            var file = Path.Combine(sibling, "x.tmp");
            File.WriteAllText(file, "x");
            Assert.False(SafetyGuard.IsSafeToRemove(file, [dir.Path], out _));
        }
        finally
        {
            Directory.Delete(sibling, true);
        }
    }

    [Fact]
    public void Rejects_dot_dot_escape()
    {
        using var dir = new TempDir();
        var escape = Path.Combine(dir.Path, "..", "outside.tmp");
        Assert.False(SafetyGuard.IsSafeToRemove(escape, [dir.Path], out _));
    }

    [Fact]
    public void Rejects_path_through_symlinked_folder()
    {
        using var dir = new TempDir();
        using var target = new TempDir();
        target.File("important.doc");
        var link = Path.Combine(dir.Path, "link");
        if (!TempDir.TryCreateSymlink(link, target.Path)) return;

        Assert.False(SafetyGuard.IsSafeToRemove(Path.Combine(link, "important.doc"), [dir.Path], out _));
    }
}

public class CleanEngineTests
{
    private static readonly DateTime Old = DateTime.UtcNow.AddDays(-10);

    private static ScanItem ItemFor(string path) =>
        new("fixed", path, new FileInfo(path).Length, File.GetLastWriteTimeUtc(path), "test");

    [Fact]
    public void Removes_only_approved_items_and_logs_them()
    {
        using var dir = new TempDir();
        using var logs = new TempDir();
        var keep = dir.File("keep.tmp");
        var remove = dir.File("remove.tmp");
        var remover = new RecordingRemover();
        var engine = new CleanEngine([new FixedCleaner(dir.Path)], remover, new ActionLog(logs.Path));

        var report = engine.Clean([ItemFor(remove)]);

        Assert.Equal(1, report.RemovedCount);
        Assert.Equal([remove], remover.Removed);
        Assert.True(File.Exists(keep));
        Assert.Contains("remove.tmp", File.ReadAllText(new ActionLog(logs.Path).CurrentFile));
    }

    [Fact]
    public void Skips_file_that_changed_after_scan()
    {
        using var dir = new TempDir();
        using var logs = new TempDir();
        var file = dir.File("a.tmp", "short", Old);
        var item = ItemFor(file);
        File.WriteAllText(file, "now much longer content");
        var remover = new RecordingRemover();
        var engine = new CleanEngine([new FixedCleaner(dir.Path)], remover, new ActionLog(logs.Path));

        var report = engine.Clean([item]);

        Assert.Equal(CleanOutcome.SkippedChanged, report.Results.Single().Outcome);
        Assert.Empty(remover.Removed);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Refuses_item_outside_cleaner_roots_even_if_approved()
    {
        using var dir = new TempDir();
        using var outside = new TempDir();
        using var logs = new TempDir();
        var file = outside.File("precious.txt");
        var remover = new RecordingRemover();
        var engine = new CleanEngine([new FixedCleaner(dir.Path)], remover, new ActionLog(logs.Path));

        var report = engine.Clean([ItemFor(file)]);

        Assert.Equal(CleanOutcome.SkippedUnsafe, report.Results.Single().Outcome);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Reports_missing_file_without_failing()
    {
        using var dir = new TempDir();
        using var logs = new TempDir();
        var file = dir.File("gone.tmp");
        var item = ItemFor(file);
        File.Delete(file);
        var engine = new CleanEngine([new FixedCleaner(dir.Path)], new RecordingRemover(), new ActionLog(logs.Path));

        Assert.Equal(CleanOutcome.SkippedMissing, engine.Clean([item]).Results.Single().Outcome);
    }
}

public class TempFilesCleanerTests
{
    [Fact]
    public async Task Finds_only_files_older_than_minimum_age()
    {
        using var dir = new TempDir();
        var now = DateTime.UtcNow;
        var old = dir.File("old.tmp", lastWriteUtc: now.AddDays(-5));
        dir.File("fresh.tmp", lastWriteUtc: now.AddHours(-1));
        var cleaner = new TempFilesCleaner([dir.Path], () => now);

        var result = await cleaner.ScanAsync(CancellationToken.None);

        Assert.Equal([old], result.Items.Select(i => i.Path));
    }

    [Fact]
    public async Task Does_not_follow_symlinked_folders()
    {
        using var dir = new TempDir();
        using var elsewhere = new TempDir();
        var now = DateTime.UtcNow;
        elsewhere.File("photo.jpg", lastWriteUtc: now.AddDays(-30));
        if (!TempDir.TryCreateSymlink(Path.Combine(dir.Path, "link"), elsewhere.Path)) return;
        var cleaner = new TempFilesCleaner([dir.Path], () => now);

        var result = await cleaner.ScanAsync(CancellationToken.None);

        Assert.Empty(result.Items);
    }
}
