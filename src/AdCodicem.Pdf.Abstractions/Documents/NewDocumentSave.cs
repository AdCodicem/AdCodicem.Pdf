namespace AdCodicem.Pdf.Documents;

/// <summary>The save options a document made of copied pages is written under: what an assembly and a split refuse alike.</summary>
internal static class NewDocumentSave
{
    /// <summary>Gives <paramref name="value"/>, refused where no new document can be written under it.</summary>
    public static PdfSaveOptions Checked(PdfSaveOptions value, string name)
    {
        ArgumentNullException.ThrowIfNull(value, name);

        if (value.Mode == PdfSaveMode.Incremental)
        {
            throw new ArgumentException("PdfSaveOptions.Mode is Incremental: a document made of parts is a new one, which has no file to update.", name);
        }

        if (value.ObjectStreams == PdfObjectStreamMode.Generate && value.CrossReference == PdfCrossReferenceFormat.Table)
        {
            throw new ArgumentException("PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.CrossReference is Table: a classic table cannot say where in an object stream an object is.", name);
        }

        return value;
    }
}
