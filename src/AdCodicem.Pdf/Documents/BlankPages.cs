using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Tells whether a page is blank by its content: every operator of it, and of the forms it draws, is one that paints nothing,
/// and none of its annotations may show.
/// </summary>
/// <remarks>
/// <para>
/// <b>In doubt, a page is not blank</b>, since a split leaves blank pages out: content that does not decode whole or whose end
/// nothing proves, an operator that is not among those known to paint nothing, a form or a stream that is missing or is something
/// else, an annotation a viewer may draw by itself, a page, a list or an annotation cut before its end, which may lack entries.
/// </para>
/// <para>
/// <b>What it costs.</b> Content is read up to the first operator that may paint, and what a stream holds is kept: each is read once,
/// for whatever pages share it. Streams are followed from a list, each once a page, never by recursion. Every byte read is counted
/// with what a split reads (<see cref="DocumentReads"/>), which is checked after each stream.
/// </para>
/// <para>
/// <b>The index is settled</b> (<see cref="PdfFileReader.SettleIndex"/>) before the first page is told: what a stream holds is kept
/// by its number, which a rebuild may give to another.
/// </para>
/// </remarks>
/// <param name="document">The document whose pages are told.</param>
/// <param name="reads">What counts the content read.</param>
internal sealed class BlankPages(PdfDocument document, DocumentReads reads)
{
    /// <summary>The most names a stream draws and is still blank: past it, that is in doubt, and they are not kept.</summary>
    internal const int MaxDrawn = 64;

    /// <summary>
    /// The most bytes a name drawn is written in: past it, the stream is in doubt. A name is kept for as long as the process runs,
    /// and none a producer writes is as long: ISO 32000-1 (Annex C) gives 127 bytes for a name's limit.
    /// </summary>
    internal const int MaxNameLength = 127;

    private static readonly PdfName AP = PdfName.Get("AP");
    private static readonly PdfName BS = PdfName.Get("BS");
    private static readonly PdfName Border = PdfName.Get("Border");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName W = PdfName.Get("W");

    /// <summary>What each stream read holds.</summary>
    private readonly Dictionary<PdfObjectId, Content> _read = [];

    /// <summary>Gives whether <paramref name="page"/> is blank.</summary>
    /// <param name="page">The page.</param>
    /// <param name="monitor">Checked before each stream.</param>
    /// <exception cref="PdfLimitExceededException">The split read more than <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>.</exception>
    public bool IsBlank(PdfPage page, OperationMonitor monitor)
    {
        reads.Start(document);

        try
        {
            return !page.IsStandIn && !page.Dictionary.IsCut && Unpainted(page.Dictionary.GetRaw(PdfName.Annots)) && ShowsNothing(page, monitor);
        }
        finally
        {
            reads.End(document);
        }
    }

    /// <summary>Gives whether the content of <paramref name="page"/> paints nothing.</summary>
    private bool ShowsNothing(PdfPage page, OperationMonitor monitor)
    {
        reads.ThrowIfPast(document.Reader.Guard);

        var pending = new Queue<(PdfObject Value, PdfDictionary? Resources)>();
        var followed = new HashSet<PdfObjectId>();

        if (page.Dictionary.GetRaw(PdfName.Contents) is { } contents)
        {
            if (contents.Resolve() is PdfArray pieces)
            {
                if (pieces.IsCut)
                {
                    return false;
                }

                foreach (var piece in pieces)
                {
                    reads.CountNodes(1);
                    Follow(piece, page.Resources);
                }
            }
            else
            {
                Follow(contents, page.Resources);
            }
        }

        while (pending.TryDequeue(out var next))
        {
            monitor.Check();
            var content = Read(next.Value);

            if (content.MayPaint)
            {
                return false;
            }

            if (content.Drawn.Count == 0)
            {
                continue;
            }

            // A form without resources is drawn with those of what draws it, or of the page: which, readers do not agree on.
            var objects = next.Resources?.GetDictionary(PdfName.XObject);

            foreach (var name in content.Drawn)
            {
                // A form nothing names is drawn by no reader, and is damage: what it was is not known.
                if (objects?.GetRaw(name) is not { } drawn || drawn.Resolve() is not PdfStream form || form.Dictionary.GetName(PdfName.Subtype) != Form)
                {
                    return false;
                }

                Follow(drawn, form.Dictionary.GetDictionary(PdfName.Resources));
            }
        }

        return true;

        void Follow(PdfObject value, PdfDictionary? resources)
        {
            if (value is not PdfNull && (value is not PdfReference reference || followed.Add(reference.Id)))
            {
                pending.Enqueue((value, resources));
            }
        }
    }

    /// <summary>Gives whether none of <paramref name="annotations"/>, as the page holds them, may show.</summary>
    private bool Unpainted(PdfObject? annotations)
    {
        if (annotations is null or PdfNull)
        {
            return true;
        }

        if (annotations.Resolve() is not PdfArray { IsCut: false } list)
        {
            return false;
        }

        foreach (var annotation in list)
        {
            reads.CountNodes(1);

            if (annotation is not PdfNull && !(annotation.Resolve() is PdfDictionary dictionary && Unpainted(dictionary)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives whether <paramref name="annotation"/> shows in no viewer: a pop-up, or a link whose border it says has no width. Any
    /// other is drawn by its appearance or, without one, by some viewers from what it says of itself, a link's border being 1 wide
    /// where nothing gives its width.
    /// </summary>
    private static bool Unpainted(PdfDictionary annotation)
    {
        if (annotation.IsCut || annotation.Get(AP) is not null)
        {
            return false;
        }

        var subtype = annotation.GetName(PdfName.Subtype);

        return subtype == Popup || (subtype == Link && (annotation.GetDictionary(BS) is { } style
            ? style.GetNumber(W) == 0
            : annotation.GetArray(Border) is { Count: >= 3 } border && border[2].AsNumber() == 0));
    }

    /// <summary>Gives what the stream <paramref name="value"/> is, or names, holds.</summary>
    private Content Read(PdfObject value)
    {
        if (value is not PdfReference reference)
        {
            return Content.Painting;
        }

        if (!_read.TryGetValue(reference.Id, out var content))
        {
            // One that leads nowhere is content the file lost.
            content = reference.Resolve() is PdfStream stream ? Scan(stream) : Content.Painting;
            _read[reference.Id] = content;
            reads.ThrowIfPast(document.Reader.Guard);
        }

        return content;
    }

    private Content Scan(PdfStream stream)
    {
        // An image's data is no content; one of its filters would leave the data encoded. Data in another file is not read. Data
        // nothing proves the end of may be cut.
        if (stream.HasImageFilter() || stream.Dictionary.ContainsKey(F) || stream.Data.EndUnproven)
        {
            return Content.Painting;
        }

        var met = new PdfDiagnostics();
        var data = PdfFilterPipeline.Decode(
            stream, met, stream.Data.LimitGuard.Apart(), endHidden: false, reachedBefore: false, discard: false, out var leftEncoded, out var cutByGuard, out var undecoded, out _, out _);
        reads.CountContent((long)stream.Data.Length + data.Length);

        if (leftEncoded || cutByGuard || undecoded || met.Count > 0)
        {
            return Content.Painting;
        }

        HashSet<PdfName>? drawn = null;
        ReadOnlySpan<byte> name = default;
        var lexer = new PdfLexer(data.Span);

        while (true)
        {
            var token = lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    return drawn is null ? Content.Nothing : new Content(MayPaint: false, drawn);
                case PdfTokenKind.Name:
                    // Made a name only where it is drawn: names are kept for as long as the process runs.
                    name = token.Text;
                    break;
                case PdfTokenKind.LiteralString or PdfTokenKind.HexString when token.End - token.Start != token.Text.Length + 2:
                    // It has no end, and holds whatever follows it.
                    return Content.Painting;
                case PdfTokenKind.Unknown or PdfTokenKind.BraceOpen or PdfTokenKind.BraceClose:
                    return Content.Painting;
                case PdfTokenKind.Keyword when token.IsKeyword("Do"u8):
                    if (name.Length > MaxNameLength || ((drawn ??= []).Add(PdfName.Get(PdfStringDecoder.DecodeName(name, out _))) && drawn.Count > MaxDrawn))
                    {
                        return Content.Painting;
                    }

                    break;
                case PdfTokenKind.Keyword when !PaintsNothing(token.Text):
                    return Content.Painting;
            }
        }
    }

    /// <summary>
    /// Gives whether <paramref name="keyword"/> is an operator that paints nothing by itself (ISO 32000-1, Annex A), or an operand.
    /// </summary>
    private static bool PaintsNothing(ReadOnlySpan<byte> keyword)
    {
        ReadOnlySpan<byte> known =
            " q Q cm w J j M d ri i gs m l c v y h re n W W* BT ET Tc Tw Tz TL Tf Tr Ts Td TD Tm T* CS cs SC SCN sc scn G g RG rg K k MP DP BMC BDC EMC BX EX d0 d1 true false null "u8;

        // None is longer, and what is copied to the stack below is bounded.
        if (keyword.Length > 5)
        {
            return false;
        }

        Span<byte> word = stackalloc byte[keyword.Length + 2];
        word[0] = word[^1] = (byte)' ';
        keyword.CopyTo(word[1..]);
        return known.IndexOf(word) >= 0;
    }

    /// <summary>What a stream of content holds.</summary>
    /// <param name="MayPaint">Whether it paints, or may.</param>
    /// <param name="Drawn">The names it draws, where it does not paint by itself.</param>
    private readonly record struct Content(bool MayPaint, IReadOnlyCollection<PdfName> Drawn)
    {
        public static Content Nothing => new(MayPaint: false, []);

        public static Content Painting => new(MayPaint: true, []);
    }
}
