namespace AdCodicem.Pdf.Documents;

/// <summary>Where a document holds an attachment (M06, *Attachments and associated files*).</summary>
public enum PdfAttachmentLevel
{
    /// <summary>The document: the catalog's <c>/Names /EmbeddedFiles</c> name tree, or its <c>/AF</c> associated files.</summary>
    Document,

    /// <summary>A page: its <c>/AF</c> associated files, or the file of one of its <c>FileAttachment</c> annotations.</summary>
    Page,

    /// <summary>An annotation: its <c>/AF</c> associated files.</summary>
    Annotation,
}
