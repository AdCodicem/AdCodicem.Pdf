namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// The nine entries of the document information dictionary that have an XMP equivalent (ISO 32000-2, 14.3.3, Table 349),
/// in the order a packet the library writes gives them.
/// </summary>
internal enum XmpProperty
{
    /// <summary><c>/Title</c>, <c>dc:title</c>: a language alternative, its default the title.</summary>
    Title,

    /// <summary><c>/Author</c>, <c>dc:creator</c>: an ordered array, its items joined by <c>"; "</c> the author.</summary>
    Author,

    /// <summary><c>/Subject</c>, <c>dc:description</c>: a language alternative.</summary>
    Subject,

    /// <summary><c>/Keywords</c>, <c>pdf:Keywords</c>: text.</summary>
    Keywords,

    /// <summary><c>/Creator</c>, <c>xmp:CreatorTool</c>: text.</summary>
    Creator,

    /// <summary><c>/Producer</c>, <c>pdf:Producer</c>: text.</summary>
    Producer,

    /// <summary><c>/Trapped</c>, a name, <c>pdf:Trapped</c>: <c>True</c>, <c>False</c> or <c>Unknown</c>.</summary>
    Trapped,

    /// <summary><c>/CreationDate</c>, <c>xmp:CreateDate</c>: a date, which stays in the dictionary in PDF 2.0 too.</summary>
    CreationDate,

    /// <summary><c>/ModDate</c>, <c>xmp:ModifyDate</c>: a date, which stays in the dictionary in PDF 2.0 too.</summary>
    ModDate,
}
