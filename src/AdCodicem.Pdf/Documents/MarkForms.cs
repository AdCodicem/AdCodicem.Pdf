using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What one save writes once for the marks of all its pages: drawings, what a stamp says the same on each, and opacities.</summary>
/// <param name="writer">What writes it.</param>
/// <param name="map">What maps the references a caller's drawing makes to the document's own objects.</param>
/// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
/// <param name="version">The version written, ten times its value.</param>
internal sealed class MarkForms(PdfWriter writer, IPdfReferenceMap map, bool grouped, int version)
{
    private readonly PdfWriter _writer = writer;
    private readonly IPdfReferenceMap _map = map;
    private readonly bool _grouped = grouped;
    private readonly Dictionary<PdfOpacity, PdfReference> _opacities = [];

    private readonly Dictionary<MarkFonts, Layouts> _layouts = [];

    /// <summary>Those that draw other files, by what one stamping brought, which is one stamp's in one registry's fonts: a stamp put on again may have brought another.</summary>
    private readonly Dictionary<PageEdit.BroughtForms, StampLayout> _brought = new(ReferenceEqualityComparer.Instance);

    /// <summary>The exhibit stamps laid, by the call that put them: two may put one stamp, on pieces of their own.</summary>
    private readonly Dictionary<PiecePages, ExhibitLayout> _exhibits = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the version written, ten times its value.</summary>
    public int Version { get; } = version;

    /// <summary>Gives a mark's layout, what it shows alike on every page written the first time.</summary>
    /// <param name="placed">The mark, with what its call brought.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    /// <param name="judge">What judges what its drawings draw by what the document claims; null where it claims nothing.</param>
    public IMarkLayout LayoutOf(PageEdit.PlacedMark placed, MarkFonts fonts, ClaimJudge? judge)
    {
        if (!_layouts.TryGetValue(fonts, out var layouts))
        {
            _layouts.Add(fonts, layouts = new Layouts());
        }

        return placed.Mark switch
        {
            PdfStamp stamp when placed.Forms.Forms.Length > 0 =>
                _brought.TryGetValue(placed.Forms, out var laid) ? laid : _brought[placed.Forms] = new StampLayout(StampLook.Of(stamp), placed.Forms.Forms, fonts, this, judge),
            PdfStamp stamp => layouts.Stamps.TryGetValue(stamp, out var laid) ? laid : layouts.Stamps[stamp] = new StampLayout(StampLook.Of(stamp), [], fonts, this, judge),
            PdfHeaderFooter lines => layouts.HeaderFooters.TryGetValue(lines, out var laid) ? laid : layouts.HeaderFooters[lines] = new HeaderFooterLayout(lines, fonts, this),
            PdfExhibitStamp exhibit =>
                _exhibits.TryGetValue(placed.Pieces, out var laid) ? laid : _exhibits[placed.Pieces] = new ExhibitLayout(exhibit, placed.Pieces, fonts, this),
            PdfBatesNumbering numbering => new BatesLayout(numbering, placed.Numbers, fonts, this),
        };
    }

    /// <summary>Begins the artifact a mark is, which <paramref name="artifact"/> says more of, in a state of its own, which hides as much as <paramref name="opacity"/> says.</summary>
    public void Begin(PdfContentWriter content, PdfDictionary artifact, PdfOpacity opacity)
    {
        _ = content.BeginMarkedContent(MarkArtifact.Tag, artifact).Save();

        if (opacity != PdfOpacity.Opaque)
        {
            _ = content.UseSharedGraphicsState(StateOf(opacity));
        }
    }

    /// <summary>Gives the graphics state parameters that make what is drawn hide as much as <paramref name="opacity"/> says.</summary>
    public PdfReference StateOf(PdfOpacity opacity)
    {
        if (!_opacities.TryGetValue(opacity, out var state))
        {
            var id = _writer.Reserve();
            _writer.WriteObject(id, new PdfGraphicsState { FillOpacity = opacity, StrokeOpacity = opacity }.ToParameters(), compressed: _grouped);
            _opacities.Add(opacity, state = PdfObjectCopier.Own(id));
        }

        return state;
    }

    /// <summary>Gives what <paramref name="drawing"/> draws, as a form, which <paramref name="judge"/> judges as it is drawn.</summary>
    public PdfFormReference FormOf(PdfStampDrawing drawing, MarkFonts fonts, ClaimJudge? judge)
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, drawing.Width, drawing.Height)) { Judge = judge };
        var canvas = new MarkCanvas(fonts, form.Content, inherits: true, judge);

        try
        {
            drawing.Draw(canvas);

            // A failure the caller caught left a text half drawn.
            fonts.ThrowIfOver();
            judge?.ThrowIfRefused();
        }
        finally
        {
            canvas.Close();
        }

        return Write(form);
    }

    /// <summary>Writes <paramref name="form"/>, and gives what names it.</summary>
    public PdfFormReference Write(PdfFormWriter form)
    {
        var stream = form.Finish();
        var data = stream.Data.GetBytes();
        var id = _writer.Reserve();
        _writer.BeginStream(id, stream.Dictionary, data.Length, _map).Write(data.Span);
        _writer.EndStream();
        return new PdfFormReference(PdfObjectCopier.Own(id));
    }

    /// <summary>
    /// The marks laid out with the same fonts, by the mark itself, not by what it holds, which each page would compare: a selection may
    /// name thousands of pages. A table for each kind: no table is keyed by a record that others derive from.
    /// </summary>
    private sealed class Layouts
    {
        public Dictionary<PdfStamp, StampLayout> Stamps { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<PdfHeaderFooter, HeaderFooterLayout> HeaderFooters { get; } = new(ReferenceEqualityComparer.Instance);
    }
}
