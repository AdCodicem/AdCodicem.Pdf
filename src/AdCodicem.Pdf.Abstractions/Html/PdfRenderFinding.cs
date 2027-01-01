using System.Globalization;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html;

/// <summary>Something of a document the PDF does not show as it asks, or that is worth knowing.</summary>
public sealed record PdfRenderFinding
{
    /// <summary>Makes a finding.</summary>
    /// <param name="severity">How much it should worry the caller.</param>
    /// <param name="code">Its code.</param>
    /// <param name="message">What was found, in English.</param>
    /// <param name="location">Where; null where it relates to no place of the document.</param>
    /// <param name="count">How many times.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not one of <see cref="PdfDiagnosticSeverity"/>'s, or <paramref name="count"/> is under 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is the default value, which is no code, or <paramref name="message"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    public PdfRenderFinding(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, HtmlLocation? location = null, int count = 1)
    {
        Severity = Enum.IsDefined(severity) ? severity : throw new ArgumentOutOfRangeException(nameof(severity), severity, "The value is not a severity.");
        Code = code.Value.Length > 0 ? code : throw new ArgumentException("The code is the default one, which is none.", nameof(code));
        ArgumentException.ThrowIfNullOrEmpty(message);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        (Message, Location, Count) = (message, location, count);
    }

    /// <summary>Gets how much the finding should worry the caller.</summary>
    public PdfDiagnosticSeverity Severity { get; }

    /// <summary>Gets the code, stable, which a caller filters on.</summary>
    public PdfDiagnosticCode Code { get; }

    /// <summary>Gets what was found, in English.</summary>
    public string Message { get; }

    /// <summary>Gets where it was found; null where it relates to no place of the document.</summary>
    public HtmlLocation? Location { get; }

    /// <summary>Gets how many times it was found at that place.</summary>
    public int Count { get; internal init; }

    /// <summary>Gives the finding as text: <c>Warning css.property-unsupported at invoice.html:12:5: … (3 times)</c>.</summary>
    /// <returns>The severity, the code, the place where it has one, the message, and how many times where it is more than one.</returns>
    public override string ToString()
    {
        var place = Location is null ? string.Empty : $" at {Location}";
        var times = Count == 1 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({Count} times)");
        return $"{Severity} {Code}{place}: {Message}{times}";
    }
}
