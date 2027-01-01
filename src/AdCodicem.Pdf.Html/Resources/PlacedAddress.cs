namespace AdCodicem.Pdf.Html.Resources;

/// <summary>An address relative to the places allowed, looked for in each: a case of <see cref="ResourceAddress"/>.</summary>
/// <param name="Path">Its path, as it was written but for its separators and its steps: <c>images/logo.svg</c>. It ends with a separator where it names a folder.</param>
/// <param name="Query">Its query, from its question mark; empty where it has none.</param>
internal sealed record PlacedAddress(string Path, string Query) : ResourceAddress(Path + Query)
{
    /// <summary>Gets the names of its path, decoded, none of which steps out of the folder it is in where <see cref="AddressResolver.Resolve"/> gave it.</summary>
    public IReadOnlyList<string> Names => AddressPath.NamesOf(Path);
}
