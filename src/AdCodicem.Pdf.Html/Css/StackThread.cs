using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// A thread with a stack of its own, for what recurses as deep as a document asks: it is started once, and kept from one call to the next, which takes a hundredth of
/// the time another thread would. The caller waits for it: nothing is done at the same time.
/// </summary>
internal sealed class StackThread : IDisposable
{
    private readonly SemaphoreSlim _asked = new(0);
    private readonly SemaphoreSlim _done = new(0);
    private Thread? _thread;

    /// <summary>What is to be done; null for the thread to end.</summary>
    private Action? _work;

    /// <summary>Calls a function on the thread, and waits for it.</summary>
    /// <typeparam name="T">What it gives.</typeparam>
    /// <param name="function">The function, which does not call this one.</param>
    /// <returns>What it gave; what it threw is thrown.</returns>
    internal T Call<T>(Func<T> function)
    {
        T result = default!;
        ExceptionDispatchInfo? thrown = null;
        var around = OwnStack.Around;
        Ask(() =>
        {
            OwnStack.Around = around;

            if (around is null)
            {
                Run();
            }
            else
            {
                around(Run);
            }
        });
        _done.Wait();
        thrown?.Throw();

        return result;

        void Run()
        {
            try
            {
                result = function();
            }
            catch (Exception exception)
            {
                thrown = ExceptionDispatchInfo.Capture(exception);
            }
        }
    }

    /// <summary>Ends the thread.</summary>
    public void Dispose()
    {
        if (_thread is not null)
        {
            _work = null;
            _asked.Release();
            _thread.Join();
        }

        _asked.Dispose();
        _done.Dispose();
    }

    private void Ask(Action work)
    {
        _work = work;

        if (_thread is null)
        {
            // Known once it is started: where there is no room for its stack, there is none to end.
            var thread = new Thread(Serve, OwnStack.Size) { IsBackground = true };
            thread.Start();
            _thread = thread;
        }

        _asked.Release();
    }

    private void Serve()
    {
        do
        {
            _asked.Wait();
        }
        while (TryWork());
    }

    /// <summary>Does what is asked, which the stack holds nothing of while the thread waits for more; gives whether something was.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryWork()
    {
        if (_work is not { } work)
        {
            return false;
        }

        _work = null;
        work();
        _done.Release();

        return true;
    }
}
