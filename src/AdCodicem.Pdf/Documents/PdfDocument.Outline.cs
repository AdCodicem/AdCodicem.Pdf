namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The outline last read, and the state of the change set it was read in; null until asked for.</summary>
    private (PdfOutline Outline, long State)? _outline;

    /// <summary>Gets what stands for the document in the outline items read from it, which do not hold it.</summary>
    internal object Identity { get; } = new();

    /// <inheritdoc/>
    public PdfOutline Outline
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();

            if (_outline is { } kept && kept.State == ChangeState)
            {
                return kept.Outline;
            }

            // Read within a walk of the library, a cut its guard makes is that walk's: the outline serves it, and is not kept.
            var (cuts, within) = (_reader.WalkCuts, _reader.WalkDepth > 0);
            _reader.BeginWalk("reading of the outline");

            try
            {
                var outline = OutlineReader.Read(this);

                if (!within || _reader.WalkCuts == cuts)
                {
                    _outline = (outline, ChangeState);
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
