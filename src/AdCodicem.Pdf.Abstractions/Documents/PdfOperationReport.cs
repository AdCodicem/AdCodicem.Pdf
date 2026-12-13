namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an operation on existing documents changed beyond what was asked of it: each reference it dropped, each name it
/// renamed, each structure it could not carry, as entries with stable codes (<see cref="PdfOperationCodes"/>). The one
/// report every such operation returns (ADR 63): a save of page edits (<see cref="PdfSaveResult.Report"/>), and later an
/// assembly.
/// </summary>
/// <remarks>Immutable; the entries keep the order the operation met them in, which is the same for the same inputs.</remarks>
public sealed class PdfOperationReport
{
    /// <summary>A report with no entry.</summary>
    public static readonly PdfOperationReport Empty = new([]);

    private readonly PdfOperationEntry[] _entries;

    /// <summary>
    /// Initializes a report of <paramref name="entries"/>, copied in their order: what an operation returns, and what a
    /// caller's test builds for the substitute of a service to return.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null, or holds a null entry.</exception>
    public PdfOperationReport(IEnumerable<PdfOperationEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = [.. entries];

        foreach (var entry in _entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
        }
    }

    /// <summary>Gets the entries, in the order the operation met them.</summary>
    public IReadOnlyList<PdfOperationEntry> Entries => _entries;

    /// <summary>Gets a value indicating whether the report holds no entry: the operation did only what was asked.</summary>
    public bool IsEmpty => _entries.Length == 0;

    /// <summary>Counts the entries of code <paramref name="code"/>.</summary>
    /// <param name="code">A code of <see cref="PdfOperationCodes"/>.</param>
    /// <returns>How many entries carry it.</returns>
    public int Count(string code)
    {
        var count = 0;

        foreach (var entry in _entries)
        {
            if (string.Equals(entry.Code, code, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Determines whether an entry carries code <paramref name="code"/>.</summary>
    /// <param name="code">A code of <see cref="PdfOperationCodes"/>.</param>
    /// <returns>Whether one does.</returns>
    public bool Contains(string code) => Count(code) > 0;
}
