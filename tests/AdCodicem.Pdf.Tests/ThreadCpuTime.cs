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
/// time it waited for a core, a lock or the disk. Load from elsewhere still slows what the thread runs, if far less than a
/// clock shows: other threads contend with it for the caches, the memory bandwidth and, where cores are shared, the core it
/// runs on, and memory-bound load beside the suite was measured to add up to about a quarter to a read's processor time.
/// What the thread runs for its own work counts, a collection its allocations trigger included, which the workstation
/// collector the suite runs with makes on the allocating thread; a collection another thread triggers does not, nor a
/// background collection of the oldest generation, which runs on the collector's own thread rather than the caller's.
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
    /// <exception cref="InvalidOperationException">The system could not give the thread's processor time.</exception>
    public static TimeSpan Used
    {
        get
        {
            // Each call's result is checked plainly, not asserted: a read falls inside the allocation window of a test
            // that bounds both its time and its allocations, so it must allocate nothing, and an assertion allocates some
            // 800 bytes each time it runs.
            if (OperatingSystem.IsWindows())
            {
                if (!GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user))
                {
                    throw new InvalidOperationException("The calling thread's own handle gave no times.");
                }

                return TimeSpan.FromTicks(kernel + user);
            }

            var clock = OperatingSystem.IsLinux() ? LinuxThreadClock
                : OperatingSystem.IsMacOS() ? MacThreadClock
                : throw new PlatformNotSupportedException("The thread's processor time is read on Linux, macOS and Windows.");

            if (ClockGetTime(clock, out var time) != 0)
            {
                throw new InvalidOperationException("The thread's processor-time clock could not be read.");
            }

            return TimeSpan.FromSeconds((long)time.Seconds) + TimeSpan.FromTicks((long)time.Nanoseconds / 100);
        }
    }

    // Each import is resolved by the system's loader and never from the test assembly's folder, where a planted library
    // would otherwise be found first (CA5392). Windows reads System32; elsewhere the flag only rules out the assembly's
    // folder, and the dynamic linker finds libc where it always does.
    [DllImport("libc", EntryPoint = "clock_gettime")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ClockGetTime(int clock, out TimeSpec time);

    [DllImport("kernel32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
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
