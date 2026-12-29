using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfStamp"/> a call at a time (<see cref="PdfStamp.CreateBuilder"/>), or from an instance
/// (<see cref="PdfStamp.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfStampBuilder
{
    private readonly List<PdfStampElement> _elements = [];
    private PdfPageSelection _pages = PdfPageSelection.EveryPage;
    private PdfMarkLayer _layer;

    internal PdfStampBuilder()
    {
    }

    internal PdfStampBuilder(PdfStamp stamp)
    {
        _elements.AddRange(stamp.Elements);
        (_pages, _layer) = (stamp.Pages, stamp.Layer);
    }

    /// <summary>Adds a line of text under what the stamp holds, in <see cref="PdfTextStyle.Default"/>.</summary>
    /// <param name="text">What it says.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, or white space alone.</exception>
    public PdfStampBuilder Line(string text) => Line(text, PdfTextStyle.Default);

    /// <summary>Adds a line of text under what the stamp holds.</summary>
    /// <param name="text">What it says.</param>
    /// <param name="style">How it looks.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, or white space alone.</exception>
    public PdfStampBuilder Line(string text, PdfTextStyle style)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(style);
        _elements.Add(new PdfStampLine(text, style));
        return this;
    }

    /// <summary>Sets <see cref="PdfStamp.Pages"/> to every page.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampBuilder OnEveryPage()
    {
        _pages = PdfPageSelection.EveryPage;
        return this;
    }

    /// <summary>Sets <see cref="PdfStamp.Pages"/>.</summary>
    /// <param name="pages">The pages: <c>OnPages(0..3, 5, ^1)</c>, or <c>OnPages(PdfPageSelection.Parse("1-3,6,z"))</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="pages"/> holds no item.</exception>
    public PdfStampBuilder OnPages(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _pages = pages.Items.Count > 0
            ? pages
            : throw new ArgumentException("No page is named: a stamp goes on one page at least.", nameof(pages));
        return this;
    }

    /// <summary>Sets <see cref="PdfMark.Layer"/> to <see cref="PdfMarkLayer.Over"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampBuilder Over()
    {
        _layer = PdfMarkLayer.Over;
        return this;
    }

    /// <summary>Sets <see cref="PdfMark.Layer"/> to <see cref="PdfMarkLayer.Under"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampBuilder Under()
    {
        _layer = PdfMarkLayer.Under;
        return this;
    }

    /// <summary>Gives the stamp as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="InvalidOperationException">The stamp has nothing on it.</exception>
    public PdfStamp Build() => _elements.Count > 0
        ? new PdfStamp(_elements) { Pages = _pages, Layer = _layer }
        : throw new InvalidOperationException("The stamp has nothing on it: give it a line of text at least (Line).");
}
