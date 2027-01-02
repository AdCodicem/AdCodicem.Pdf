using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Documents;

/// <summary>A new document under way: a page's objects written as it finishes, the fonts, the page tree and the catalog last.</summary>
internal sealed class GeneratedDocument : DrawingHost, IPdfDocumentWriter, IPdfObjectSource, IPdfReferenceMap
{
    private readonly PdfGenerationOptions _options;
    private readonly HeldOutput _output;
    private readonly PdfWriter _writer;
    private readonly PageContentBuffer _content;
    private readonly GrowingPageTree _tree;

    /// <summary>The objects the content of a page or a form may name.</summary>
    private readonly HashSet<int> _given = new(SeededComparer.Instance);

    /// <summary>The forms that were drawn to be shown more than once, by the digest of what they are.</summary>
    private readonly Dictionary<string, PdfFormReference> _shared = new(StringComparer.Ordinal);

    private GeneratedPage? _page;
    private volatile State _state;

    /// <summary>Whether the caller disposed of the document, on another thread than an asynchronous call's end perhaps.</summary>
    private volatile bool _disposed;

    /// <summary>Whether what the document holds is let go of.</summary>
    private bool _released;

    /// <summary>Begins a document.</summary>
    /// <param name="output">Where it is written.</param>
    /// <param name="options">How.</param>
    /// <param name="programs">What opens the faces it draws with; null where it has the standard fonts alone.</param>
    public GeneratedDocument(Stream output, PdfGenerationOptions options, IFontProgramSource? programs = null)
        : base(options, programs)
    {
        _options = options;
        _output = new HeldOutput(output);
        _writer = new PdfWriter(_output, options.Version == PdfOutputVersion.Pdf20 ? "2.0" : "1.7", crossReferenceStream: options.Compress, objectStreams: options.Compress);
        _content = new PageContentBuffer(options.Compress);
        _tree = new GrowingPageTree(_writer, options.Compress);
    }

    private enum State
    {
        Open,

        /// <summary>The task of an asynchronous call gives the stream what is held.</summary>
        Giving,
        Failed,
        Finished,
    }

    /// <inheritdoc/>
    public IPdfPageWriter AddPage(PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        CompletePage();

        try
        {
            _output.Pass();
            WritePage();
            return Begin(size, PdfPageRotation.None);
        }
        catch
        {
            Fail();
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<IPdfPageWriter> AddPageAsync(PdfPageSize size, CancellationToken cancellationToken = default) =>
        await AddPageAsync(size, PdfPageRotation.None, cancellationToken).ConfigureAwait(false);

    /// <summary>Adds a page that is shown turned.</summary>
    /// <param name="size">Its size, before it is turned.</param>
    /// <param name="rotation">How it is turned.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The page, which is drawn on as if it were not turned.</returns>
    internal async ValueTask<GeneratedPage> AddPageAsync(PdfPageSize size, PdfPageRotation rotation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(size);
        cancellationToken.ThrowIfCancellationRequested();
        CompletePage();

        try
        {
            _output.Hold();
            WritePage();
            _state = State.Giving;
            await _output.GiveAsync(cancellationToken).ConfigureAwait(false);
            _state = State.Open;
            ThrowIfOver();
            return Begin(size, rotation);
        }
        catch
        {
            Fail();
            throw;
        }
    }

    /// <inheritdoc/>
    public PdfFormReference AddForm(PdfFormWriter form)
    {
        ArgumentNullException.ThrowIfNull(form);
        return AddForm(form, nameof(form), shared: false);
    }

    /// <inheritdoc/>
    public PdfFormReference AddForm(PdfRectangle box, Action<IPdfCanvas> draw) => AddForm(box, draw, shared: false);

    /// <summary>Adds a form as <see cref="AddForm(PdfRectangle, Action{IPdfCanvas})"/> does, unless one this method added is the same to the last byte, which it gives.</summary>
    /// <param name="box">The box of the form.</param>
    /// <param name="draw">What draws it.</param>
    /// <returns>The form.</returns>
    public PdfFormReference AddSharedForm(PdfRectangle box, Action<IPdfCanvas> draw) => AddForm(box, draw, shared: true);

    private PdfFormReference AddForm(PdfRectangle box, Action<IPdfCanvas> draw, bool shared)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ThrowIfOver();
        var form = new PdfFormWriter(box);
        var canvas = new GeneratedForm(this, form);

        try
        {
            draw(canvas);
        }
        finally
        {
            canvas.Close();
        }

        return AddForm(form, nameof(draw), shared);
    }

    /// <inheritdoc/>
    public PdfOperationReport Finish(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CompleteLastPage();

        try
        {
            _output.Pass();
            var report = WriteEnd(new OperationMonitor(progress, cancellationToken));
            Close(State.Finished);
            return report;
        }
        catch
        {
            Fail();
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<PdfOperationReport> FinishAsync(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CompleteLastPage();

        try
        {
            _output.Hold();
            var report = WriteEnd(new OperationMonitor(progress, cancellationToken));
            _state = State.Giving;
            await _output.GiveAsync(cancellationToken).ConfigureAwait(false);
            Close(State.Finished);
            return report;
        }
        catch
        {
            Fail();
            throw;
        }
    }

    /// <inheritdoc/>
    /// <remarks>What is written is not kept: a reference of a document under way names an object, and reads as null.</remarks>
    public PdfObject GetObject(PdfObjectId id) => PdfNull.Instance;

    /// <inheritdoc/>
    public bool TryMap(PdfReference reference, out PdfObjectId mapped)
    {
        mapped = reference.Id;
        return ReferenceEquals(reference.Source, this) && _given.Contains(reference.Id.Number)
            ? true
            : throw new ArgumentException($"The content draws the object {reference.Id}, which this document did not give.");
    }

    /// <inheritdoc/>
    public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
    {
        mapped = id;
        return true;
    }

    /// <inheritdoc/>
    public PdfObjectId MapNothing(PdfObjectId id) => id;

    /// <inheritdoc/>
    public PdfObjectId MapStream(PdfStream stream) =>
        throw new ArgumentException("The content draws with a dictionary that holds a stream, which a file has only as an object of its own.");

    /// <summary>Finishes a form and writes it.</summary>
    /// <param name="form">The form.</param>
    /// <param name="parameter">What the caller calls what drew it.</param>
    /// <param name="shared">Whether one that is the same is given where there is one.</param>
    private PdfFormReference AddForm(PdfFormWriter form, string parameter, bool shared)
    {
        // What draws a form may have finished the document.
        ThrowIfOver();
        var stream = form.FinishAs(_options.Compress);
        var dictionary = CheckReferences(stream.Dictionary, parameter);
        var data = stream.Data.GetBytes();
        var digest = shared ? DigestOf(dictionary, data.Span) : null;

        if (digest is not null && _shared.TryGetValue(digest, out var same))
        {
            return same;
        }

        var id = _writer.Reserve();

        try
        {
            _writer.BeginStream(id, stream.Dictionary, data.Length, this).Write(data.Span);
            _writer.EndStream();
        }
        catch
        {
            Fail();
            throw;
        }

        var reference = new PdfFormReference(Give(id));

        if (digest is not null)
        {
            _shared.Add(digest, reference);
        }

        return reference;
    }

    private static string DigestOf(ReadOnlySpan<byte> dictionary, ReadOnlySpan<byte> data)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(dictionary);
        hash.AppendData(data);
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        hash.GetHashAndReset(digest);

        // Its bits in half the room that letters take.
        return MemoryMarshal.Cast<byte, char>(digest).ToString();
    }

    /// <inheritdoc/>
    protected override PdfReference Give() => Give(_writer.Reserve());

    private PdfReference Give(PdfObjectId id)
    {
        _given.Add(id.Number);
        return new PdfReference(id, this);
    }

    private GeneratedPage Begin(PdfPageSize size, PdfPageRotation rotation) => _page = new GeneratedPage(this, _content, size, rotation);

    /// <summary>Finishes the content of the page under way, which stays the document's where something is left open in it.</summary>
    private void CompletePage()
    {
        ThrowIfOver();

        if (_page is not { } page)
        {
            return;
        }

        page.Complete();

        try
        {
            CheckReferences(page.Resources);
        }
        catch
        {
            Fail();
            throw;
        }
    }

    private void CompleteLastPage()
    {
        ThrowIfOver();

        if (_page is null)
        {
            throw new InvalidOperationException("The document has no page: AddPage adds one.");
        }

        CompletePage();
    }

    /// <summary>Refuses content that names what is not this document's, before a byte of what names it is written; no parameter is named where a page's content does.</summary>
    /// <returns>The dictionary as it is written, but the length of its stream.</returns>
    private ReadOnlySpan<byte> CheckReferences(PdfDictionary dictionary, string? parameter = null)
    {
        var written = new ArrayBufferWriter<byte>();

        try
        {
            new PdfObjectSerializer(PdfObjectParser.DefaultMaxDepth).Write(dictionary, written, this);
        }
        catch (ArgumentException refusal) when (refusal.ParamName is null)
        {
            throw new ArgumentException(refusal.Message, parameter, refusal);
        }

        return written.WrittenSpan;
    }

    private void WritePage()
    {
        if (_page is not { } page)
        {
            return;
        }

        _page = null;
        var content = _writer.Reserve();
        var stream = new PdfDictionary(2);

        if (_options.Compress)
        {
            stream.Set(PdfName.Filter, PdfName.FlateDecode);
        }

        _writer.WriteStream(content, stream, _content.Finish());
        _content.Clear();

        var id = _writer.Reserve();
        var box = new PdfArray(4);
        box.Add(PdfInteger.Create(0));
        box.Add(PdfInteger.Create(0));
        box.Add(new PdfReal(page.Size.Width));
        box.Add(new PdfReal(page.Size.Height));
        var dictionary = new PdfDictionary(6);
        dictionary.Set(PdfName.Type, PdfName.Page);
        dictionary.Set(PdfName.Parent, Own(_tree.Add(id)));
        dictionary.Set(PdfName.Get("MediaBox"), box);

        if (page.Rotation != PdfPageRotation.None)
        {
            dictionary.Set(PdfName.Rotate, PdfInteger.Create(page.Rotation.Value));
        }

        dictionary.Set(PdfName.Contents, Own(content));
        dictionary.Set(PdfName.Resources, page.Resources);
        _writer.WriteObject(id, dictionary, BalancedPageTree.OwnNumbers.Instance, _options.Compress);
    }

    private PdfOperationReport WriteEnd(OperationMonitor monitor)
    {
        WritePage();
        monitor.Start(PdfProgressStage.Writing, _tree.Count);
        WriteFonts(_writer, _options.Compress);

        var (info, packet) = _options.Information is { } information
            ? MetadataPlanner.New(information, _options.Version == PdfOutputVersion.Pdf20)
            : default;
        var catalog = new PdfDictionary(5);
        catalog.Set(PdfName.Type, PdfName.Catalog);
        catalog.Set(PdfName.Pages, Own(_tree.Finish()));

        if (_options.Language is { } language)
        {
            catalog.Set(PdfName.Lang, PdfString.FromText(language.Value));
        }

        var preferences = new PdfDictionary(1);
        ViewerPreferencesEntries.Apply(preferences, _options.ViewerPreferences);

        if (preferences.Count > 0)
        {
            catalog.Set(ViewerPreferencesEntries.Key, preferences);
        }

        if (packet is not null)
        {
            var metadata = _writer.Reserve();
            _writer.WriteStream(metadata, packet.Dictionary, packet.Data.GetBytes().Span);
            catalog.Set(PdfName.Metadata, Own(metadata));
        }

        var trailer = new PdfDictionary(2);
        trailer.Set(PdfName.Root, Own(Write(catalog)));

        if (info is not null)
        {
            trailer.Set(PdfName.Info, Own(Write(info)));
        }

        monitor.Check();
        var id = _options.DocumentId;
        _writer.Finish(trailer, id is null ? default : id.Permanent.Span, id is null ? default : id.Changing.Span);
        monitor.End(_tree.Count);
        return new PdfOperationReport([], Reports, SuppressedReports);
    }

    private PdfObjectId Write(PdfDictionary dictionary)
    {
        var id = _writer.Reserve();
        _writer.WriteObject(id, dictionary, BalancedPageTree.OwnNumbers.Instance, _options.Compress);
        return id;
    }

    private static PdfReference Own(PdfObjectId id) => PdfObjectCopier.Own(id);

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;

        // The task of an asynchronous call still under way has its own hold on what it gives the stream.
        Close(State.Failed);
    }

    /// <summary>Has the document refuse every later call: something of it was left half written.</summary>
    public override void Fail() => Close(State.Failed);

    private void Close(State state)
    {
        _state = state;

        // Once: the end of an asynchronous call may come as the caller disposes of the document, on another thread.
        if (Interlocked.Exchange(ref _released, true))
        {
            return;
        }

        _page?.Close();
        _page = null;
        _writer.Dispose();
        _output.Release();
        _content.Dispose();

        // A caller may keep a document long after its end: its fonts are not kept with it, nor its last text.
        ReleaseFonts();
    }

    /// <summary>Refuses a call the document takes no more.</summary>
    /// <exception cref="ObjectDisposedException">The document is disposed of.</exception>
    /// <exception cref="InvalidOperationException">The document is finished or failed, or an asynchronous call is under way.</exception>
    public override void ThrowIfOver()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(IPdfDocumentWriter));

        if (_state != State.Open)
        {
            throw new InvalidOperationException(_state switch
            {
                State.Finished => "The document is finished.",
                State.Giving => "An asynchronous call is under way: await its task before the next.",
                _ => "The document failed earlier: what the stream was given is no document.",
            });
        }
    }
}
