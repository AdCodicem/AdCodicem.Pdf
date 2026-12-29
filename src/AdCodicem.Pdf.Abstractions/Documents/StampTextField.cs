namespace AdCodicem.Pdf.Documents;

/// <summary>A field of a <see cref="PdfStampText"/>, whose summary says what each gives.</summary>
internal enum StampTextField
{
    /// <summary><c>{page}</c>.</summary>
    Page,

    /// <summary><c>{pages}</c>.</summary>
    Pages,

    /// <summary><c>{label}</c>.</summary>
    Label,

    /// <summary><c>{title}</c>.</summary>
    Title,

    /// <summary><c>{piece}</c>.</summary>
    Piece,

    /// <summary><c>{piece-page}</c>.</summary>
    PiecePage,

    /// <summary><c>{piece-pages}</c>.</summary>
    PiecePages,
}
