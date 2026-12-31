namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A place a viewer opens (an explicit destination, ISO 32000-1, 12.3.2.2): a page of a document, shown as its
/// <see cref="Fit"/> says, with the numbers that fit takes. Immutable, and safe to share.
/// </summary>
/// <remarks>
/// <para>
/// The numbers are in the page's user space. Each fit takes its own, and a destination is written with those alone:
/// <see cref="PdfDestinationFit.XYZ"/> its <see cref="Left"/>, <see cref="Top"/> and <see cref="Zoom"/>;
/// <see cref="PdfDestinationFit.FitH"/> and <see cref="PdfDestinationFit.FitBH"/> its <see cref="Top"/>;
/// <see cref="PdfDestinationFit.FitV"/> and <see cref="PdfDestinationFit.FitBV"/> its <see cref="Left"/>;
/// <see cref="PdfDestinationFit.FitR"/> its <see cref="Left"/>, <see cref="Bottom"/>, <see cref="Right"/> and
/// <see cref="Top"/>; the others none. A number left null is written as null, which keeps what the viewer shows; a
/// <see cref="PdfDestinationFit.FitR"/> needs its four.
/// </para>
/// <para>
/// Read from a document, a destination is one ISO 32000-1 defines (Table 151), as pdf.js checks one before it opens it: its
/// page — a page object the page tree lists, or a page's index —, one of the eight fits, and the numbers that fit takes, each
/// a number or null, a <see cref="PdfDestinationFit.FitR"/>'s four numbers; the document has no other. A number that is not
/// finite, and a magnification that is not above 0, is read as null, which keeps what the viewer shows.
/// </para>
/// </remarks>
public sealed record PdfDestination
{
    /// <summary>Initializes a destination that shows the whole of the page at <paramref name="page"/>.</summary>
    /// <param name="page">The page's index in its document.</param>
    public PdfDestination(PdfPageIndex page) => Page = page;

    /// <summary>Gets the index of the page the destination opens, in its document.</summary>
    public PdfPageIndex Page { get; init; }

    /// <summary>Gets how the destination shows its page; <see cref="PdfDestinationFit.Fit"/> by default, the whole page.</summary>
    /// <exception cref="ArgumentException">The value is the default of <see cref="PdfDestinationFit"/>, which names no fit.</exception>
    public PdfDestinationFit Fit
    {
        get;
        init => field = string.IsNullOrEmpty(value.Value)
            ? throw new ArgumentException("The fit is the type's default, which names no fit: give one of PdfDestinationFit's.", nameof(Fit))
            : value;
    } = PdfDestinationFit.Fit;

    /// <summary>Gets the left edge the page is shown from, or null to keep the viewer's.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? Left
    {
        get;
        init => field = Finite(value, nameof(Left));
    }

    /// <summary>Gets the top edge the page is shown from, or null to keep the viewer's.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? Top
    {
        get;
        init => field = Finite(value, nameof(Top));
    }

    /// <summary>Gets the right edge of the rectangle <see cref="PdfDestinationFit.FitR"/> shows.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? Right
    {
        get;
        init => field = Finite(value, nameof(Right));
    }

    /// <summary>Gets the bottom edge of the rectangle <see cref="PdfDestinationFit.FitR"/> shows.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? Bottom
    {
        get;
        init => field = Finite(value, nameof(Bottom));
    }

    /// <summary>Gets the magnification <see cref="PdfDestinationFit.XYZ"/> shows the page at, or null to keep the viewer's.</summary>
    /// <exception cref="ArgumentException">The value is its type's default, which is no magnification.</exception>
    public PdfMagnification? Zoom
    {
        get;
        init => field = value is { Value: 0 }
            ? throw new ArgumentException("The value is no magnification: give null to keep the viewer's.", nameof(Zoom))
            : value;
    }

    private static double? Finite(double? value, string name) =>
        value is { } number && !double.IsFinite(number) ? throw new ArgumentOutOfRangeException(name, value, "A destination's number is finite.") : value;
}
