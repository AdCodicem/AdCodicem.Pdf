namespace AdCodicem.Pdf.Metadata;

/// <summary>How an XMP property of <see cref="XmpProperty"/> holds its value.</summary>
internal enum XmpValueForm
{
    /// <summary>Simple text, as an element's content or an attribute's value.</summary>
    Text,

    /// <summary>A language alternative, <c>rdf:Alt</c>, whose <c>x-default</c> item — or else its first — is the value.</summary>
    LanguageAlternative,

    /// <summary>An ordered array, <c>rdf:Seq</c>, whose items joined by <c>"; "</c> are the value.</summary>
    OrderedArray,

    /// <summary>A date, in the subset of ISO 8601 XMP defines.</summary>
    Date,
}
