using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a viewer paints of a document some of whose layers it hides, by the reference painter: the operations of its pages, those of the forms they draw in their place, and
/// those of its annotations.
/// </summary>
internal static class LayerPictures
{
    /// <summary>Paints the page at <paramref name="index"/>, with the layers whose objects <paramref name="hidden"/> names hidden.</summary>
    public static List<ReferencePainter.Painted> Paint(PdfDocument document, int index, params PdfObjectId[] hidden)
    {
        var painter = new Painter(document, new PdfLayerVisibility(document.Layers.Where(layer => hidden.Contains(layer.Id))));
        var page = document.Pages[(PdfPageIndex)index];

        if (page.Dictionary.Get(PdfName.Contents) is { } contents)
        {
            painter.Content(contents, page.Resources, 0);
        }

        foreach (var annotation in page.Dictionary.GetArray(PdfName.Annots) ?? [])
        {
            painter.Annotation(annotation.AsDictionary());
        }

        return painter.Operations;
    }

    /// <summary>Says how what <paramref name="after"/> holds differs from what <paramref name="before"/> does; null where it does not.</summary>
    /// <param name="before">What was painted.</param>
    /// <param name="after">What is.</param>
    /// <param name="isTextGuessed">Whether where text is does not count.</param>
    public static string? Difference(List<ReferencePainter.Painted> before, List<ReferencePainter.Painted> after, bool isTextGuessed = false)
    {
        for (var i = 0; i < Math.Min(before.Count, after.Count); i++)
        {
            if (before[i].What != after[i].What)
            {
                return $"operation {i} is\n{after[i].What}\nrather than\n{before[i].What}";
            }

            if (!isTextGuessed && before[i].Text is { } place && !place.Zip(after[i].Text!, (a, b) => Math.Abs(a - b) <= 1e-3 * Math.Max(1, Math.Abs(a))).All(near => near))
            {
                return $"operation {i}, {after[i].What}, is at {string.Join(' ', after[i].Text!)} rather than {string.Join(' ', place)}";
            }
        }

        return before.Count == after.Count ? null : $"{after.Count} operations are painted rather than {before.Count}: {string.Join('\n', (after.Count > before.Count ? after : before).Skip(Math.Min(before.Count, after.Count)).Select(static painted => painted.What))}";
    }

    private sealed class Painter(PdfDocument document, PdfLayerVisibility visibility)
    {
        private const int Deepest = 3;

        public List<ReferencePainter.Painted> Operations { get; } = [];

        public void Annotation(PdfDictionary? annotation)
        {
            if (!Shows(annotation.GetRaw(LayerKeys.OC)) || (annotation.GetInteger(PdfName.Get("F"), 0) & 2) != 0)
            {
                return;
            }

            Operations.Add(new($"annotation {annotation.GetName(PdfName.Subtype)}", null));
            var normal = annotation.GetDictionary(PdfName.Get("AP")).Get(PdfName.Get("N"));
            Form(normal as PdfStream ?? (normal as PdfDictionary).Get(annotation.GetName(PdfName.Get("AS")) ?? PdfName.Get("None")) as PdfStream, null, 1);
        }

        public void Content(PdfObject contents, PdfDictionary? resources, int depth)
        {
            var fonts = new PdfResourceFonts(resources, new ShownFonts(static _ => { }));
            var properties = resources.GetDictionary(PdfName.Get("Properties"));
            var drawn = resources.GetDictionary(PdfName.XObject);
            var painted = ReferencePainter.Paint(
                PdfContentSequence.Join(contents, document.Reader.Guard, null, new PdfDiagnostics()),
                (tag, name) => tag != "OC" ? new(true, name) : new(Shows(properties.GetRaw(PdfName.Get(name))), null),
                name => Shows((drawn.Get(PdfName.Get(name)) as PdfStream)?.Dictionary.GetRaw(LayerKeys.OC)),
                name => fonts.Font(PdfName.Get(name)) is { } font ? EditedContent.ModelOf(font) : null);

            foreach (var operation in painted.Operations.Where(static operation => !EditedContent.IsMove(operation.What)))
            {
                Operations.Add(operation);

                if (depth < Deepest && operation.What.Split('|')[1] is var line && line.EndsWith(" Do", StringComparison.Ordinal)
                    && (drawn.Get(PdfName.Get(Encoding.Latin1.GetString(Convert.FromHexString(line[1..^3])))) as PdfStream) is { } form && form.Dictionary.GetName(PdfName.Subtype)?.Value == "Form")
                {
                    Form(form, resources, depth + 1);
                }
            }
        }

        private void Form(PdfStream? form, PdfDictionary? inherited, int depth)
        {
            if (form is not null && Shows(form.Dictionary.GetRaw(LayerKeys.OC)))
            {
                Content(form, form.Dictionary.GetDictionary(PdfName.Resources) ?? inherited, depth);
            }
        }

        private bool Shows(PdfObject? content) => content is null || document.Layers.ConditionOf(content) is not { } condition || visibility.Shows(condition);
    }
}
