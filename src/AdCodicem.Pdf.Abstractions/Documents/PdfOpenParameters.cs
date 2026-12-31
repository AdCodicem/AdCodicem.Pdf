using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The open parameters of a PDF file's address, what follows its number sign (RFC 8118, section 3; ISO 32000-2, annex O): the
/// page or the named destination a viewer opens, and how it shows it, as in <c>exhibit.pdf#page=3&amp;zoom=150</c>. Immutable,
/// and safe to share.
/// </summary>
/// <remarks>
/// Parameters that say something else — a search, a comment, form data, a toolbar — are not read, nor written. What an address
/// says is the caller's to put in it: give <see cref="Format"/>'s text after the number sign.
/// </remarks>
public sealed record PdfOpenParameters
{
    /// <summary>Gets the parameters that say nothing: the file opens as it does itself.</summary>
    public static PdfOpenParameters None { get; } = new();

    /// <summary>Gets the page opened, counted from 0 as everywhere in the library, where the address counts from 1; null for none.</summary>
    public PdfPageIndex? Page { get; init; }

    /// <summary>Gets the named destination opened, which a viewer takes over the page; null for none.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    public string? NamedDestination
    {
        get;
        init => field = value is "" ? throw new ArgumentException("The name of a destination is not empty; null gives none.", nameof(NamedDestination)) : value;
    }

    /// <summary>Gets how the page is shown; null to leave it to the viewer.</summary>
    public PdfOpenView? View { get; init; }

    /// <summary>
    /// Reads the parameters of <paramref name="fragment"/>: from left to right, the last of each kind standing. One that is
    /// unknown or malformed is passed over, as a viewer does. A fragment without an equal sign is the name of a destination, as in
    /// <c>exhibit.pdf#chapter</c>.
    /// </summary>
    /// <param name="fragment">What follows the number sign of the address, with it or without.</param>
    /// <returns>The parameters, <see cref="None"/> where there is none to read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fragment"/> is null.</exception>
    public static PdfOpenParameters Parse(string fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        return Parse(fragment.AsSpan());
    }

    /// <summary>Reads the parameters of <paramref name="fragment"/>, as <see cref="Parse(string)"/> does.</summary>
    internal static PdfOpenParameters Parse(ReadOnlySpan<char> fragment)
    {
        fragment = fragment.TrimStart('#');

        // A fragment that gives no value is a name, as pdf.js, Chromium and LibreOffice have it.
        if (!fragment.Contains('='))
        {
            return fragment.IsEmpty ? None : new PdfOpenParameters { NamedDestination = Uri.UnescapeDataString(fragment) };
        }

        PdfPageIndex? page = null;
        string? name = null;
        PdfOpenView? view = null;

        // RFC 8118 has a number sign part two parameters as an ampersand does.
        foreach (var range in fragment.SplitAny('&', '#'))
        {
            var parameter = fragment[range];
            var equal = parameter.IndexOf('=');

            if (equal < 0)
            {
                continue;
            }

            var key = parameter[..equal];
            var value = parameter[(equal + 1)..];

            if (Is(key, "page"))
            {
                page = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? PdfPageIndex.Create(number - 1) : page;
            }
            else if (Is(key, "nameddest"))
            {
                name = value.Length > 0 ? Uri.UnescapeDataString(value) : name;
            }
            else if (Is(key, "zoom"))
            {
                view = Zoomed(value) ?? view;
            }
            else if (Is(key, "view"))
            {
                view = Fitted(value) ?? view;
            }
            else if (Is(key, "viewrect"))
            {
                view = Framed(value) ?? view;
            }
            else if (Is(key, "ef"))
            {
                // What follows is said of a file embedded in this one.
                break;
            }
        }

        return page is null && name is null && view is null ? None : new PdfOpenParameters { Page = page, NamedDestination = name, View = view };

        static bool Is(ReadOnlySpan<char> key, string name) => key.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Writes the parameters as an address holds them after its number sign: the named destination, the page, then the view,
    /// which a viewer applies to what it opened before.
    /// </summary>
    /// <returns>The parameters, without the number sign; empty for <see cref="None"/>.</returns>
    public string Format()
    {
        var text = new StringBuilder();

        if (NamedDestination is { } name)
        {
            Next().Append("nameddest=").Append(Uri.EscapeDataString(name));
        }

        if (Page is { } page)
        {
            Next().Append(CultureInfo.InvariantCulture, $"page={(long)page.Value + 1}");
        }

        switch (View)
        {
            case PdfZoomView { Left: { } left, Top: { } top } zoom:
                Next().Append("zoom=").Append(Number(zoom.Zoom * 100)).Append(',').Append(Number(left)).Append(',').Append(Number(top));
                break;
            case PdfZoomView zoom:
                Next().Append("zoom=").Append(Number(zoom.Zoom * 100));
                break;
            case PdfFitView { Position: { } position } fit:
                Next().Append("view=").Append(fit.Fit.Value).Append(',').Append(Number(position));
                break;
            case PdfFitView fit:
                Next().Append("view=").Append(fit.Fit.Value);
                break;
            case PdfRectangleView frame:
                Next().Append("viewrect=").Append(Number(frame.Left)).Append(',').Append(Number(frame.Top)).Append(',').Append(Number(frame.Width)).Append(',').Append(Number(frame.Height));
                break;
            case null:
                break;
        }

        return text.ToString();

        StringBuilder Next() => text.Length == 0 ? text : text.Append('&');

        // No exponent, which viewers do not read; what is past ten decimals no screen shows.
        static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    /// <summary>Gives <see cref="Format"/>'s text.</summary>
    /// <returns>The parameters, without the number sign.</returns>
    public override string ToString() => Format();

    private static PdfZoomView? Zoomed(ReadOnlySpan<char> value)
    {
        Span<double> numbers = stackalloc double[3];
        return Numbers(value, numbers) switch
        {
            1 when PdfMagnification.TryCreate(numbers[0] / 100, out var zoom) => new PdfZoomView(zoom),
            3 when PdfMagnification.TryCreate(numbers[0] / 100, out var zoom) => new PdfZoomView(zoom, (numbers[1], numbers[2])),
            _ => null,
        };
    }

    private static PdfFitView? Fitted(ReadOnlySpan<char> value)
    {
        var comma = value.IndexOf(',');
        var keyword = comma < 0 ? value : value[..comma];

        if (keyword.Length > 5 || !PdfDestinationFit.TryCreate(keyword.ToString(), out var fit) || !PdfFitView.Takes(fit))
        {
            return null;
        }

        Span<double> position = stackalloc double[1];
        return new PdfFitView(fit, comma >= 0 && PdfFitView.HasPosition(fit) && Numbers(value[(comma + 1)..], position) == 1 ? position[0] : null);
    }

    private static PdfRectangleView? Framed(ReadOnlySpan<char> value)
    {
        Span<double> numbers = stackalloc double[4];
        return Numbers(value, numbers) == 4 && numbers[2] > 0 && numbers[3] > 0 ? new PdfRectangleView(numbers[0], numbers[1], numbers[2], numbers[3]) : null;
    }

    /// <summary>Reads the numbers of <paramref name="value"/>, parted by commas, into <paramref name="numbers"/>: how many, or none where one is no finite number or they are more.</summary>
    private static int Numbers(ReadOnlySpan<char> value, Span<double> numbers)
    {
        var count = 0;

        foreach (var range in value.Split(','))
        {
            if (count == numbers.Length
                || !double.TryParse(value[range], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out numbers[count])
                || !double.IsFinite(numbers[count]))
            {
                return 0;
            }

            count++;
        }

        return count;
    }
}
