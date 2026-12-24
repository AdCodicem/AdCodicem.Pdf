namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The outline last read, and the state of the change set and of the index it was read in; null until asked for.</summary>
    private (PdfOutline Outline, long State, bool Rebuilt)? _outline;

    /// <summary>Gets what stands for the document in the outline items read from it, which do not hold it.</summary>
    internal object Identity { get; } = new();

    /// <inheritdoc/>
    public PdfOutline Outline
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();

            if (_outline is { } kept && kept.State == ChangeState && kept.Rebuilt == _reader.IndexRebuilt)
            {
                return kept.Outline;
            }

            // Read within a walk of the library, a cut its guard makes is that walk's: the outline serves it, and is not kept.
            var (cuts, within, rebuilt) = (_reader.WalkCuts, _reader.WalkDepth > 0, _reader.IndexRebuilt);
            _reader.BeginWalk("reading of the outline");

            try
            {
                var outline = OutlineReader.Read(this);

                if (!within || _reader.WalkCuts == cuts)
                {
                    _outline = (outline, ChangeState, rebuilt);
                }

                return outline;
            }
            finally
            {
                _reader.EndWalk();
            }
        }
    }

    /// <inheritdoc/>
    public void SetOutline(PdfOutline outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        _ = StartEdit();

        if (outline.Fault(Pages.Count) is { } fault)
        {
            throw new ArgumentException(fault, nameof(outline));
        }

        OutlineEditor.Write(this, outline);
    }
}
