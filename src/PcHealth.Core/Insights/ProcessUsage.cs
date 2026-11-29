using System.Diagnostics;

namespace PcHealth.Core.Insights;

public sealed record AppUsage(string Name, int Instances, double CpuPercent, long MemoryBytes);

/// <summary>
/// Measures which apps are using the processor and memory right now, grouped
/// by app name (so 30 browser processes show as one line).
/// </summary>
public static class ProcessUsage
{
    public static async Task<IReadOnlyList<AppUsage>> SampleAsync(TimeSpan window, CancellationToken cancellationToken = default)
    {
        var before = Snapshot();
        var started = Stopwatch.StartNew();
        await Task.Delay(window, cancellationToken).ConfigureAwait(false);
        var after = Snapshot();
        var elapsed = started.Elapsed;

        var samples = after.Select(a =>
        {
            var cpu = before.TryGetValue(a.Key, out var b) ? a.Value.Cpu - b.Cpu : TimeSpan.Zero;
            return (a.Value.Name, Cpu: cpu < TimeSpan.Zero ? TimeSpan.Zero : cpu, a.Value.Memory);
        });

        return Group(samples, elapsed, Environment.ProcessorCount);
    }

    /// <summary>Groups per-process samples by name. Separated out so it can be tested.</summary>
    public static IReadOnlyList<AppUsage> Group(
        IEnumerable<(string Name, TimeSpan Cpu, long Memory)> samples,
        TimeSpan elapsed,
        int processorCount)
    {
        double capacity = elapsed.TotalMilliseconds * Math.Max(1, processorCount);
        return samples
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUsage(
                g.Key,
                g.Count(),
                capacity > 0 ? Math.Round(100 * g.Sum(s => s.Cpu.TotalMilliseconds) / capacity, 1) : 0,
                g.Sum(s => s.Memory)))
            .ToList();
    }

    private static Dictionary<int, (string Name, TimeSpan Cpu, long Memory)> Snapshot()
    {
        var result = new Dictionary<int, (string, TimeSpan, long)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == 0)
                {
                    continue;
                }
                // Some system processes refuse CPU time to non-admins; still count their memory.
                TimeSpan cpu;
                try { cpu = p.TotalProcessorTime; } catch { cpu = TimeSpan.Zero; }
                result[p.Id] = (p.ProcessName, cpu, p.WorkingSet64);
            }
            catch
            {
                // Process exited while we were looking at it.
            }
            finally
            {
                p.Dispose();
            }
        }
        return result;
    }
}
