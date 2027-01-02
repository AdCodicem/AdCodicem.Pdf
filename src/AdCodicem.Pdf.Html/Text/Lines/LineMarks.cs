namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What the lines are to know of each UTF-16 unit of a text. The lowest bits are its <see cref="LineBreakKind"/>, once its style has had its say.</summary>
[Flags]
internal enum LineMarks : byte
{
    /// <summary>A line never ends after it.</summary>
    None = 0,

    /// <summary>The bits that say what a line may do after it.</summary>
    Break = 0b111,

    /// <summary>A white space that is taken away at the end of a line.</summary>
    Lost = 1 << 3,

    /// <summary>A white space that goes out of a line at its end, where nothing counts it.</summary>
    Hangs = 1 << 4,

    /// <summary>The end of what a reader sees as one character.</summary>
    ClusterEnd = 1 << 5,

    /// <summary>A line that ends there only where nothing else would fit it is one the least width counts: <c>overflow-wrap: anywhere</c>.</summary>
    IsAnywhere = 1 << 6,

    /// <summary>A word may be cut after it, where no character says so: <c>hyphens: auto</c>. It is the end of a character.</summary>
    Hyphenates = 1 << 7,
}
