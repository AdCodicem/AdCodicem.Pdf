using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>The processor time and the memory of the calling thread and of those a render starts for it, on which its pages are laid out: <see cref="ThreadCpuTime"/> counts the first alone.</summary>
internal sealed class RenderCost : IDisposable
{
    private readonly TimeSpan _start = ThreadCpuTime.Used;
    private readonly long _allocated = GC.GetAllocatedBytesForCurrentThread();
    private long _ticksElsewhere;
    private long _allocatedElsewhere;

    private RenderCost() => OwnStack.Around = run =>
    {
        // A thread that starts another waits for it, and its time does not count meanwhile.
        var (start, allocated) = (ThreadCpuTime.Used, GC.GetAllocatedBytesForCurrentThread());
        run();
        Interlocked.Add(ref _ticksElsewhere, (ThreadCpuTime.Used - start).Ticks);
        Interlocked.Add(ref _allocatedElsewhere, GC.GetAllocatedBytesForCurrentThread() - allocated);
    };

    /// <summary>Gets the processor time used since the start.</summary>
    public TimeSpan Time => ThreadCpuTime.Used - _start + TimeSpan.FromTicks(Interlocked.Read(ref _ticksElsewhere));

    /// <summary>Gets the bytes allocated since the start, those let go of counted.</summary>
    public long Allocated => GC.GetAllocatedBytesForCurrentThread() - _allocated + Interlocked.Read(ref _allocatedElsewhere);

    /// <summary>Starts to count, until it is disposed of on the same thread.</summary>
    /// <returns>What counts.</returns>
    public static RenderCost Start() => new();

    /// <inheritdoc/>
    public void Dispose() => OwnStack.Around = null;
}
