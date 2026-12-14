using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// One of the nine entries of the document information dictionary with an XMP equivalent: its key, and the property, its
/// namespace and its form in XMP (ISO 32000-2, 14.3.3, Table 349; ISO 16684-1).
/// </summary>
/// <param name="Property">The entry.</param>
/// <param name="Key">The key of the document information dictionary.</param>
/// <param name="Namespace">The XMP namespace of the property.</param>
/// <param name="Prefix">The prefix a packet the library writes binds <paramref name="Namespace"/> to.</param>
/// <param name="Name">The local name of the property.</param>
/// <param name="Form">How the property holds its value.</param>
internal sealed record XmpPropertyInfo(XmpProperty Property, PdfName Key, string Namespace, string Prefix, string Name, XmpValueForm Form)
{
    /// <summary>The Dublin Core namespace.</summary>
    public const string DublinCore = "http://purl.org/dc/elements/1.1/";

    /// <summary>The XMP basic namespace.</summary>
    public const string XmpBasic = "http://ns.adobe.com/xap/1.0/";

    /// <summary>The Adobe PDF namespace.</summary>
    public const string AdobePdf = "http://ns.adobe.com/pdf/1.3/";

    /// <summary>The PDF/A identification namespace (ISO 19005-1, 6.7.11).</summary>
    public const string PdfAIdentification = "http://www.aiim.org/pdfa/ns/id/";

    /// <summary>The PDF/UA identification namespace (ISO 14289-1, 5).</summary>
    public const string PdfUAIdentification = "http://www.aiim.org/pdfua/ns/id/";

    /// <summary>The RDF namespace.</summary>
    public const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>The nine entries, in the order of <see cref="XmpProperty"/>.</summary>
    public static IReadOnlyList<XmpPropertyInfo> All { get; } =
    [
        new(XmpProperty.Title, PdfName.Get("Title"), DublinCore, "dc", "title", XmpValueForm.LanguageAlternative),
        new(XmpProperty.Author, PdfName.Get("Author"), DublinCore, "dc", "creator", XmpValueForm.OrderedArray),
        new(XmpProperty.Subject, PdfName.Get("Subject"), DublinCore, "dc", "description", XmpValueForm.LanguageAlternative),
        new(XmpProperty.Keywords, PdfName.Get("Keywords"), AdobePdf, "pdf", "Keywords", XmpValueForm.Text),
        new(XmpProperty.Creator, PdfName.Get("Creator"), XmpBasic, "xmp", "CreatorTool", XmpValueForm.Text),
        new(XmpProperty.Producer, PdfName.Get("Producer"), AdobePdf, "pdf", "Producer", XmpValueForm.Text),
        new(XmpProperty.Trapped, PdfName.Get("Trapped"), AdobePdf, "pdf", "Trapped", XmpValueForm.Text),
        new(XmpProperty.CreationDate, PdfName.Get("CreationDate"), XmpBasic, "xmp", "CreateDate", XmpValueForm.Date),
        new(XmpProperty.ModDate, PdfName.Get("ModDate"), XmpBasic, "xmp", "ModifyDate", XmpValueForm.Date),
    ];

    /// <summary>Gets a value indicating whether the entry stays in the document information dictionary in PDF 2.0.</summary>
    public bool StaysInInfo => Form == XmpValueForm.Date;

    /// <summary>Gets the property's qualified name, as a packet the library writes gives it.</summary>
    public string QualifiedName => $"{Prefix}:{Name}";

    /// <summary>Finds the entry whose XMP property is <paramref name="name"/> in <paramref name="ns"/>, or null.</summary>
    public static XmpPropertyInfo? Find(string ns, string name)
    {
        foreach (var info in All)
        {
            if (info.Name == name && info.Namespace == ns)
            {
                return info;
            }
        }

        return null;
    }
}
