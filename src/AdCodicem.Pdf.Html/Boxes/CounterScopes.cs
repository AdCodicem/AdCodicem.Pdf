using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>The counters there are where the document is read, which is in its order (CSS Lists 3, section 4.4).</summary>
/// <remarks>
/// A counter is of the element that made it, of what is in that element, and of what comes after it under the same parent: it ends with that parent. One of a
/// name that another has is in that other, unless the same element or one before it under the same parent made that: it takes its place then.
/// </remarks>
internal sealed class CounterScopes
{
    private readonly Dictionary<string, Counter> _innermost = new(StringComparer.Ordinal);

    /// <summary>All there are, the last made on top: those of the deepest parent.</summary>
    private readonly Stack<Counter> _all = [];

    /// <summary>Gets or sets how many quotes are open.</summary>
    internal int Quotes { get; set; }

    /// <summary>Finds the innermost counter of a name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="counter">The counter.</param>
    /// <returns>Whether there is one.</returns>
    internal bool TryFind(string name, [NotNullWhen(true)] out Counter? counter) => _innermost.TryGetValue(name, out counter);

    /// <summary>Makes a counter.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="depth">How many elements are around the one that makes it.</param>
    /// <returns>The counter, at zero.</returns>
    internal Counter Make(string name, int depth)
    {
        if (TryFind(name, out var outer) && outer.Depth == depth)
        {
            outer.Value = 0;

            return outer;
        }

        var counter = new Counter(name, depth, outer);
        _innermost[name] = counter;
        _all.Push(counter);

        return counter;
    }

    /// <summary>Ends the counters of what was in an element.</summary>
    /// <param name="depth">How many elements are around that one.</param>
    internal void Leave(int depth)
    {
        while (_all.TryPeek(out var counter) && counter.Depth > depth)
        {
            _all.Pop();

            if (counter.Outer is { } outer)
            {
                _innermost[counter.Name] = outer;
            }
            else
            {
                _innermost.Remove(counter.Name);
            }
        }
    }
}

/// <summary>A counter.</summary>
/// <param name="name">Its name.</param>
/// <param name="depth">How many elements are around the one that made it.</param>
/// <param name="outer">The one of the same name it is in; null where it is in none.</param>
internal sealed class Counter(string name, int depth, Counter? outer)
{
    /// <summary>Gets its name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets how many elements with a box are around the one that made it.</summary>
    internal int Depth { get; } = depth;

    /// <summary>Gets the one of the same name it is in; null where it is in none.</summary>
    internal Counter? Outer { get; } = outer;

    /// <summary>Gets or sets its value.</summary>
    internal int Value { get; set; }

    /// <summary>Adds to its value, which stops at the highest or the lowest a number can be (CSS Lists 3, section 4.2).</summary>
    /// <param name="amount">What is added.</param>
    internal void Add(int amount) => Value = (int)Math.Clamp((long)Value + amount, int.MinValue, int.MaxValue);
}
