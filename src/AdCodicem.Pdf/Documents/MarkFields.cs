using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Fills the fields of the marks' texts, in one save, with what the document has once its edits are made.</summary>
/// <param name="document">The document.</param>
/// <param name="entries">Receives the fields there is nothing to fill with.</param>
/// <param name="resources">What the texts are weighed by: a file may hold a title or a label once, and every page say it.</param>
internal sealed class MarkFields(PdfDocument document, List<PdfOperationEntry> entries, PageResources resources)
{
    private static readonly PdfName Title = PdfName.Get("Title");

    private readonly PdfDocument _document = document;
    private readonly List<PdfOperationEntry> _entries = entries;
    private readonly PageResources _resources = resources;

    /// <summary>The pages whose empty label was reported.</summary>
    private readonly HashSet<int> _unlabeled = new(SeededComparer.Instance);
    private string? _title;

    /// <summary>Gives what <paramref name="text"/> says on every page, its braces written once, or null where it has a field, and says another thing on each.</summary>
    public static string? Constant(PdfStampText text)
    {
        var parts = text.ReadParts();
        return parts.Any(static part => part is StampTextFieldPart) ? null : string.Concat(parts.Select(static part => ((StampTextLiteral)part).Text));
    }

    /// <summary>Gives <paramref name="text"/> as page <paramref name="index"/> says it, whose place in a piece <paramref name="piece"/> is.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What the texts of the pages repeat passed the limit.</exception>
    public string Fill(PdfStampText text, PdfPageIndex index, PiecePlace piece)
    {
        var filled = new StringBuilder();

        foreach (var part in text.ReadParts())
        {
            var said = part switch
            {
                StampTextLiteral literal => literal.Text,
                StampTextFieldPart field => ValueOf(field.Field, index, piece),
            };
            _resources.WeighText(filled.Length, said.Length);
            _ = filled.Append(said);
        }

        return filled.ToString();
    }

    /// <summary>Gives page <paramref name="index"/> as a drawing that knows it is given it.</summary>
    /// <remarks>An empty label is not reported: what the drawing makes of it is its caller's.</remarks>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What the texts of the pages repeat passed the limit.</exception>
    public PdfMarkPage PageOf(PdfPageIndex index)
    {
        var label = _document.Pages.Labels.GetLabel(index);
        _resources.WeighText(0, label.Length);
        return new PdfMarkPage(index.Value + 1, _document.Pages.Count, label);
    }

    private string ValueOf(StampTextField field, PdfPageIndex index, PiecePlace piece)
    {
        switch (field)
        {
            case StampTextField.Page:
                return (index.Value + 1).ToString(CultureInfo.InvariantCulture);
            case StampTextField.Pages:
                return _document.Pages.Count.ToString(CultureInfo.InvariantCulture);
            case StampTextField.Label:
                var label = _document.Pages.Labels.GetLabel(index);

                if (label.Length == 0 && _unlabeled.Add(index.Value))
                {
                    _entries.Add(new PdfOperationEntry(
                        PdfOperationCode.StampFieldEmpty,
                        string.Create(CultureInfo.InvariantCulture, $"The page at index {index} has an empty label: its mark says nothing for {{label}}."),
                        index));
                }

                return label;
            case StampTextField.Title:
                return _title ??= ReadTitle();
            case StampTextField.Piece when piece is PiecePlace.OfPiece place:
                return place.Piece.Number.Value;
            case StampTextField.PiecePage when piece is PiecePlace.Page own:
                return own.Place.ToString(CultureInfo.InvariantCulture);
            case StampTextField.PiecePages when piece is PiecePlace.OfPiece place:
                return place.Count.ToString(CultureInfo.InvariantCulture);
            default:
                throw new System.Diagnostics.UnreachableException("A mark that has no piece to name refuses its fields when it is built, and a separator the place of a page.");
        }
    }

    /// <summary>Reads the title, and reports once that there is none.</summary>
    private string ReadTitle()
    {
        if (_document.Trailer.Get(PdfName.Info) is PdfDictionary information && information.Get(Title) is PdfString text && text.ToText() is var title && !string.IsNullOrWhiteSpace(title))
        {
            return title;
        }

        // PDF 2.0 leaves it to the metadata alone.
        if (_document.Catalog?.Get(PdfName.Metadata) is PdfStream stream
            && ConformanceClaims.Decode(stream, out var whole) is var bytes && whole
            && Metadata.XmpPacketReader.Read(bytes.Span, out _)?.ValueOf(Metadata.XmpProperty.Title) is { } described && !string.IsNullOrWhiteSpace(described))
        {
            return described;
        }

        _entries.Add(new PdfOperationEntry(PdfOperationCode.StampFieldEmpty, "The document has no title: its marks say nothing for {title}."));
        return string.Empty;
    }
}
