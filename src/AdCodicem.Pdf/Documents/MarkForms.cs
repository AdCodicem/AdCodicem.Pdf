using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What one save writes once for the marks of all its pages: drawings, what a stamp says the same on each, and opacities.</summary>
/// <param name="writer">What writes it.</param>
/// <param name="map">What maps the references a caller's drawing makes to the document's own objects.</param>
/// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
internal sealed class MarkForms(PdfWriter writer, IPdfReferenceMap map, bool grouped)
{
    private readonly PdfWriter _writer = writer;
    private readonly IPdfReferenceMap _map = map;
    private readonly bool _grouped = grouped;
    private readonly Dictionary<PdfOpacity, PdfReference> _opacities = [];

    /// <summary>By the stamp itself, not by what it holds, which each page would compare: a selection may name thousands of pages.</summary>
    private readonly Dictionary<MarkFonts, Dictionary<PdfStamp, StampLayout>> _stamps = [];

    /// <summary>Those that draw other files, by what one stamping brought, which is one stamp's in one registry's fonts: a stamp put on again may have brought another.</summary>
    private readonly Dictionary<PageEdit.BroughtForms, StampLayout> _brought = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gives a stamp's layout, the form that shows what it says on every page written the first time.</summary>
    public StampLayout LayoutOf(PdfStamp stamp, PageEdit.BroughtForms brought, MarkFonts fonts)
    {
        if (brought.Forms.Length > 0)
        {
            if (!_brought.TryGetValue(brought, out var drawn))
            {
                _brought.Add(brought, drawn = new StampLayout(stamp, brought.Forms, fonts, this));
            }

            return drawn;
        }

        if (!_stamps.TryGetValue(fonts, out var layouts))
        {
            _stamps.Add(fonts, layouts = new(ReferenceEqualityComparer.Instance));
        }

        if (!layouts.TryGetValue(stamp, out var layout))
        {
            layouts.Add(stamp, layout = new StampLayout(stamp, [], fonts, this));
        }

        return layout;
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

    /// <summary>Gives what <paramref name="drawing"/> draws, as a form.</summary>
    public PdfFormReference FormOf(PdfStampDrawing drawing, MarkFonts fonts)
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, drawing.Width, drawing.Height));
        var canvas = new MarkCanvas(fonts, form.Content, inherits: true);

        try
        {
            drawing.Draw(canvas);

            // A failure the caller caught left a text half drawn.
            fonts.ThrowIfOver();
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
}
