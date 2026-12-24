using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A field or a widget of a form's field tree (<see cref="FormFieldTree"/>): what the walk read of it, and what a merge of
/// forms decides for it (<see cref="AcroFormMerge"/>).
/// </summary>
/// <param name="id">The object, as its document numbers it.</param>
/// <param name="parent">The node it is a kid of, by its index in the tree; -1 for one <c>/Fields</c> names.</param>
internal sealed class FormField(PdfObjectId id, int parent)
{
    /// <summary>Gets the object, as its document numbers it.</summary>
    public PdfObjectId Id { get; } = id;

    /// <summary>Gets the node it is a kid of, by its index in the tree; -1 for one <c>/Fields</c> names.</summary>
    public int Parent { get; } = parent;

    /// <summary>Gets or sets the nodes the walk entered from its <c>/Kids</c>, by index; null where it entered none.</summary>
    public List<int>? Kids { get; set; }

    /// <summary>Gets the partial name, its <c>/T</c>, as read; null where it has none.</summary>
    public PdfString? Partial { get; init; }

    /// <summary>
    /// Gets the partial name's text, decoded once for each string the file writes: fields that share one indirect <c>/T</c>
    /// share one text. Null where it has none.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the object that holds its <c>/T</c> — the last of a chain of references —, where it is an indirect one, which other
    /// fields may share; default otherwise.
    /// </summary>
    public PdfObjectId NameId { get; init; }

    /// <summary>Gets a value indicating whether it is a widget annotation: its <c>/Subtype</c> is <c>/Widget</c>.</summary>
    public bool IsWidget { get; init; }

    /// <summary>
    /// Gets a value indicating whether it is an annotation as qpdf counts one: it has a <c>/Subtype</c>, a <c>/Rect</c> or an
    /// <c>/AP</c>.
    /// </summary>
    public bool IsAnnotation { get; init; }

    /// <summary>Gets a value indicating whether its <c>/Kids</c> names an entry, whatever the walk entered of it.</summary>
    public bool HasKids { get; init; }

    /// <summary>Gets its field type, its own <c>/FT</c> or the one it inherits; null where neither is a name.</summary>
    public PdfName? Type { get; init; }

    /// <summary>Gets its field flags, its own <c>/Ff</c> or the ones it inherits; 0 where none is an integer.</summary>
    public long Flags { get; init; }

    /// <summary>Gets its own default appearance string, <c>/DA</c>; null where it has none.</summary>
    public PdfString? Appearance { get; init; }

    /// <summary>
    /// Gets the object that holds its <c>/DA</c> — the last of a chain of references —, where it is an indirect one, which
    /// other fields may share; default otherwise.
    /// </summary>
    public PdfObjectId AppearanceId { get; init; }

    /// <summary>Gets a value indicating whether it has a <c>/Q</c> of its own.</summary>
    public bool HasAlignment { get; init; }

    /// <summary>Gets the page its <c>/P</c> names, null where it names none.</summary>
    public PdfObjectId? Page { get; init; }

    /// <summary>Gets or sets a value indicating whether it or a node above it has a partial name.</summary>
    public bool Named { get; set; }

    // ---- What a merge decides, which Forget lets go of ----

    /// <summary>Gets or sets a value indicating whether the merge keeps it: a widget on a page copied, or a field with one.</summary>
    public bool Kept { get; set; }

    /// <summary>Gets or sets a value indicating whether a kid of it is kept.</summary>
    public bool KeepsKid { get; set; }

    /// <summary>Gets or sets the number the output writes it under, reserved.</summary>
    public PdfObjectId Target { get; set; }

    /// <summary>Gets or sets the part it plays in the output.</summary>
    public FormFieldRole Role { get; set; }

    /// <summary>
    /// Gets or sets the number of the field a widget merged with its field is parted from, when a join gives the field
    /// widgets of another part; default otherwise.
    /// </summary>
    public PdfObjectId Split { get; set; }

    /// <summary>Gets the number the output writes it under as a field: <see cref="Split"/> where it was parted from its widget.</summary>
    public PdfObjectId FieldTarget => Split.Number > 0 ? Split : Target;

    /// <summary>Gets or sets the field a group puts it under in place of its own parent; default to keep its own.</summary>
    public PdfObjectId NewParent { get; set; }

    /// <summary>Gets or sets the node of an earlier part a join puts it under in place of its own parent; null for none.</summary>
    public FormField? JoinedTo { get; set; }

    /// <summary>Gets or sets the nodes of later parts a join gives it as kids; null for none.</summary>
    public List<FormField>? Joined { get; set; }

    /// <summary>Gets or sets the partial name a rename gives it; null to keep its own.</summary>
    public string? NewName { get; set; }

    /// <summary>
    /// Gets or sets whether it is a terminal field — no kid of it kept has a partial name —, as a join tests it once; null
    /// until a join tests it.
    /// </summary>
    public bool? Terminal { get; set; }

    /// <summary>Lets go of what a merge decided, for the merge of the next part of a split, which reads the same tree.</summary>
    public void Forget()
    {
        Kept = false;
        KeepsKid = false;
        Target = default;
        Role = default;
        Split = default;
        NewParent = default;
        JoinedTo = null;
        Joined = null;
        NewName = null;
        Terminal = null;
    }
}
