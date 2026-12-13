namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// The shape of the library's stable codes — diagnostic codes, operation codes and validation rule identifiers: segments
/// separated by periods, each one or more runs of lowercase ASCII letters and digits joined by single hyphens, such as
/// <c>object-stream.member-moved</c>. The library's own have two segments or more, a family and a name; a caller's own may
/// have one, which none of the library's can then be.
/// </summary>
internal static class StableCode
{
    /// <summary>The message a code of another shape is refused with.</summary>
    internal const string Format =
        "A code is segments separated by periods, each lowercase letters and digits joined by single hyphens, such as xref.section-missing.";

    /// <summary>Determines whether <paramref name="value"/> has the shape of a stable code.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns><see langword="true"/> when it has that shape.</returns>
    internal static bool IsWellFormed(ReadOnlySpan<char> value)
    {
        // The start reads as a separator, so that a code cannot begin with one.
        var previous = '.';

        foreach (var character in value)
        {
            if (character is '.' or '-')
            {
                if (previous is '.' or '-')
                {
                    return false;
                }
            }
            else if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character))
            {
                return false;
            }

            previous = character;
        }

        return previous is not ('.' or '-');
    }
}
