using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The codes <c>stamp</c> and <c>bates</c> put on pages, each read from a <see cref="BarcodeSpecification"/>.</summary>
internal static class BarcodeMarks
{
    /// <summary>Writes a text as the content of a specification, what has a meaning there escaped.</summary>
    public static string Escaped(string text) =>
        text.Replace("%", "%25", StringComparison.Ordinal).Replace("&", "%26", StringComparison.Ordinal).Replace("?", "%3F", StringComparison.Ordinal);

    /// <summary>Says where a fault is in a text, or nothing where it is at its start: a fault of the whole text is there too.</summary>
    /// <param name="text">The text, as it was typed.</param>
    /// <param name="place">The place of the fault in what <see cref="Escaped"/> makes of it; negative where the fault is not of the text.</param>
    public static string At(string text, int place)
    {
        var typed = 0;

        for (var escaped = 0; escaped < place && typed < text.Length; typed++)
        {
            escaped += text[typed] is '%' or '&' or '?' ? 3 : 1;
        }

        return typed == 0 ? string.Empty : FormattableString.Invariant($", at position {typed}");
    }

    /// <summary>Reads a specification made of what the command line says.</summary>
    /// <param name="text">The specification.</param>
    /// <param name="refusal">Makes the error of a fault, which names the option at fault.</param>
    /// <exception cref="ToolUsageException"><paramref name="text"/> is no specification.</exception>
    public static BarcodeSpecification Read(string text, Func<BarcodeSpecificationFault, ToolUsageException> refusal) =>
        BarcodeSpecification.Check(text) switch
        {
            BarcodeSpecification specification => specification,
            BarcodeSpecificationFault fault => throw refusal(fault),
            null => throw new InvalidOperationException("A check gives the specification or the fault."),
        };

    /// <summary>Gives what a stamp draws of a specification.</summary>
    public static PdfStampElement ElementOf(BarcodeSpecification specification)
    {
        var builder = PdfStamp.CreateBuilder();
        return (specification.Code switch
        {
            LinearBarcode linear => builder.Barcode(linear, specification.Width, specification.Height, StyleOf(specification)),
            MatrixBarcode matrix => builder.Barcode(matrix, specification.Width),
        }).Build().Elements[0];
    }

    /// <summary>Gives a numbering whose pages have their number in a code too.</summary>
    /// <param name="numbering">The numbering.</param>
    /// <param name="given">The specification the option gives, which has no content.</param>
    /// <param name="option">The option.</param>
    /// <param name="first">The first page's number, whose code sets the size of all.</param>
    /// <exception cref="ToolUsageException"><paramref name="given"/> is no specification without its content, or cannot say a number.</exception>
    public static PdfBatesNumbering Numbered(PdfBatesNumbering numbering, string given, ToolOption option, PdfBatesNumber first)
    {
        var question = given.IndexOf('?', StringComparison.Ordinal);

        if (question >= 0 && Array.Exists(given[(question + 1)..].Split('&'), static part => part.StartsWith("data=", StringComparison.Ordinal)))
        {
            throw Refused("the code says each page's number: leave its data out.");
        }

        if ((question < 0 ? given : given[..question]) is "ean13" or "ean8" or "upca" or "upce")
        {
            throw Refused("an EAN or a UPC is the number of an article: a page's goes in a code128, a qr, a datamatrix or a pdf417.");
        }

        var lead = $"{given}{(question < 0 ? "?" : question == given.Length - 1 ? "" : "&")}data=";

        // A range of none: the highest number has none after it, which numbering the pages is left to say.
        var text = new PdfBatesRange(first, 0, numbering.Prefix, numbering.Digits, numbering.Suffix).TextOf(first);
        var sample = Read(lead + Escaped(text), fault => fault.Position < lead.Length
            ? Refused(FormattableString.Invariant($"at position {fault.Position}, {fault.Message}"))
            : Unsaid(text, fault));

        return (sample.Code switch
        {
            LinearBarcode => numbering.ToBuilder().Barcode(page => (LinearBarcode)Of(page), sample.Width, sample.Height, StyleOf(sample)),
            MatrixBarcode => numbering.ToBuilder().Barcode(page => (MatrixBarcode)Of(page), sample.Width, sample.Height),
        }).Build();

        Barcode Of(PdfBatesPage page) => Read(lead + Escaped(page.Bates), fault => Unsaid(page.Bates, fault)).Code;

        ToolUsageException Unsaid(string number, BarcodeSpecificationFault fault) => Refused($"it cannot say '{number.Printable()}'{At(number, fault.Position - lead.Length)}. {fault.Message}");

        ToolUsageException Refused(string why) => new($"Invalid value '{given.Printable()}' of {option.Name}: {why}");
    }

    private static LinearBarcodeStyle StyleOf(BarcodeSpecification specification) =>
        specification.ShowsText ? LinearBarcodeStyle.Default : LinearBarcodeStyle.CreateBuilder().HideText().Build();
}
