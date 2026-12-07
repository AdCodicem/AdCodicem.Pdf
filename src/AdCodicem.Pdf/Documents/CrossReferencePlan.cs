using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a full rewrite writes to locate its objects (M03, *Cross-reference output*): a classic table or a cross-reference
/// stream, with object streams or without, decided before the header is written — the output version, which a stream raises
/// to 1.5 (ADR 40), reads it.
/// </summary>
/// <param name="Stream">Whether the save writes a cross-reference stream rather than a classic table.</param>
/// <param name="ObjectStreams">Whether the save gathers objects into object streams, which only a stream can locate.</param>
internal readonly record struct CrossReferencePlan(bool Stream, bool ObjectStreams)
{
    private static readonly PdfName XRefStm = PdfName.Get("XRefStm");

    /// <summary>Gets whether the save writes a cross-reference stream or an object stream, which PDF 1.5 brought (ISO 32000-1, 7.5.7 and 7.5.8).</summary>
    public bool NeedsPdf15 => Stream || ObjectStreams;

    /// <summary>
    /// Refuses <paramref name="options"/> that ask for object streams with a classic table, which cannot locate them, or with
    /// an incremental update, which writes none: before anything is read or written.
    /// </summary>
    /// <exception cref="ArgumentException">The options ask for object streams with either.</exception>
    public static void Check(PdfSaveOptions options)
    {
        if (options.Mode == PdfSaveMode.Incremental && options.ObjectStreams == PdfObjectStreamMode.Generate)
        {
            throw new ArgumentException(
                "PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.Mode is Incremental: an incremental update writes no object stream, so that its revision stays small and a signature dictionary it holds stays where a /ByteRange can reach it.",
                nameof(options));
        }

        if (options.ObjectStreams == PdfObjectStreamMode.Generate && options.CrossReference == PdfCrossReferenceFormat.Table)
        {
            throw new ArgumentException(
                "PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.CrossReference is Table: a classic table cannot say where in an object stream an object is. Ask for Stream, or Auto, which writes one for object streams.",
                nameof(options));
        }
    }

    /// <summary>
    /// Decides what a full rewrite of <paramref name="document"/>, whose catalog is <paramref name="catalog"/>, writes, as
    /// <paramref name="options"/> ask, and reports in <paramref name="diagnostics"/> a PDF/A-1 claim the caller's choice
    /// breaks.
    /// </summary>
    /// <remarks>
    /// <see cref="PdfCrossReferenceFormat.Auto"/> follows the newest section the reader read: a stream, or a table that names
    /// one through <c>/XRefStm</c> — a hybrid file, never written, since it served readers from before PDF 1.5 —, gives a
    /// stream; a table, a table. A file the reader read no section of, its index rebuilt, gives a stream when the rebuild
    /// found one, or an object stream, and a table otherwise. Object streams go with a stream under
    /// <see cref="PdfObjectStreamMode.Auto"/>. A document claiming PDF/A-1 gets a table and no object stream unless the caller
    /// asks for either.
    /// </remarks>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding the metadata reached one of the document's limits, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    public static CrossReferencePlan For(PdfDocument document, PdfDictionary catalog, PdfSaveOptions options, PdfDiagnostics diagnostics)
    {
        // A table leaves nothing to choose — no object stream goes with it, and nothing is reported —: the packet is decoded
        // only where the claim decides something.
        var claimsPdfA1 = options.CrossReference != PdfCrossReferenceFormat.Table && PdfAClaim.Part(catalog) == 1;

        var stream = options.CrossReference switch
        {
            PdfCrossReferenceFormat.Table => false,
            PdfCrossReferenceFormat.Stream => true,
            _ => options.ObjectStreams == PdfObjectStreamMode.Generate || (!claimsPdfA1 && InputUsesStreams(document.Reader)),
        };

        var objectStreams = options.ObjectStreams switch
        {
            PdfObjectStreamMode.Never => false,
            PdfObjectStreamMode.Generate => true,
            _ => stream && !claimsPdfA1,
        };

        // Object streams come only with a cross-reference stream, which Check made sure of.
        if (claimsPdfA1 && stream)
        {
            var what = objectStreams ? "a cross-reference stream and object streams" : "a cross-reference stream";
            diagnostics.Add(
                PdfDiagnosticSeverity.ConformanceLoss,
                PdfDiagnosticCodes.WriteConformanceLost,
                $"The document claims PDF/A-1, which admits no cross-reference stream and no object stream: the save wrote {what}, as PdfSaveOptions asked, and the file written does not conform.");
        }

        return new CrossReferencePlan(stream, objectStreams);
    }

    /// <summary>Whether the input's newest section the reader read is a cross-reference stream, or a table naming one.</summary>
    internal static bool InputUsesStreams(PdfFileReader reader)
    {
        foreach (var section in reader.Structure.Sections)
        {
            if (section.State is not (XRefSectionState.Read or XRefSectionState.Relocated) || section.IsHybridStream)
            {
                continue;
            }

            return section.Kind == XRefSectionKind.Stream || section.Trailer?.ContainsKey(XRefStm) == true;
        }

        if (reader.ScannedCrossReferenceStreams.Count > 0)
        {
            return true;
        }

        foreach (var (_, entry) in reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed)
            {
                return true;
            }
        }

        return false;
    }
}
