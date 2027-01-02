namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Where a document starts in what it is written to, which is cut there for it to be written again.</summary>
internal sealed class OutputPlace
{
    private readonly Stream _output;

    /// <summary>Null where the output cannot be sought in, or has something after: that is not the document's to cut.</summary>
    private readonly long? _start;

    /// <summary>Null until it is asked: an output that is written once is not touched.</summary>
    private bool? _canStartAgain;

    /// <summary>Notes where a document starts.</summary>
    /// <param name="output">What it is about to be written to.</param>
    public OutputPlace(Stream output)
    {
        _output = output;
        _start = StartOf(output);
    }

    /// <summary>Gets whether what is written can be cut: some outputs say so only when they are.</summary>
    public bool CanStartAgain => _canStartAgain ??= _start is not null && Try(() => _output.SetLength(_output.Length));

    /// <summary>Takes back what was written since.</summary>
    public void StartAgain()
    {
        _output.SetLength(_start!.Value);
        _output.Position = _start.Value;
    }

    private static long? StartOf(Stream output)
    {
        var start = -1L;

        return output.CanSeek && Try(() => start = output.Position == output.Length ? output.Position : -1) && start >= 0 ? start : null;
    }

    private static bool Try(Action act)
    {
        try
        {
            act();

            return true;
        }
        catch (Exception exception) when (exception is NotSupportedException or IOException)
        {
            return false;
        }
    }
}
