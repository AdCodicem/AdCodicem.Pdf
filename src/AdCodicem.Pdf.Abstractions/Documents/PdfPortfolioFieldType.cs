namespace AdCodicem.Pdf.Documents;

/// <summary>What a portfolio's field holds (ISO 32000-1, 7.11.6): a value of the member's own, or what its file says of itself.</summary>
public enum PdfPortfolioFieldType
{
    /// <summary>A text each member gives: a field the schema types <c>/S</c>, or a type ISO 32000 does not define.</summary>
    Text,

    /// <summary>A number each member gives.</summary>
    Number,

    /// <summary>A date each member gives.</summary>
    Date,

    /// <summary>The name of the member's file (<see cref="PdfAttachment.FileName"/>).</summary>
    FileName,

    /// <summary>The description of the member's file (<see cref="PdfAttachment.Description"/>).</summary>
    Description,

    /// <summary>When the member's file was last changed (<see cref="PdfAttachment.ModificationDate"/>).</summary>
    ModificationDate,

    /// <summary>When the member's file was created (<see cref="PdfAttachment.CreationDate"/>).</summary>
    CreationDate,

    /// <summary>The size the member's file declares (<see cref="PdfAttachment.Size"/>).</summary>
    Size,

    /// <summary>The length of the member's file as the document stores it, compressed or not.</summary>
    CompressedSize,
}
