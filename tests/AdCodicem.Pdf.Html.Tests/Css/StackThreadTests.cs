using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

public sealed class StackThreadTests
{
    [Fact]
    public void Each_call_is_made_on_one_thread_that_is_not_the_caller_s()
    {
        using var thread = new StackThread();

        var threads = Enumerable.Range(0, 3).Select(_ => thread.Call(static () => Environment.CurrentManagedThreadId)).ToList();

        threads.Distinct().Should().ContainSingle().Which.Should().NotBe(Environment.CurrentManagedThreadId);
    }

    [Fact]
    public void What_a_call_throws_is_thrown_to_its_caller_and_the_next_is_made()
    {
        using var thread = new StackThread();
        var failing = () => thread.Call<int>(static () => throw new InvalidOperationException("it failed"));

        failing.Should().Throw<InvalidOperationException>().WithMessage("it failed");
        thread.Call(static () => 7).Should().Be(7);
    }

    [Fact]
    public void It_has_room_for_what_recurses_deeper_than_a_thread_usually_has()
    {
        using var thread = new StackThread();

        thread.Call(static () => Depth(200_000)).Should().Be(200_000);

        static int Depth(int left) => left == 0 ? 0 : Depth(left - 1) + 1;
    }

    [Fact]
    public void Its_thread_ends_with_it()
    {
        var thread = new StackThread();
        var running = thread.Call(static () => Thread.CurrentThread);
        running.IsAlive.Should().BeTrue();

        thread.Dispose();

        running.IsAlive.Should().BeFalse();
    }

    [Fact]
    public void One_that_was_asked_nothing_has_no_thread_to_end()
    {
        var disposing = () => new StackThread().Dispose();

        disposing.Should().NotThrow();
    }

    /// <summary>What counts the time of a render is told of the threads that its own start.</summary>
    [Fact]
    public void What_is_around_a_call_is_around_those_it_makes()
    {
        var calls = 0;
        OwnStack.Around = run =>
        {
            Interlocked.Increment(ref calls);
            run();
        };

        try
        {
            using var thread = new StackThread();
            thread.Call(static () => OwnStack.Call(static () => 0));
        }
        finally
        {
            OwnStack.Around = null;
        }

        calls.Should().Be(2);
    }

    /// <summary>A page is held by what laid it out for as long as the next is not asked for.</summary>
    [Fact]
    public void Nothing_of_a_call_is_held_once_it_is_made()
    {
        using var thread = new StackThread();
        var given = Give(thread);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        given.IsAlive.Should().BeFalse();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Give(StackThread thread) => new(thread.Call(static () => new byte[1000]));
    }
}
