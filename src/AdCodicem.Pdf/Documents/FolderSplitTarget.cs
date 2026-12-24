namespace AdCodicem.Pdf.Documents;

/// <summary>Writes each part under a temporary name in a folder, moved to the part's own once whole.</summary>
internal sealed class FolderSplitTarget : SplitTarget
{
    private readonly string _folder;
    private readonly bool _overwrite;
    private string _temporary = string.Empty;

    public FolderSplitTarget(PdfFolderSplitOutput output, PdfSplitPlan plan)
    {
        _folder = Path.GetFullPath(output.Path);
        _overwrite = output.Overwrite;

        foreach (var part in plan.Parts)
        {
            Free(Path.Combine(_folder, part.FileName), _overwrite, plan.Document, nameof(output));
        }

        _ = Directory.CreateDirectory(_folder);
    }

    /// <inheritdoc/>
    public override ValueTask<Stream> OpenAsync(PdfSplitPart part, bool async, CancellationToken cancellationToken)
    {
        _temporary = Temporary(_folder);
        return new ValueTask<Stream>(Create(_temporary, async));
    }

    /// <inheritdoc/>
    public override async ValueTask CompleteAsync(PdfSplitPart part, Stream stream, bool async)
    {
        try
        {
            await Close(stream, async).ConfigureAwait(false);
            File.Move(_temporary, Path.Combine(_folder, part.FileName), _overwrite);
        }
        catch
        {
            Delete(_temporary);
            throw;
        }
    }

    /// <inheritdoc/>
    public override async ValueTask AbandonAsync(Stream stream, bool async)
    {
        try
        {
            await Close(stream, async).ConfigureAwait(false);
        }
        finally
        {
            Delete(_temporary);
        }
    }
}
