using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfUnpacker.Analyze"/> makes, with what it holds open: the nested portfolios and the scratch storage.</summary>
internal sealed class PdfUnpackPlan : IPdfUnpackPlan
{
    private readonly PdfUnpackedMember[] _members;
    private readonly int _pageCount;
    private readonly PdfDocument[] _nested;
    private readonly ScratchSpace _scratch;
    private readonly (int Count, int Suppressed) _from;
    private readonly int _changeVersion;
    private bool _disposed;

    /// <summary>Initializes the plan of <paramref name="document"/>, whose diagnostics stood at <paramref name="from"/> before its analysis.</summary>
    public PdfUnpackPlan(
        PdfDocument document,
        (int Count, int Suppressed) from,
        PdfUnpackedMember[] members,
        PdfAssembler assembler,
        PdfAssemblyPlan assembly,
        UnpackSettings settings,
        List<PdfOperationEntry> entries,
        List<PdfDocument> nested,
        ScratchSpace scratch)
    {
        (Document, _from, _changeVersion) = (document, from, document.ChangeVersion);
        (_members, _pageCount) = (members, assembly.PageCount);
        (Assembler, Assembly, Settings, Entries) = (assembler, assembly, settings, entries);
        (_nested, _scratch) = ([.. nested], scratch);
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfUnpackedMember> Members => Array.AsReadOnly(_members);

    /// <inheritdoc/>
    public int PageCount => _pageCount;

    /// <summary>Gets the portfolio's document, the caller's.</summary>
    public PdfDocument Document { get; }

    /// <summary>Gets the assembler that analyzed the volume's parts, whose policies the write is under.</summary>
    public PdfAssembler Assembler { get; }

    /// <summary>Gets the plan of the volume's parts.</summary>
    public PdfAssemblyPlan Assembly { get; }

    /// <summary>Gets what the volume asks beside the assembler's options.</summary>
    public UnpackSettings Settings { get; }

    /// <summary>Gets what the analysis reports.</summary>
    public IReadOnlyList<PdfOperationEntry> Entries { get; }

    /// <summary>Refuses a write of a plan disposed, or whose document was edited since the analysis.</summary>
    /// <exception cref="ObjectDisposedException">The plan, or its document, was disposed.</exception>
    /// <exception cref="ArgumentException">The document was edited.</exception>
    public void ThrowIfStale(string parameter)
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(IPdfUnpackPlan));
        Document.ThrowIfDisposed();

        if (Document.ChangeVersion != _changeVersion)
        {
            throw new ArgumentException("The portfolio's document was edited since it was analyzed. Analyze it again.", parameter);
        }
    }

    /// <summary>
    /// Gives the report of the volume: the analysis's entries before <paramref name="written"/>'s, and the diagnostics of each
    /// portfolio before those of the parts, but those the parts give, a portfolio's own pages being one.
    /// </summary>
    public PdfOperationReport Report(PdfOperationReport written)
    {
        var diagnostics = new List<PdfOperationDiagnostic>();
        var suppressed = written.SuppressedCount;
        Add(Document, _from);

        foreach (var nested in _nested)
        {
            Add(nested, (0, 0));
        }

        return new PdfOperationReport([.. Entries, .. written.Entries], [.. diagnostics, .. written.Diagnostics], suppressed);

        void Add(PdfDocument document, (int Count, int Suppressed) from)
        {
            var raised = document.Diagnostics;
            var (end, endSuppressed) = (raised.Count, raised.SuppressedCount);

            // The first of its parts gives what was raised from there on, a portfolio several members name having several.
            for (var p = 0; p < Assembly.Parts.Count; p++)
            {
                if (Assembly.Parts[p].Part.Source is IPdfDocument given && ReferenceEquals(given, document))
                {
                    (end, endSuppressed) = (Assembly.Read[p].From, Assembly.Read[p].Suppressed);
                    break;
                }
            }

            for (var i = from.Count; i < end; i++)
            {
                diagnostics.Add(new PdfOperationDiagnostic(raised[i]));
            }

            suppressed += endSuppressed - from.Suppressed;
        }
    }

    /// <summary>Closes the nested portfolios, the innermost first, then the scratch storage, which some are read from.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Close(_nested, _scratch);
        }
    }

    /// <summary>Closes <paramref name="nested"/>, the last opened first, then <paramref name="scratch"/>.</summary>
    internal static void Close(IReadOnlyList<PdfDocument> nested, ScratchSpace scratch)
    {
        for (var i = nested.Count - 1; i >= 0; i--)
        {
            nested[i].Dispose();
        }

        scratch.Dispose();
    }
}
