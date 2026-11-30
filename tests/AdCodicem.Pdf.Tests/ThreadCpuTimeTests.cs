using System.Diagnostics;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The clock the suite's bounds on time read: the processor time of the calling thread, which counts what it runs and none
/// of what it waits for.
/// </summary>
public class ThreadCpuTimeTests
{
    [Fact]
    public void Work_the_thread_runs_counts_for_no_longer_than_the_clock_shows()
    {
        // The thread runs until it has used 200 ms: one thread runs for no longer than the clock shows, so a clock read in
        // units too large would have it stop sooner, and one that does not move would never stop it.
        var clock = Stopwatch.StartNew();
        var started = ThreadCpuTime.Used;
        var spins = 0L;

        while (ThreadCpuTime.Used - started < TimeSpan.FromMilliseconds(200) && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            spins++;
        }

        var used = ThreadCpuTime.Used - started;
        clock.Stop();

        used.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200), "the thread ran for 200 ms of its own, after {0} reads", spins);
        clock.Elapsed.Should().BeGreaterThanOrEqualTo(used - TimeSpan.FromMilliseconds(20), "a thread runs for no longer than the clock shows, give or take a tick");
    }

    [Fact]
    public void Time_the_thread_waits_does_not_count()
    {
        var started = ThreadCpuTime.Used;

        Thread.Sleep(300);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromMilliseconds(50), "a thread asleep runs nothing");
    }
}
