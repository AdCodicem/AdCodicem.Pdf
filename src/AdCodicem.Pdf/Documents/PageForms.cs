using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes pages of a document as form XObjects (ISO 32000-1, 8.10) through the copier of its objects: what an imposed sheet, or a page
/// another page is laid over, draws.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a form keeps of its page.</b> Its content, its effective resources, its crop box as <c>/BBox</c>, its transparency group, its
/// associated files and its metadata. Its <c>/Matrix</c> undoes <c>/Rotate</c>, <c>/UserUnit</c> and where its crop box lies. Its
/// annotations and its keys into the parent tree are the caller's to carry, or to report.
/// </para>
/// <para>
/// <b>Its content stands alone.</b> A single stream that saves and restores as many graphics states, and closes what it opens, keeps the
/// bytes the file encodes it with. Any other content is decoded, joined, given what it lacks (<see cref="PdfContentBalance"/>) and
/// compressed once.
/// </para>
/// <para>
/// <b>What it costs.</b> A stream is copied as it is encoded, and decoded once to be checked. What pages, or an array, name again, and what decodes to more than real content does, is weighed against
/// <see cref="PdfReaderLimits.MaxContentCheckLength"/>, and content joined is held to
/// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>: past either, the operation is refused rather than content cut.
/// </para>
/// </remarks>
/// <param name="copier">The copier of the pages' document.</param>
/// <param name="guard">The document's guards.</param>
/// <param name="entries">Receives what was done to a page's content.</param>
/// <param name="part">The part of the operation the document is; null for none.</param>
internal sealed class PageForms(PdfObjectCopier copier, PdfLimitGuard guard, List<PdfOperationEntry> entries, int? part = null)
{
    /// <summary>What a value of an array of streams weighs, for the array may be many pages'.</summary>
    private const int ElementCost = 16;

    /// <summary>What a stream named again weighs beside its data: it is loaded, and a decoder set up.</summary>
    private const int StreamCost = 1024;

    /// <summary>
    /// How many bytes decoded of each byte read a stream met for the first time is not weighed for: content real files hold decodes to
    /// some twenty times its length at most, and a document of any length is imposed whole.
    /// </summary>
    private const long UnweighedRatio = 64;

    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Group = PdfName.Get("Group");
    private static readonly PdfName I = PdfName.Get("I");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");
    private static readonly PdfName Metadata = PdfName.Get("Metadata");

    /// <summary>The entries of a content stream's dictionary that say how its data is encoded, and where it lies.</summary>
    private static readonly PdfName[] EncodingNames =
        [PdfName.Filter, PdfName.Get("DecodeParms"), PdfName.Get("DL"), PdfName.Get("F"), PdfName.Get("FFilter"), PdfName.Get("FDecodeParms")];

    /// <summary>What each stream read alone leaves open; null where it does not decode whole.</summary>
    private readonly Dictionary<PdfObjectId, PdfContentBalance?> _balances = [];

    /// <summary>The transparency groups written, by the object of the source each is.</summary>
    private readonly Dictionary<PdfObjectId, PdfReference> _groups = [];

    /// <summary>The streams a page read before had.</summary>
    private readonly HashSet<PdfObjectId> _read = [];

    private long _weighed;

    /// <summary>Writes <paramref name="page"/> as a form; one that has no content is given without.</summary>
    /// <param name="page">The page.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <exception cref="PdfLimitExceededException">
    /// The page's content passes a guard: what would be written in its place is not what the file holds.
    /// </exception>
    public PageForm Write(PdfPage page, byte[] buffer)
    {
        var matrix = ContentMatrix.OfPage(page);
        var shown = matrix.Apply(page.CropBox);
        var streams = StreamsOf(page);

        if (streams.Count == 0)
        {
            return new PageForm(shown.Width, shown.Height, matrix);
        }

        var dictionary = Describe(page, matrix);
        var data = streams is [var single] ? Alone(single, page.Index, dictionary) : Joined(streams, page.Index, dictionary);
        return new PageForm(shown.Width, shown.Height, matrix, new PdfFormReference(PdfObjectCopier.Own(copier.WriteForm(dictionary, data, buffer))));
    }

    /// <summary>Gives the form's dictionary, without what its data adds.</summary>
    private PdfDictionary Describe(PdfPage page, in ContentMatrix matrix)
    {
        var dictionary = new PdfDictionary(9);
        dictionary.Set(PdfName.Type, PdfName.XObject);
        dictionary.Set(PdfName.Subtype, Form);
        dictionary.Set(BBox, new PdfArray([
            new PdfReal(page.CropBox.Left), new PdfReal(page.CropBox.Bottom), new PdfReal(page.CropBox.Right), new PdfReal(page.CropBox.Top)]));

        if (matrix != ContentMatrix.Identity)
        {
            dictionary.Set(Matrix, matrix.ToArray());
        }

        dictionary.Set(PdfName.Resources, ResourcesOf(page));

        if (GroupOf(page) is { } group)
        {
            dictionary.Set(Group, group);
        }

        foreach (var key in (ReadOnlySpan<PdfName>)[AF, Metadata])
        {
            if (page.Dictionary.GetRaw(key) is { } value)
            {
                dictionary.Set(key, value);
            }
        }

        return dictionary;
    }

    /// <summary>Gives the page's transparency group as a form's, one that pages share being written once; null for none.</summary>
    private PdfObject? GroupOf(PdfPage page)
    {
        var id = (page.Dictionary.GetRaw(Group) as PdfReference)?.Id;

        if (id is { } met && _groups.TryGetValue(met, out var written))
        {
            return written;
        }

        if (page.Dictionary.Get(Group) is not PdfDictionary group)
        {
            return null;
        }

        // A page's group is isolated whatever it says (ISO 32000-1, 11.4.7); a form's is where it says so.
        var isolated = group.Clone();
        isolated.Set(I, PdfBoolean.True);

        if (id is not { } shared)
        {
            return isolated;
        }

        written = copier.WriteOnce(isolated);
        _groups.Add(shared, written);
        return written;
    }

    /// <summary>Gives the page's effective resources, without those its content does not name where the copier leaves them behind.</summary>
    private PdfObject ResourcesOf(PdfPage page)
    {
        var resources = page.Values.Resources ?? new PdfDictionary(0);

        if (copier.Resources is not { } usage)
        {
            return resources;
        }

        var own = page.Dictionary.Clone();
        own.Set(PdfName.Resources, resources);

        // Its annotations are no part of the form: what they alone use is not.
        return usage.Prune(own, PdfNull.Instance, page.Index.Value) ?? resources;
    }

    /// <summary>Gives the streams a page's <c>/Contents</c> names, in order: what is no stream there draws nothing.</summary>
    private List<(PdfObjectId? Id, PdfObject Value)> StreamsOf(PdfPage page)
    {
        var streams = new List<(PdfObjectId? Id, PdfObject Value)>();
        var contents = page.Dictionary.GetRaw(PdfName.Contents);

        switch (contents?.Resolve())
        {
            case PdfStream:
                streams.Add(((contents as PdfReference)?.Id, contents));
                break;
            case PdfArray pieces:
                foreach (var piece in pieces)
                {
                    copier.Check();
                    Weigh(ElementCost);

                    // Not held: a page's streams are loaded one at a time.
                    if (piece.Resolve() is PdfStream)
                    {
                        streams.Add(((piece as PdfReference)?.Id, piece));
                    }
                }

                break;
            default:
                break;
        }

        return streams;
    }

    /// <summary>Gives the data of a page's only stream: as it is encoded, unless it needs something around it.</summary>
    private PdfStreamData Alone((PdfObjectId? Id, PdfObject Value) single, PdfPageIndex page, PdfDictionary dictionary)
    {
        var stream = (PdfStream)single.Value.Resolve();
        var again = Read(single.Id, stream.Data.Length);
        ReadOnlyMemory<byte>? content = null;

        if (single.Id is not { } id || !_balances.TryGetValue(id, out var balance))
        {
            balance = Decode(stream, again, out var read, out _) ? PdfContentBalance.Of(read, new PdfDiagnostics()) : null;
            content = read;

            if (single.Id is { } known)
            {
                _balances.Add(known, balance);
            }
        }

        if (balance is { StandsAlone: false } open)
        {
            if (content is null)
            {
                _ = Decode(stream, again, out var read, out _);
                content = read;
            }

            return Wrapped(content.Value, open, page, dictionary);
        }

        if (balance is null)
        {
            Unverified(page);
        }

        foreach (var key in EncodingNames)
        {
            if (stream.Dictionary.GetRaw(key) is { } value)
            {
                dictionary.Set(key, value);
            }
        }

        return stream.Data;
    }

    /// <summary>Gives the data of a page's several streams, joined as one sequence (ISO 32000-1, 7.8.2), white space between them.</summary>
    private PdfStreamData Joined(List<(PdfObjectId? Id, PdfObject Value)> streams, PdfPageIndex page, PdfDictionary dictionary)
    {
        var joined = new ArrayBufferWriter<byte>();
        var whole = true;

        foreach (var (id, value) in streams)
        {
            copier.Check();
            var stream = (PdfStream)value.Resolve();
            whole &= Decode(stream, Read(id, stream.Data.Length), out var content, out var cut);

            if (cut is { } reached)
            {
                throw guard.Refusal(reached, Name(page, "has several content streams, one of which was cut."));
            }

            if (content.Length >= guard.Bound(PdfLimit.DecodedStream) - joined.WrittenCount)
            {
                throw guard.Refusal(PdfLimit.DecodedStream, Name(page, "has several content streams, which are too long joined."));
            }

            joined.Write(content.Span);
            joined.Write("\n"u8);
        }

        Report(PdfOperationCode.ContentsJoined, page, "had its content in several streams, joined into one.");

        if (!whole)
        {
            Unverified(page);
        }

        return Wrapped(joined.WrittenMemory, PdfContentBalance.Of(joined.WrittenMemory, new PdfDiagnostics()), page, dictionary);
    }

    /// <summary>Gives <paramref name="content"/> compressed, with what it lacks to stand alone around it.</summary>
    private PdfStreamData Wrapped(ReadOnlyMemory<byte> content, in PdfContentBalance balance, PdfPageIndex page, PdfDictionary dictionary)
    {
        if (balance is not { UnansweredRestores: 0, OpenSaves: 0 })
        {
            Report(PdfOperationCode.ContentBalanced, page, string.Create(
                CultureInfo.InvariantCulture,
                $"restores {balance.UnansweredRestores} graphics states it did not save, and leaves {balance.OpenSaves} saved: its content was balanced."));
        }

        if (balance is not { EndsInText: false, OpenMarkedContent: 0 })
        {
            Report(PdfOperationCode.ContentClosed, page, "has content that ends in a text object or in marked content: they were closed after it.");
        }

        using var compressed = new MemoryStream();

        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var around = new ArrayBufferWriter<byte>();
            balance.WriteOpening(around);
            deflate.Write(around.WrittenSpan);
            deflate.Write(content.Span);
            around.ResetWrittenCount();
            around.Write("\n"u8);
            balance.WriteClosing(around);
            deflate.Write(around.WrittenSpan);
        }

        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        return PdfStreamData.FromMemory(compressed.GetBuffer().AsMemory(0, (int)compressed.Length));
    }

    /// <summary>Decodes a stream, and says whether that is all it holds; what its filters leave encoded is given as nothing.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="again">Whether a page read before had it.</param>
    /// <param name="content">What it decodes to, as far as it does.</param>
    /// <param name="cut">The guard that cut it; null for none.</param>
    private bool Decode(PdfStream stream, bool again, out ReadOnlyMemory<byte> content, out PdfLimit? cut)
    {
        var diagnostics = new PdfDiagnostics();
        var decodings = stream.Data.LimitGuard.Decodings ?? new PdfLimitGuard.DecodingCount();
        var repeated = decodings.Repeated;
        content = PdfFilterPipeline.Decode(
            stream,
            diagnostics,
            stream.Data.LimitGuard.Apart(decodings),
            endHidden: false,
            reachedBefore: false,
            discard: false,
            out var leftEncoded,
            out var cutByGuard,
            out var undecoded,
            out _,
            out var produced);

        // What is met for the first time is weighed past what real content decodes to: a file of a few kilobytes may decode for hours.
        Weigh(Math.Max(0, produced + decodings.Repeated - repeated - (again ? 0 : UnweighedRatio * stream.Data.Length)));

        cut = leftEncoded ? PdfLimit.FilterChain
            : cutByGuard ? stream.Data.CutByGuard ? PdfLimit.StreamLength : PdfLimit.DecodedStream
            : null;

        if (leftEncoded || undecoded || stream.HasImageFilter())
        {
            content = default;
            return false;
        }

        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.FilterFailed)
            {
                return false;
            }
        }

        return cut is null;
    }

    /// <summary>Counts a stream, or an array of <paramref name="length"/> as streams are weighed, about to be read, and says whether it was read before.</summary>
    public bool Read(PdfObjectId? id, long length)
    {
        if (id is not { } known || _read.Add(known))
        {
            return false;
        }

        Weigh(StreamCost + length);
        return true;
    }

    /// <summary>Counts what is read or gone through again, or decodes to more than real content does.</summary>
    /// <exception cref="PdfLimitExceededException">The guard is reached.</exception>
    public void Weigh(long cost)
    {
        _weighed += cost;

        // The most the guard can be set to bounds nothing.
        if (guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue && _weighed >= bound)
        {
            throw guard.Refusal(PdfLimit.ContentCheck, "The pages name the same streams or arrays too many times for each page to be given its own, or their content decodes to too much for its length.");
        }
    }

    private void Unverified(PdfPageIndex page) =>
        Report(PdfOperationCode.ContentUnverified, page, "has content that does not decode whole: what it leaves open is not known.");

    private void Report(PdfOperationCode code, PdfPageIndex page, string what) => entries.Add(new(code, Name(page, what), page, Part: part));

    private static string Name(PdfPageIndex page, string what) =>
        string.Create(CultureInfo.InvariantCulture, $"The page at index {page.Value} {what}");
}
