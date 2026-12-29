using System.Buffers;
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
internal sealed class GeneratedDocument : IPdfDocumentWriter, IPdfObjectSource, IPdfReferenceMap
{
    private readonly PdfGenerationOptions _options;
    private readonly HeldOutput _output;
    private readonly PdfWriter _writer;
    private readonly PageContentBuffer _content;
    private readonly GrowingPageTree _tree;
    private readonly Dictionary<PdfStandardFont, StandardFontResource> _fonts = [];
    private readonly List<EmbeddedFace> _faces = [];
    private StandardText _standardText = new();
    private FaceText _faceText = new();
    private readonly bool[] _unshaped = new bool[UnicodeScript.Count];
    private readonly IFontProgramSource? _programs;
    private readonly PdfDiagnostics _diagnostics = new();

    /// <summary>The objects the content of a page or a form may name.</summary>
    private readonly HashSet<int> _given = new(SeededComparer.Instance);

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
    {
        _options = options;
        _programs = programs;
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

    /// <summary>Gets how its runs of glyphs are drawn.</summary>
    public GlyphRunText Glyphs { get; private set; } = new();

    /// <summary>Gets a value indicating whether a character no font has is refused rather than drawn as a box.</summary>
    public bool RefusesMissingCharacters => _options.MissingCharacters == PdfMissingCharacterPolicy.Refuse;

    /// <inheritdoc/>
    public IPdfPageWriter AddPage(PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        CompletePage();

        try
        {
            _output.Pass();
            WritePage();
            return Begin(size);
        }
        catch
        {
            Fail();
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<IPdfPageWriter> AddPageAsync(PdfPageSize size, CancellationToken cancellationToken = default)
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
            return Begin(size);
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
        return AddForm(form, nameof(form));
    }

    /// <inheritdoc/>
    public PdfFormReference AddForm(PdfRectangle box, Action<IPdfCanvas> draw)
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

        return AddForm(form, nameof(draw));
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

    /// <summary>Starts to lay a text; one is laid at a time, since it is drawn in the call that lays it.</summary>
    /// <exception cref="InvalidOperationException">The style asks for a family, and no font is registered.</exception>
    public SimpleText TextOf(ReadOnlyMemory<char> text, PdfTextStyle style)
    {
        return style.Font switch
        {
            PdfStandardTextFont font => InStandardFont(font.Font),
            PdfFamilyTextFont font => InFaces(font),
        };

        StandardText InStandardFont(PdfStandardFont font)
        {
            _standardText.Begin(text, FontOf(font), _programs as PdfFontRegistry, style);
            return _standardText;
        }

        FaceText InFaces(PdfFamilyTextFont font)
        {
            _faceText.Begin(text, Fonts, font, style, drawsBoxes: _options.Target is not ConformanceTarget.None and not ConformanceTarget.PdfA1b);
            return _faceText;
        }
    }

    /// <summary>
    /// Has the document fail where the file of a face it draws with can no longer be read to its end. A font refused for another reason, or
    /// before the document draws with it, leaves the document as it was.
    /// </summary>
    public void FailWhereAFontIsLost()
    {
        if (_faces.Exists(static face => face.IsLost))
        {
            Fail();
        }
    }

    /// <summary>Records that a text of <paramref name="script"/> was drawn as it is written, without what shapes it.</summary>
    public void ReportUnshaped(int script) => _unshaped[script] = true;

    private PdfFontRegistry Fonts => _programs as PdfFontRegistry
        ?? throw new InvalidOperationException("The document was given no fonts to draw a family with.");

    private StandardFontResource FontOf(PdfStandardFont standard)
    {
        if (!_fonts.TryGetValue(standard, out var resource))
        {
            _fonts.Add(standard, resource = new StandardFontResource(StandardFontMetrics.Find(standard.Value)!));
        }

        return resource;
    }

    /// <summary>Gives <paramref name="face"/> as the document draws with it, its fonts written when the document finishes.</summary>
    /// <exception cref="ArgumentException">The face is not one of the registry's.</exception>
    /// <exception cref="PdfFontFormatException">The face has no outline the library reads.</exception>
    public EmbeddedFace FaceOf(PdfFontFace face)
    {
        ThrowIfOver();

        // A document draws with few faces, and each is one object of the registry's.
        foreach (var known in _faces)
        {
            if (ReferenceEquals(known.Face, face))
            {
                return known;
            }
        }

        if (_programs is null)
        {
            throw new ArgumentException("The face is not one of the fonts the document was given.", nameof(face));
        }

        var opened = _programs.Open(face);

        try
        {
            var embedded = new EmbeddedFace(face, opened);
            _faces.Add(embedded);
            return embedded;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Gives what names <paramref name="font"/> in a page's content, its number reserved the first time it is drawn with.</summary>
    public PdfFontReference ReferenceTo(PdfFontResource font) => font.Reference ??= new PdfFontReference(Give(_writer.Reserve()));

    /// <summary>Gives what names <paramref name="font"/> in a page's content, its number reserved the first time it is drawn with.</summary>
    public PdfFontReference ReferenceTo(StandardFontResource font) => font.Reference ??= new PdfFontReference(Give(_writer.Reserve()));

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
    private PdfFormReference AddForm(PdfFormWriter form, string parameter)
    {
        // What draws a form may have finished the document.
        ThrowIfOver();
        var stream = form.FinishAs(_options.Compress);
        CheckReferences(stream.Dictionary, parameter);
        var id = _writer.Reserve();

        try
        {
            var data = stream.Data.GetBytes();
            _writer.BeginStream(id, stream.Dictionary, data.Length, this).Write(data.Span);
            _writer.EndStream();
        }
        catch
        {
            Fail();
            throw;
        }

        return new PdfFormReference(Give(id));
    }

    private PdfReference Give(PdfObjectId id)
    {
        _given.Add(id.Number);
        return new PdfReference(id, this);
    }

    private GeneratedPage Begin(PdfPageSize size) => _page = new GeneratedPage(this, _content, size);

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
            CheckReferences(page.Resources, null);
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

    /// <summary>Refuses content that names what is not this document's, before a byte of what names it is written.</summary>
    private void CheckReferences(PdfDictionary dictionary, string? parameter)
    {
        try
        {
            new PdfObjectSerializer(PdfObjectParser.DefaultMaxDepth).Write(dictionary, new ArrayBufferWriter<byte>(), this);
        }
        catch (ArgumentException refusal) when (refusal.ParamName is null)
        {
            throw new ArgumentException(refusal.Message, parameter, refusal);
        }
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
        var dictionary = new PdfDictionary(5);
        dictionary.Set(PdfName.Type, PdfName.Page);
        dictionary.Set(PdfName.Parent, Own(_tree.Add(id)));
        dictionary.Set(PdfName.Get("MediaBox"), box);
        dictionary.Set(PdfName.Contents, Own(content));
        dictionary.Set(PdfName.Resources, page.Resources);
        _writer.WriteObject(id, dictionary, BalancedPageTree.OwnNumbers.Instance, _options.Compress);
    }

    private PdfOperationReport WriteEnd(OperationMonitor monitor)
    {
        WritePage();
        monitor.Start(PdfProgressStage.Writing, _tree.Count);

        foreach (var font in _fonts.Values)
        {
            if (font.Reference is { } reference)
            {
                font.Write(_writer, reference.Reference.Id, _options.Compress);
                font.Report(_diagnostics, _options);
            }
        }

        foreach (var face in _faces)
        {
            WriteFace(face);
        }

        for (var script = 0; script < _unshaped.Length; script++)
        {
            if (_unshaped[script])
            {
                _diagnostics.Warn(
                    PdfDiagnosticCode.TextShapingRequired,
                    $"The document has text of the script {UnicodeScript.CodeOf(script)}, drawn a glyph a character in the order it is written, which does not write it right: DrawGlyphs draws glyphs already shaped.");
            }
        }

        var (info, packet) = _options.Information is { } information
            ? MetadataPlanner.New(information, _options.Version == PdfOutputVersion.Pdf20)
            : default;
        var catalog = new PdfDictionary(4);
        catalog.Set(PdfName.Type, PdfName.Catalog);
        catalog.Set(PdfName.Pages, Own(_tree.Finish()));

        if (_options.Language is { } language)
        {
            catalog.Set(PdfName.Lang, PdfString.FromText(language.Value));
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
        return new PdfOperationReport([], _diagnostics.Select(static diagnostic => new PdfOperationDiagnostic(diagnostic)), _diagnostics.SuppressedCount);
    }

    private void WriteFace(EmbeddedFace face)
    {
        if (face.Font.Reference is { } reference)
        {
            face.Font.Write(_writer, reference.Reference.Id, _options.Compress, listsGlyphs: _options.Target == ConformanceTarget.PdfA1b);
        }

        var name = NameOf(face.Face);

        if (face.Font.Reference is not null && FontLoader.ForbidsEmbedding(face.Face))
        {
            Inform(
                PdfDiagnosticCode.FontProgramEmbeddingRestricted,
                $"The license of the font {name}, as the font states it, forbids embedding it; it is embedded, as the options of its registry ask.");
        }

        foreach (var report in face.Reports)
        {
            report.ReportOf(name, _diagnostics);
        }

        if (face.Missing.Count > 0)
        {
            _diagnostics.Warn(
                PdfDiagnosticCode.TextCodePointNotCovered,
                $"The font {name} has no glyph for {face.Missing}: a box, or the glyph the font has for one, is drawn in place of each.");
        }

        if (face.Fallback.Count > 0)
        {
            Inform(PdfDiagnosticCode.TextFallbackUsed, $"The font {name} draws {face.Fallback}, which no font the style asks for has.");
        }

        if (face.IsThickened)
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} is drawn bolder than it is, for a style that asks for a bold it is not.");
        }

        if (face.IsLeaned)
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} is drawn slanted, for a style that asks for an italic or an oblique it is not.");
        }

        void Inform(PdfDiagnosticCode code, string message) => _diagnostics.Add(PdfDiagnosticSeverity.Information, code, message);
    }

    /// <summary>Gives the name a report has for a face, its start where a font makes it long.</summary>
    private static string NameOf(PdfFontFace face)
    {
        const int Most = 120;
        var name = face.PostScriptName ?? face.Family?.ToString() ?? "without a name";
        return name.Length > Most ? name[..Most] : name;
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
    public void Fail() => Close(State.Failed);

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

        foreach (var face in _faces)
        {
            face.Dispose();
        }

        // A caller may keep a document long after its end: its fonts are not kept with it, nor its last text.
        _faces.Clear();
        (_standardText, _faceText, Glyphs) = (new StandardText(), new FaceText(), new GlyphRunText());
    }

    /// <summary>Refuses a call the document takes no more.</summary>
    /// <exception cref="ObjectDisposedException">The document is disposed of.</exception>
    /// <exception cref="InvalidOperationException">The document is finished or failed, or an asynchronous call is under way.</exception>
    public void ThrowIfOver()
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
