namespace AdCodicem.Pdf.Documents;

/// <summary>The part a node of a form's field tree plays in a document made of parts (<see cref="AcroFormMerge"/>).</summary>
internal enum FormFieldRole
{
    /// <summary>Written as it is, its kids those kept and its names those the merge gives.</summary>
    Carried,

    /// <summary>Not written: a field joined to another of an earlier part, which its kids now belong to.</summary>
    Dropped,

    /// <summary>A widget merged with its field, written as a widget alone of the field of an earlier part it was joined to.</summary>
    Widget,

    /// <summary>
    /// A widget merged with its field, a field of an earlier part joins: written as a widget alone, its field written apart
    /// under <see cref="FormField.Split"/>.
    /// </summary>
    Parted,
}
