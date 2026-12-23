using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>What Pillow reads in an image file.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusImage
{
    /// <summary>
    /// Each frame of a TIFF, in the file's order; the one image of any other format; null where <see cref="NotRead"/> says why
    /// there is none.
    /// </summary>
    public CorpusImageFrame[]? Frames { get; init; }

    /// <summary>Why Pillow reads no image in a damaged file: the error it gives.</summary>
    public string? NotRead { get; init; }
}

/// <summary>One image of an image file, before any orientation is applied.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusImageFrame
{
    /// <summary>The width in pixels, as stored.</summary>
    public required int Width { get; init; }

    /// <summary>The height in pixels, as stored.</summary>
    public required int Height { get; init; }

    /// <summary>Pillow's mode: <c>1</c>, <c>L</c>, <c>P</c>, <c>RGB</c>, <c>CMYK</c> and so on.</summary>
    public required string Mode { get; init; }

    /// <summary>The horizontal and vertical resolution in dots per inch, to four decimals; null where the file states none.</summary>
    public double[]? Resolution { get; init; }

    /// <summary>The value of the EXIF or TIFF orientation tag, 1 to 8, or an invalid 0; null where there is none.</summary>
    public int? Orientation { get; init; }
}

/// <summary>What an XML invoice is, and the KoSIT validator's verdict on it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusInvoice
{
    /// <summary><c>cii</c>, <c>ubl-invoice</c> or <c>ubl-credit-note</c>.</summary>
    public required string Syntax { get; init; }

    /// <summary>The specification identifier the invoice states (BT-24), as written.</summary>
    public required string Profile { get; init; }

    /// <summary>Whether the KoSIT validator accepts the invoice; null where <see cref="NotJudged"/> says why it gives no verdict.</summary>
    public bool? Accepted { get; init; }

    /// <summary>Why the KoSIT validator gives no verdict.</summary>
    public string? NotJudged { get; init; }
}

/// <summary>The form data an independent tool reads in an FDF or XFDF file.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusExchange
{
    /// <summary>Each field, in the file's order.</summary>
    public required CorpusExchangeField[] Fields { get; init; }
}

/// <summary>One field of an exchange file.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusExchangeField
{
    /// <summary>The fully qualified name.</summary>
    public required string Name { get; init; }

    /// <summary>The value: a string, an array of strings where the field has several, or null.</summary>
    public required JsonElement? Value { get; init; }
}

/// <summary>What an independent tool reads in an e-mail.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusMessage
{
    /// <summary>The decoded value of each header a test asks for, by name.</summary>
    public required IReadOnlyDictionary<string, string> Headers { get; init; }

    /// <summary>Text the body must hold.</summary>
    public string[]? BodyContains { get; init; }

    /// <summary>The attachments, in the message's order.</summary>
    public required CorpusMessageAttachment[] Attachments { get; init; }
}

/// <summary>One file attached to a message.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusMessageAttachment
{
    /// <summary>The decoded file name; null where the message gives none.</summary>
    public required string? Name { get; init; }

    /// <summary>The SHA-256 of the decoded bytes, in lower-case hexadecimal.</summary>
    public required string Sha256 { get; init; }
}

/// <summary>What an independent tool reads in a Word document.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusDocx
{
    /// <summary>The headings, in document order.</summary>
    public required CorpusDocxHeading[] Headings { get; init; }

    /// <summary>The tables, in document order.</summary>
    public required CorpusDocxTable[] Tables { get; init; }

    /// <summary>The PDF Word made of this very version, itself an entry of the manifest; null where there is none.</summary>
    public string? WordPdf { get; init; }
}

/// <summary>One heading of a Word document.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusDocxHeading
{
    /// <summary>The outline level, 1 to 9.</summary>
    public required int Level { get; init; }

    public required string Text { get; init; }
}

/// <summary>One table of a Word document.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusDocxTable
{
    public required int Rows { get; init; }

    /// <summary>The columns of the table's grid.</summary>
    public required int Columns { get; init; }
}
