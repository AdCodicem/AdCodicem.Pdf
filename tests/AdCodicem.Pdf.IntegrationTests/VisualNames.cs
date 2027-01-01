namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The documents an environment variable of <see cref="VisualReferee"/> names: their names parted by commas, or <c>all</c>; none where it is not set.</summary>
/// <param name="Variable">What the variable holds.</param>
internal sealed record VisualNames(string? Variable)
{
    private readonly string[] _names = (Variable ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Says whether <paramref name="name"/> is one of them.</summary>
    public bool Include(string name) => _names.Contains("all") || _names.Contains(name);
}
