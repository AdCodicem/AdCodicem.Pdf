using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The PDF/A and PDF/UA claims of an XMP packet: the parts and the PDF/A conformance level its identification schemas give.</summary>
/// <param name="PdfAPart">The <c>pdfaid:part</c> claimed, 0 for none.</param>
/// <param name="PdfAConformance">The <c>pdfaid:conformance</c>, upper case — <c>A</c>, <c>B</c>, <c>U</c> —, or null where none is given.</param>
/// <param name="PdfUAPart">The <c>pdfuaid:part</c> claimed, 0 for none.</param>
internal sealed record ConformanceClaims(int PdfAPart = 0, string? PdfAConformance = null, int PdfUAPart = 0)
{
    /// <summary>The longest <c>pdfaid:conformance</c> kept: PDF/A's levels are one letter each (ISO 19005-1 to 4).</summary>
    internal const int MaxConformanceLength = 16;

    /// <summary>Gets the claims of a document that makes none.</summary>
    public static ConformanceClaims None { get; } = new();

    /// <summary>Gets the PDF/A claim as a person reads it — <c>PDF/A-2a</c> —, or null.</summary>
    public string? PdfA => PdfAPart > 0 ? string.Create(CultureInfo.InvariantCulture, $"PDF/A-{PdfAPart}{PdfAConformance?.ToLowerInvariant()}") : null;

    /// <summary>Gets the PDF/UA claim as a person reads it — <c>PDF/UA-1</c> —, or null.</summary>
    public string? PdfUA => PdfUAPart > 0 ? string.Create(CultureInfo.InvariantCulture, $"PDF/UA-{PdfUAPart}") : null;

    /// <summary>Gets a value indicating whether the PDF/A claim asks for a tagged document: level <c>a</c>.</summary>
    public bool PdfANeedsTags => PdfAConformance == "A";

    /// <summary>Gets a value indicating whether the PDF/A claim allows no <c>Annot</c> element: PDF/A-1a has the structure types of PDF 1.4 (ISO 19005-1, 6.8.3.4).</summary>
    public bool LacksAnnot => PdfAPart == 1 && PdfANeedsTags;

    /// <summary>Reads the claims a packet makes: the first value of each property, a part that is no positive number none.</summary>
    public static ConformanceClaims Of(XmpPacket packet)
    {
        string? pdfAPart = null;
        string? conformance = null;
        string? pdfUAPart = null;

        foreach (var claim in packet.Claims)
        {
            switch (claim.Namespace, claim.Name)
            {
                case (XmpPropertyInfo.PdfAIdentification, "part"):
                    pdfAPart ??= claim.Value;
                    break;
                case (XmpPropertyInfo.PdfAIdentification, "conformance"):
                    conformance ??= claim.Value;
                    break;
                case (XmpPropertyInfo.PdfUAIdentification, "part"):
                    pdfUAPart ??= claim.Value;
                    break;
            }
        }

        var level = conformance?.Trim();

        // A level PDF/A defines is one letter: a longer value, which no valid packet holds, is kept to its first characters,
        // still told from every level defined, so that what a packet claims never weighs more than that.
        if (level is { Length: > MaxConformanceLength })
        {
            level = level[..(char.IsHighSurrogate(level[MaxConformanceLength - 1]) ? MaxConformanceLength - 1 : MaxConformanceLength)];
        }

        return new ConformanceClaims(Part(pdfAPart), string.IsNullOrEmpty(level) ? null : level.ToUpperInvariant(), Part(pdfUAPart));
    }

    /// <summary>
    /// Reads the claims of <paramref name="catalog"/>'s packet: <see cref="None"/> where it has none, null where it does not
    /// decode whole or parse.
    /// </summary>
    public static ConformanceClaims? Read(PdfDictionary catalog)
    {
        if (catalog.Get(PdfName.Metadata) is not PdfStream stream)
        {
            return None;
        }

        var bytes = Decode(stream, out var whole);
        return whole && XmpPacketReader.Read(bytes.Span, out _) is { } packet ? Of(packet) : null;
    }

    /// <summary>
    /// Decodes a metadata stream aside, and says whether it decoded whole: no guard ended or cut it, every filter was known,
    /// and decoding met no fault — a warning or worse.
    /// </summary>
    /// <param name="stream">The metadata stream.</param>
    /// <param name="whole">Whether it decoded whole.</param>
    /// <param name="guards">
    /// The diagnostics of a document whose caller's operation reads the claim, an edit judged by it: a guard decoding reaches
    /// is reported there once, as a decoding of the stream reports it, and counted each time, or thrown where the document was
    /// opened to throw at one. Null for a save's or a merge's read, which reads the packet as one that does not decode whole
    /// then.
    /// </param>
    /// <exception cref="PdfLimitExceededException">A guard was reached, the document opened to throw at one, and <paramref name="guards"/> given.</exception>
    public static ReadOnlyMemory<byte> Decode(PdfStream stream, out bool whole, PdfDiagnostics? guards = null) => DecodeWeighed(stream, out whole, out _, guards);

    /// <summary>Decodes a stream as <see cref="Decode(PdfStream, out bool, PdfDiagnostics?)"/> does, and says what it took.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="whole">Whether what is given is all it holds.</param>
    /// <param name="produced">How many bytes the decoding produced, every filter's output counted.</param>
    /// <param name="guards">Where a guard reached is reported.</param>
    /// <exception cref="PdfLimitExceededException">A guard was reached, the document opened to throw at one, and <paramref name="guards"/> given.</exception>
    public static ReadOnlyMemory<byte> DecodeWeighed(PdfStream stream, out bool whole, out long produced, PdfDiagnostics? guards)
    {
        var decoding = new PdfDiagnostics();
        ReadOnlyMemory<byte> bytes;

        try
        {
            bytes = PdfFilterPipeline.Decode(stream, decoding, endHidden: false, reachedBefore: false, out var leftEncoded, out var cut, out var undecoded, out produced);
            whole = !leftEncoded && !cut && !undecoded && !Faulted(decoding);
        }
        catch (PdfLimitExceededException) when (guards is null)
        {
            // A document opened to throw at a guard: the packet is read as one that does not decode whole.
            whole = false;
            produced = 0;
            return ReadOnlyMemory<byte>.Empty;
        }

        if (guards is not null)
        {
            // Through the document's record of its decodings, which holds each report once however often the stream is
            // decoded (#144); data MaxStreamLength cut was reported as the reader read it.
            var decodings = guards.Decodings;
            var mark = decodings.GetMark();

            foreach (var entry in decoding)
            {
                if (entry.Code.IsLimit && !(entry.Code == PdfDiagnosticCode.LimitStreamLength && stream.Data.CutByGuard))
                {
                    decodings.ReachLimit(entry.Code, entry.Message, entry.Position);
                }
            }

            decodings.MoveDecodingReportsTo(guards, mark);
        }

        return bytes;
    }

    /// <summary>Whether decoding met a fault, a warning or worse: one past the diagnostics' capacity counts.</summary>
    private static bool Faulted(PdfDiagnostics decoding) => decoding.HasWarnings || decoding.HasConformanceLoss;

    private static int Part(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var part) && part > 0 ? part : 0;
}
