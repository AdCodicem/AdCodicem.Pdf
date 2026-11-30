using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The processor time the calling thread has used: what a test holds a read to when it bounds how long the read may take,
/// rather than the time a clock shows (#342).
/// </summary>
/// <remarks>
/// <para>
/// The reader and the validator run on the thread that calls them, and on no other. A clock counts besides that whatever
/// else the machine's cores run meanwhile: other tests of the same process, other processes, a build beside the suite. On a
/// loaded machine an operation that takes two seconds alone took twenty and more by the clock, past bounds set ten times
/// over what it takes. The thread's processor time counts what the thread ran, in user and kernel mode, and none of the
/// time it waited for a core, a lock or the disk: load from elsewhere does not move it. What the thread runs for its own
/// work counts, a collection its allocations trigger included, which the workstation collector the suite runs with makes on
/// the allocating thread; a collection another thread triggers, or the background collector's own thread, does not.
/// </para>
/// <para>
/// Linux and macOS give it through <c>clock_gettime</c> and the thread's processor-time clock, to the nanosecond; Windows
/// through <c>GetThreadTimes</c>, in steps of the scheduler's tick, some 16 ms, which a bound of seconds does not notice.
/// </para>
/// </remarks>
internal static class ThreadCpuTime
{
    /// <summary><c>CLOCK_THREAD_CPUTIME_ID</c> in Linux's headers.</summary>
    private const int LinuxThreadClock = 3;

    /// <summary><c>CLOCK_THREAD_CPUTIME_ID</c> in macOS's headers.</summary>
    private const int MacThreadClock = 16;

    /// <summary>Gets the processor time the calling thread has used since it started, in user and kernel mode.</summary>
    /// <exception cref="PlatformNotSupportedException">The system is not Linux, macOS or Windows.</exception>
    public static TimeSpan Used
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user).Should().BeTrue("the calling thread's own handle has its times");
                return TimeSpan.FromTicks(kernel + user);
            }

            var clock = OperatingSystem.IsLinux() ? LinuxThreadClock
                : OperatingSystem.IsMacOS() ? MacThreadClock
                : throw new PlatformNotSupportedException("The thread's processor time is read on Linux, macOS and Windows.");

            ClockGetTime(clock, out var time).Should().Be(0, "the thread's processor-time clock is one every thread has");
            return TimeSpan.FromSeconds((long)time.Seconds) + TimeSpan.FromTicks((long)time.Nanoseconds / 100);
        }
    }

    [DllImport("libc", EntryPoint = "clock_gettime")]
    private static extern int ClockGetTime(int clock, out TimeSpec time);

    [DllImport("kernel32")]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(nint thread, out long creation, out long exit, out long kernel, out long user);

    /// <summary>A <c>struct timespec</c>: two fields the size of a pointer, under Linux's and macOS's ABIs.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TimeSpec
    {
        public nint Seconds;
        public nint Nanoseconds;
    }
}
