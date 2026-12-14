
namespace AdCodicem.Pdf.Documents;

/// <summary>What an assembly takes of one part, and how: immutable, and safe to share.</summary>
public sealed record PdfAssemblyPartOptions
{
    /// <summary>Gets the options a part takes when none are given: every page, in order.</summary>
    public static PdfAssemblyPartOptions Default { get; } = new();

    /// <summary>
    /// Gets the pages to take, range after range in the order given, or null — the default — for every page of the part, in
    /// order. A page named twice is refused when the assembly is analyzed.
    /// </summary>
    /// <remarks>The ranges are copied when set: changing the collection afterwards changes nothing here.</remarks>
    /// <exception cref="ArgumentException">The value holds no range.</exception>
    public IReadOnlyList<PdfPageRange>? Pages
    {
        get;
        init
        {
            if (value is null)
            {
                field = null;
                return;
            }

            PdfPageRange[] ranges = [.. value];

            if (ranges.Length == 0)
            {
                throw new ArgumentException("No range is given: a part takes one page at least; leave Pages null for every page.", nameof(Pages));
            }

            field = Array.AsReadOnly(ranges);
        }
    }
}
