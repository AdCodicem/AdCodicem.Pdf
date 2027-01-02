using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Goes on with a recursion on a thread of its own where the caller's has no room left for it: how deep selectors are read does not depend on the stack a
/// render is called with, and never takes it all.
/// </summary>
internal static class OwnStack
{
    /// <summary>
    /// The bytes of stack <see cref="CssSelectorParser.MostNested"/> levels take: 2.4 KB each, measured where the code is not optimized yet, when it takes the
    /// most. They are reserved, and taken as they are used.
    /// </summary>
    private const int Size = 32 * 1024 * 1024;

    /// <summary>
    /// How many levels are left to the caller's thread, 600 KB at most. What may have more is given a thread whole, before its first level: a document would
    /// otherwise have as many lists as it likes start one each, where the stack ends.
    /// </summary>
    internal const int MostShared = 256;

    /// <summary>Gets whether the thread has no room for a level more.</summary>
    internal static bool IsNeeded => !RuntimeHelpers.TryEnsureSufficientExecutionStack();

    /// <summary>
    /// Runs what the calling thread has done on a thread of its own, where it is set: a test that bounds the processor time of a thread adds what these took,
    /// which a whole page's layout is part of.
    /// </summary>
    [ThreadStatic]
    internal static Action<Action>? Around;

    /// <summary>Calls a function on a thread of its own, and waits for it.</summary>
    /// <typeparam name="T">What it gives.</typeparam>
    /// <param name="function">The function.</param>
    /// <returns>What it gave; what it threw is thrown.</returns>
    internal static T Call<T>(Func<T> function)
    {
        T result = default!;
        ExceptionDispatchInfo? thrown = null;
        var around = Around;
        var thread = new Thread(
            () =>
            {
                if (around is null)
                {
                    Run();
                }
                else
                {
                    Around = around;
                    around(Run);
                }
            },
            Size)
        {
            IsBackground = true,
        };

        thread.Start();
        thread.Join();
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
}
