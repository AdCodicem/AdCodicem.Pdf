namespace AdCodicem.Pdf.Documents;

/// <summary>Where the pages of a <see cref="PdfAssemblyPart"/> come from.</summary>
public enum PdfAssemblyPartSource
{
    /// <summary>A file, opened by the assembler for as long as it reads the part, then closed.</summary>
    File,

    /// <summary>A stream a factory gives, opened by the assembler for as long as it reads the part, then disposed.</summary>
    Stream,

    /// <summary>A document the caller opened, and keeps: the assembler reads it and leaves it open.</summary>
    Document,

    /// <summary>An image file, opened by the assembler for as long as it reads the part, then closed: a page for each of its frames.</summary>
    Image,
}
