namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// What two things that were compared and are equal have in common from then on, so that they are not read again: a stylesheet may say twice what is as long as
/// itself, and every element compares the two. As many comparisons are read to their end as there are things, whatever the order they are compared in.
/// </summary>
internal sealed class EqualityMark
{
    private EqualityMark? _next;

    /// <summary>Gives whether two things were found equal, each to the other or to the same ones.</summary>
    /// <param name="left">The mark of one.</param>
    /// <param name="right">That of the other.</param>
    /// <returns>Whether they were.</returns>
    internal static bool AreUnited(EqualityMark left, EqualityMark right) => left.Last() == right.Last();

    /// <summary>Keeps that two things are equal.</summary>
    /// <param name="other">The mark of the other.</param>
    internal void Unite(EqualityMark other)
    {
        var (last, others) = (Last(), other.Last());

        if (last != others)
        {
            last._next = others;
        }
    }

    private EqualityMark Last()
    {
        var mark = this;

        while (mark._next is { } next)
        {
            // Half as far the next time.
            mark = mark._next = next._next ?? next;
        }

        return mark;
    }
}
