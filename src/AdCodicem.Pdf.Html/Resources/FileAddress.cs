namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A <c>file:</c> address of this machine: a case of <see cref="ResourceAddress"/>.</summary>
/// <param name="Drive">The drive of Windows it is on, <c>C:/</c>; empty where it names none.</param>
/// <param name="Path">Its path from there, as it was written but for its separators and its steps: <c>srv/templates/logo.svg</c>.</param>
internal sealed record FileAddress(string Drive, string Path) : ResourceAddress($"file:///{Drive}{Path}")
{
    /// <summary>Gets the names of its path, decoded, none of which steps out of the folder it is in where <see cref="AddressResolver.Resolve"/> gave it.</summary>
    public IReadOnlyList<string> Names => AddressPath.NamesOf(Path);
}
