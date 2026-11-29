using PcHealth.Core.Cleaners;
using PcHealth.Core.Insights;

namespace PcHealth.Core.Tests;

public class DuplicateTests
{
    private static readonly string Big = new('x', 100_000);   // bigger than the 64 KB quick hash
    private static readonly string BigVariant = new string('x', 99_999) + "y"; // same start, different end

    [Fact]
    public void Finds_identical_files_regardless_of_name()
    {
        using var dir = new TempDir();
        dir.File("photos/beach.jpg", "same contents");
        dir.File("backup/IMG_0001.jpg", "same contents");
        dir.File("other.txt", "different stuff");

        var groups = DuplicateFinder.Find(dir.Path, minimumBytes: 1);

        var group = Assert.Single(groups);
        Assert.Equal(2, group.Files.Count);
    }

    [Fact]
    public void Same_size_but_different_contents_are_not_duplicates()
    {
        using var dir = new TempDir();
        dir.File("a.bin", Big);
        dir.File("b.bin", BigVariant);   // same size and same first 64 KB

        Assert.Empty(DuplicateFinder.Find(dir.Path, minimumBytes: 1));
    }

    [Fact]
    public void Large_identical_files_pass_the_full_check()
    {
        using var dir = new TempDir();
        dir.File("a.bin", Big);
        dir.File("copy/a.bin", Big);
        dir.File("copy2/a (1).bin", Big);

        var group = Assert.Single(DuplicateFinder.Find(dir.Path, minimumBytes: 1));
        Assert.Equal(3, group.Files.Count);
        Assert.Equal(200_000, group.WastedBytes);
    }

    [Fact]
    public void Skips_files_below_minimum_size()
    {
        using var dir = new TempDir();
        dir.File("a.txt", "tiny");
        dir.File("b.txt", "tiny");

        Assert.Empty(DuplicateFinder.Find(dir.Path, minimumBytes: 1000));
    }

    [Fact]
    public void Suggests_keeping_the_oldest_copy()
    {
        using var dir = new TempDir();
        var original = dir.File("Pictures/trip.jpg", "photo", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        dir.File("Downloads/trip.jpg", "photo", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var group = Assert.Single(DuplicateFinder.Find(dir.Path, minimumBytes: 1));
        Assert.Equal(original, group.Keep.Path);
    }

    [Fact]
    public void Never_allows_removing_every_copy()
    {
        using var dir = new TempDir();
        var a = dir.File("a.txt", "same");
        var b = dir.File("b.txt", "same");
        var groups = DuplicateFinder.Find(dir.Path, minimumBytes: 1);

        Assert.True(DuplicateFilesCleaner.KeepsOneOfEach(groups, new HashSet<string> { b }));
        Assert.False(DuplicateFilesCleaner.KeepsOneOfEach(groups, new HashSet<string> { a, b }));
    }

    [Fact]
    public async Task Cleaner_offers_every_copy_except_the_keeper_and_engine_removes_them()
    {
        using var dir = new TempDir();
        using var logs = new TempDir();
        var keep = dir.File("keep.txt", "same", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var extra = dir.File("sub/extra.txt", "same", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var cleaner = new DuplicateFilesCleaner { Folder = dir.Path, MinimumBytes = 1 };
        var engine = new CleanEngine([cleaner], new RecordingRemover(), new ActionLog(logs.Path));

        var result = (await engine.ScanAsync()).Single();
        Assert.Equal([extra], result.Items.Select(i => i.Path));

        var report = engine.Clean(result.Items);
        Assert.Equal(1, report.RemovedCount);
        Assert.True(File.Exists(keep));
        Assert.False(File.Exists(extra));
    }
}
