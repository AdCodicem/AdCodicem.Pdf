namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark says on a page, for what stands for it where it is read aloud.</summary>
internal static class MarkText
{
    /// <summary>What separates two lines of a text of an annotation (ISO 32000-2, 12.5.2, <c>/Contents</c>).</summary>
    private const char LineEnd = '\r';

    /// <summary>Gives the texts of <paramref name="placed"/> on <paramref name="page"/>, a line each: what it is known by where it has none, as a drawing or an image.</summary>
    /// <param name="placed">The mark.</param>
    /// <param name="page">The page, an object of its own.</param>
    /// <param name="fields">What fills its fields.</param>
    public static string Of(PageEdit.PlacedMark placed, PdfPage page, IMarkFields fields)
    {
        IEnumerable<string> texts = placed.Mark switch
        {
            PdfStamp stamp => Lines(stamp, page.Index, fields),
            PdfHeaderFooter lines => Slots(lines.Header).Concat(Slots(lines.Footer)).Select(slot => fields.Fill(slot, page.Index, PiecePlace.None)),
            PdfBatesNumbering => [placed.Numbers.TextOf(page.Id!.Value.Number)],
            PdfExhibitStamp exhibit => Exhibit(exhibit, placed.Pieces.PlaceOf(page.Id!.Value.Number), page.Index, fields),
        };
        return Joined(texts) ?? placed.Mark.Id.Value;
    }

    /// <summary>Gives the texts of a stamp on a page, a line each; null where it has none, as a drawing or an image.</summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="page">The page.</param>
    /// <param name="fields">What fills its fields.</param>
    public static string? OfStamp(PdfStamp stamp, PdfPageIndex page, IMarkFields fields) => Joined(Lines(stamp, page, fields));

    private static IEnumerable<string> Lines(PdfStamp stamp, PdfPageIndex page, IMarkFields fields) =>
        stamp.Elements.OfType<PdfStampLine>().Select(line => MarkFields.Constant(line.Text) ?? fields.Fill(line.Text, page, PiecePlace.None));

    private static string? Joined(IEnumerable<string> texts)
    {
        var said = string.Join(LineEnd, texts.Where(static text => !string.IsNullOrWhiteSpace(text)));
        return said.Length > 0 ? said : null;
    }

    private static IEnumerable<PdfStampText> Slots(PdfHeaderFooterSlots slots) => new[] { slots.Left, slots.Center, slots.Right }.OfType<PdfStampText>();

    private static IEnumerable<string> Exhibit(PdfExhibitStamp exhibit, PiecePlace.OfPiece place, PdfPageIndex index, IMarkFields fields)
    {
        var texts = place switch
        {
            PiecePlace.Separator => [exhibit.Separators!.Value],
            PiecePlace.Page own => (own.Place == 1 || exhibit.Extent == PdfExhibitExtent.EveryPage ? exhibit.Lines.Select(static line => line.Text) : [])
                .Concat(exhibit.PageNumbers is { } number ? [number] : []),
        };
        var said = texts.Select(text => fields.Fill(text, index, place));
        return place is PiecePlace.Separator { Piece.Title: { } title } ? said.Append(title) : said;
    }
}
