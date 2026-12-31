using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An exhibit stamp as one save draws it: whole on the pages that bear it, the page's number alone on the others of its piece, and on a separator page the
/// piece's number and its title.
/// </summary>
/// <remarks>Its lines were judged by what the document claims when it was put (<see cref="ClaimJudge.Judge(PdfMark)"/>): its drawing alone is left to judge, on each page.</remarks>
internal sealed class ExhibitLayout : IMarkLayout
{
    /// <summary>The size of a separator's text, in points.</summary>
    private static readonly PdfLength SeparatorSize = (PdfLength)36;

    /// <summary>The size of the title under it.</summary>
    private static readonly PdfLength TitleSize = (PdfLength)18;

    /// <summary>What part of a separator page's width a line of the title takes at most.</summary>
    private const double TitleWidth = 0.8;

    private readonly PdfExhibitStamp _exhibit;
    private readonly PiecePages _pieces;
    private readonly MarkFonts _fonts;
    private readonly MarkForms _forms;
    private readonly StampLayout _whole;

    /// <summary>The page number by itself, where the pages of a piece have one.</summary>
    private readonly StampLayout? _number;

    /// <summary>Lays <paramref name="exhibit"/>.</summary>
    /// <param name="exhibit">The stamp.</param>
    /// <param name="pieces">The place of each page in its piece.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    /// <param name="forms">What writes its forms.</param>
    public ExhibitLayout(PdfExhibitStamp exhibit, PiecePages pieces, MarkFonts fonts, MarkForms forms)
    {
        (_exhibit, _pieces, _fonts, _forms) = (exhibit, pieces, fonts, forms);
        StampPart[] number = exhibit.PageNumbers is { } text ? [new PdfStampLine(text)] : [];
        StampPart[] drawing = exhibit.Drawing is { } drawn ? [drawn] : [];
        _whole = new StampLayout(LookOf([.. exhibit.Lines, .. number, .. drawing], exhibit.Frame, exhibit.Place), [], fonts, forms, ClaimJudge.None);
        _number = number.Length > 0 ? new StampLayout(LookOf(number, PdfStampFrame.None, exhibit.Place), [], fonts, forms, ClaimJudge.None) : null;
    }

    /// <inheritdoc/>
    public double Draw(PdfPage page, IMarkFields fields, MarkRole role, ClaimJudge judge, PdfContentWriter content)
    {
        // A page marked is an object of its own.
        var place = _pieces.PlaceOf(page.Id!.Value.Number);
        var layout = place switch
        {
            PiecePlace.Separator separator => LaySeparator(page, separator.Piece),
            PiecePlace.Page own => own.Place == 1 || _exhibit.Extent == PdfExhibitExtent.EveryPage ? _whole : _number!,
        };
        return layout.Draw(page, fields, place, role, judge, content);
    }

    private StampLook LookOf(StampPart[] parts, PdfStampFrame frame, PdfMarkPlace place) =>
        new(parts, _exhibit.Style, frame, place, PdfMarkAngle.None, _exhibit.Opacity, IsExhibit: true);

    private StampLayout LaySeparator(PdfPage page, PdfPiece piece)
    {
        // The stamp puts separators, so it says what they say.
        var lines = new List<StampPart> { new PdfStampLine(_exhibit.Separators!.Value, _exhibit.Style with { Size = SeparatorSize }) };

        if (piece.Title is { } title)
        {
            var style = _exhibit.Style with { Size = TitleSize };
            var room = PageMatrix.ToDisplay(page.CropBox, page.Rotate, page.UserUnit).Apply(page.CropBox).Width * TitleWidth;

            foreach (var line in Wrap(title, style, room))
            {
                lines.Add(new PdfStampLine(PdfStampText.Create(PdfStampText.Escape(line)), style));
            }
        }

        return new StampLayout(LookOf([.. lines], PdfStampFrame.None, PdfMarkPlace.Center), [], _fonts, _forms, ClaimJudge.None);
    }

    /// <summary>Breaks <paramref name="title"/> at its spaces into lines no wider than <paramref name="room"/>, a word wider than it alone on its own.</summary>
    private List<string> Wrap(string title, PdfTextStyle style, double room)
    {
        var lines = new List<string>();
        var space = _fonts.WidthOf(" ", style);
        var width = 0d;

        foreach (var word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.IsNullOrWhiteSpace(word))
            {
                // Spaces of another kind alone: a line says something.
                continue;
            }

            var wide = _fonts.WidthOf(word, style);

            if (lines.Count > 0 && width + space + wide <= room)
            {
                lines[^1] = $"{lines[^1]} {word}";
                width += space + wide;
            }
            else
            {
                lines.Add(word);
                width = wide;
            }
        }

        return lines;
    }
}
