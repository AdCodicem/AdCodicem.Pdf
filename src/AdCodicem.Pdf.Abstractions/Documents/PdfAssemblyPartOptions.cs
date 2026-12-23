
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

    /// <summary>
    /// Gets the part's title, or null — the default — for none: the text of the bookmark its outline goes under
    /// (<see cref="PdfOutlinePlacement.Nest"/>), the <c>/T</c> of the <c>Part</c> element its structure goes under
    /// (<see cref="PdfStructurePolicy.Nest"/>), and, where several parts order their layers, the name of the group its own go
    /// under.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets where the part's outline goes; <see cref="PdfOutlinePlacement.Nest"/> by default, under a bookmark of the part's
    /// <see cref="Title"/> leading to its first page, as a case file opens. A part with no title has no bookmark to go under:
    /// its outline stays at the top level, as under <see cref="PdfOutlinePlacement.Keep"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfOutlinePlacement"/>'s.</exception>
    public PdfOutlinePlacement Outline
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Outline), value, "The value is not an outline placement.");
            }

            field = value;
        }
    } = PdfOutlinePlacement.Nest;

    /// <summary>
    /// Gets the prefix of the part's page labels under <see cref="PdfPageLabelPlan.PerPart"/>, or null — the default — for
    /// none (<see cref="PdfAssemblyOptions.PageLabels"/>).
    /// </summary>
    public string? LabelPrefix { get; init; }

    /// <summary>
    /// Gets the name of the field the part's fields go under where <see cref="PdfAssemblyOptions.FieldCollisions"/> — or, for
    /// pages inserted, <see cref="PdfPageInsertOptions.FieldCollisions"/> — is <see cref="PdfFieldCollisionPolicy.Nest"/>, or
    /// null — the default — for <c>part-1</c>, <c>part-2</c>… by the part's place, counted from 1, pages inserted the second.
    /// A name another part's fields hold already takes a suffix, reported.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The value is empty or holds a period, which a partial field name cannot (ISO 32000-2, 12.7.4.2): it would split the
    /// group into several.
    /// </exception>
    public string? FieldGroupName
    {
        get;
        init
        {
            if (value is not null && (value.Length == 0 || value.Contains('.', StringComparison.Ordinal)))
            {
                throw new ArgumentException("A field group's name is a partial field name: neither empty nor holding a period.", nameof(FieldGroupName));
            }

            field = value;
        }
    }

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfAssemblyPartOptionsBuilder CreateBuilder() => new(new PdfAssemblyPartOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfAssemblyPartOptionsBuilder ToBuilder() => new(this);
}
