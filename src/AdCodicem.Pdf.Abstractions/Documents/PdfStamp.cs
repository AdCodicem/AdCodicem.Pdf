namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A stamp: lines stacked in the middle of the visible part of each page it is put on, the same on every page. Immutable, compared by
/// what it holds, and built by <see cref="CreateBuilder"/>.
/// </summary>
/// <remarks>It is drawn as the page's own content is: a page shown turned (<c>/Rotate</c>) shows it turned as well.</remarks>
/// <example>
/// <code>
/// var copy = PdfStamp.CreateBuilder().Line("COPY").OnPages(0..3, 5).Build();
/// </code>
/// </example>
public sealed record PdfStamp : PdfMark
{
    /// <summary>Initializes a stamp of <paramref name="elements"/>, on every page.</summary>
    /// <param name="elements">What it is made of, from its top.</param>
    /// <exception cref="ArgumentNullException"><paramref name="elements"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="elements"/> is empty, or holds null.</exception>
    public PdfStamp(IReadOnlyList<PdfStampElement> elements) => Elements = elements;

    /// <summary>Gets what the stamp is made of, from its top: one element at least.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty, or holds null.</exception>
    public IReadOnlyList<PdfStampElement> Elements
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Elements));
            var elements = value.ToArray();

            if (elements.Length == 0 || Array.IndexOf(elements, null) >= 0)
            {
                throw new ArgumentException("A stamp is made of one element at least, none of them null.", nameof(Elements));
            }

            field = Array.AsReadOnly(elements);
        }
    }

    /// <summary>Gets the pages the stamp is put on; every page by default. Where they name none of a document's, it is put on none.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds no item.</exception>
    public PdfPageSelection Pages
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Pages));
            field = value.Items.Count > 0
                ? value
                : throw new ArgumentException("No page is named: a stamp goes on one page at least.", nameof(Pages));
        }
    } = PdfPageSelection.EveryPage;

    /// <summary>Starts a stamp, with nothing on it.</summary>
    /// <returns>The builder.</returns>
    public static PdfStampBuilder CreateBuilder() => new();

    /// <summary>Starts a stamp from this one.</summary>
    /// <returns>A builder that holds what this stamp holds.</returns>
    public PdfStampBuilder ToBuilder() => new(this);

    /// <inheritdoc/>
    public bool Equals(PdfStamp? other) =>
        ReferenceEquals(this, other) || (base.Equals(other) && Pages.Equals(other.Pages) && Elements.SequenceEqual(other.Elements));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(base.GetHashCode());
        hash.Add(Pages);

        foreach (var element in Elements)
        {
            hash.Add(element);
        }

        return hash.ToHashCode();
    }
}
