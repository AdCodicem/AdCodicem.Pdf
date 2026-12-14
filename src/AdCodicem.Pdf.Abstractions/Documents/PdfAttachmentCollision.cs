namespace AdCodicem.Pdf.Documents;

/// <summary>What adding an attachment to the document does when its key names one already (M06).</summary>
public enum PdfAttachmentCollision
{
    /// <summary>The attachment is refused, with an <see cref="ArgumentException"/>.</summary>
    Refuse,

    /// <summary>
    /// The attachment takes the key followed by <c>~2</c>, <c>~3</c> and so on, the first that names nothing yet; its file
    /// name is left as it is.
    /// </summary>
    Rename,
}
