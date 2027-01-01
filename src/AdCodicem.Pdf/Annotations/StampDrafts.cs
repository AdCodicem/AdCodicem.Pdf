using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts the annotations a stamp is, one on each of its pages: where it stands and what its fields say are taken as the page is then.</summary>
internal sealed class StampDrafts
{
    /// <summary>About how many bytes one more reference to an annotation takes, held and then written.</summary>
    private const int AnnotationCost = 32;

    private readonly PdfDocument _document;
    private readonly PageEdit.PlacedMark _placed;
    private readonly PdfStamp _stamp;
    private readonly StampLook _look;
    private readonly PdfStampAnnotationOptions _options;
    private readonly PdfFontRegistry _fonts;
    private readonly List<PdfOperationEntry> _entries = [];
    private readonly MarkFields _fields;
    private readonly ScaledMarks _scaled;

    /// <summary>The texts of the stamp that have fields.</summary>
    private readonly PdfStampText[] _filled;

    /// <summary>Whether a drawing in it is given the page: a label is read, and held, for one alone.</summary>
    private readonly bool _isDrawnByPage;

    /// <summary>The arrays of annotations met, each written in a page of its own once one is put on it.</summary>
    private readonly HashSet<PdfObjectId> _met = [];

    private readonly ChainEnds _ends = new();

    /// <summary>What the texts filled so far weigh, with the arrays of annotations several pages share: the document holds them until it is saved.</summary>
    private long _weight;

    /// <summary>Starts to draft the annotations of <paramref name="stamp"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="stamp">The stamp.</param>
    /// <param name="options">What the annotations say beside.</param>
    /// <param name="forms">What the stamp brought of other files.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    /// <param name="policy">What is done where what a drawing in it draws breaks a claim of the document's.</param>
    public StampDrafts(PdfDocument document, PdfStamp stamp, PdfStampAnnotationOptions options, PageEdit.BroughtForms forms, PdfFontRegistry fonts, PdfConformancePolicy policy)
    {
        (_document, _stamp, _options, _fonts) = (document, stamp, options, fonts);
        _placed = new PageEdit.PlacedMark(new PageEdit.NoMark(), stamp, forms, fonts, policy, PageNumbers.None, PiecePages.None, MarkAnnotations.None);
        _look = StampLook.Of(stamp);
        _fields = new MarkFields(document, _entries, Weigh);
        _scaled = new ScaledMarks(_entries);
        _isDrawnByPage = stamp.Elements.Any(static element => element is PdfStampPerPageDrawing);
        _filled = [.. stamp.Elements.OfType<PdfStampLine>().Select(static line => line.Text).Where(static text => MarkFields.Constant(text) is null).DistinctBy(static text => text.Value, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Weighs the annotations <paramref name="page"/> has, where a page before has the same array: each page is given its own, and the file holds one.
    /// </summary>
    /// <param name="id">The number of the page's object.</param>
    /// <param name="page">The page.</param>
    /// <exception cref="PdfLimitExceededException">The arrays the pages share passed the limit.</exception>
    public void Weigh(PdfObjectId id, PdfDictionary page)
    {
        if (page.GetArray(AnnotationKeys.Annots) is { } annotations && !_met.Add(page.GetRaw(AnnotationKeys.Annots) is PdfReference shared ? _ends.Of(shared) : id))
        {
            _weight += (long)annotations.Count * AnnotationCost;
            Check("The annotations that pages share, which each page a stamp is put on is given an array of its own of, are more than the document may hold for them all.");
        }
    }

    /// <summary>Drafts the annotation of <paramref name="page"/>.</summary>
    /// <exception cref="PdfLimitExceededException">What the texts of the pages repeat passed the limit.</exception>
    public AnnotationDraft On(PdfPage page)
    {
        var fields = new SettledFields(
            _filled.ToDictionary(static text => text.Value, text => _fields.Fill(text, page.Index, PiecePlace.None), StringComparer.Ordinal),
            _isDrawnByPage ? _fields.PageOf(page.Index) : new PdfMarkPage(page.Index.Value + 1, _document.Pages.Count, string.Empty));
        var (box, scale) = StampLayout.BoxOn(page, _look, _placed.Forms.Forms, fields, _fonts.Measure);
        box = Drawable(box);
        _scaled.Look(_placed, page.Index, scale);
        var entries = new PdfDictionary(1);

        if (_options.Meaning is { } meaning)
        {
            entries.Set(AnnotationKeys.Name, PdfName.Get(meaning.Value));
        }

        return new AnnotationDraft(PdfAnnotationSubtype.Stamp, box, new AnnotationAppearance.OfMark(box, _placed, page, fields))
        {
            Entries = entries,
            Description = DefaultDescription.OfStamp(MarkText.OfStamp(_stamp, page.Index, fields)),

            // Its /CA needs what the save raises the version to for the drawing itself.
            Need = (13, "a stamp annotation"),
        };
    }

    /// <summary>Has the document report what the pages met.</summary>
    public void Report()
    {
        _scaled.Finish();

        foreach (var entry in _entries)
        {
            _document.Report(entry);
        }
    }

    /// <summary>
    /// Gives <paramref name="box"/>, wider and higher by the least where it covers no area: on a page as large as numbers go, or whose unit is, a stamp's
    /// size is less than the next number is away. Nobody sees it, and the file is saved.
    /// </summary>
    private static PdfRectangle Drawable(PdfRectangle box)
    {
        if (!box.IsEmpty)
        {
            return box;
        }

        var ((left, right), (bottom, top)) = (Apart(box.Left, box.Right), Apart(box.Bottom, box.Top));
        return new PdfRectangle(left, bottom, right, top);

        // Toward zero: past the largest, no reader holds a number.
        static (double From, double To) Apart(double from, double to) => from < to ? (from, to) : to > 0 ? (double.BitDecrement(to), to) : (from, double.BitIncrement(from));
    }

    private void Weigh(int before, int length)
    {
        _weight += PageResources.WeightOfText(before, length);
        Check("The title and the labels of the file that the stamp says on each of its pages, which the file may hold once, are more than the document may hold for them all.");
    }

    private void Check(string refusal)
    {
        var guard = _document.Reader.Guard;

        if (_weight > PageContentScan.Most(guard))
        {
            throw guard.Refusal(
                PdfLimit.ContentCheck,
                refusal);
        }
    }
}
