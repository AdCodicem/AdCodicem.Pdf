namespace AdCodicem.Pdf.Documents;

/// <summary>A member of a portfolio: a file the document embeds, with its place in the folders and what it gives for the fields.</summary>
public sealed class PdfPortfolioMember
{
    internal PdfPortfolioMember(PdfAttachment attachment, string name, PdfPortfolioFolder? folder, IReadOnlyDictionary<string, PdfPortfolioValue> values) =>
        (Attachment, Name, Folder, Values) = (attachment, name, folder, values);

    /// <summary>Gets the file: what the document says of it, and its bytes.</summary>
    public PdfAttachment Attachment { get; }

    /// <summary>
    /// Gets the file's name, without the <c>&lt;id&gt;</c> a file in a folder can carry before it, which names the folder.
    /// </summary>
    internal string Name { get; }

    /// <summary>Gets the folder that holds the member; null for one in no folder.</summary>
    public PdfPortfolioFolder? Folder { get; }

    /// <summary>
    /// Gets what the member gives for the fields of the schema, by the field's key (<see cref="PdfPortfolioField.Key"/>), what
    /// its file says of itself included; a field it gives nothing for has no entry.
    /// </summary>
    public IReadOnlyDictionary<string, PdfPortfolioValue> Values { get; }

    /// <summary>Gets a value indicating whether the member's key names a folder the portfolio does not have.</summary>
    internal bool FolderMissing { get; init; }

    /// <summary>Gets the member's key in the name tree, without its folder's <c>&lt;id&gt;</c>.</summary>
    internal string Key { get; init; } = string.Empty;

    /// <summary>Gives the member's name: its file's, or its key's where the file has none, without the folder's number a key begins with.</summary>
    public override string ToString() => Name;
}
