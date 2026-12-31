using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>Documents with layers, written in full: the layers A, B, C and D are objects 10 to 13, and what an object waits on is asked by its number.</summary>
internal static class LayeredDocument
{
    /// <summary>The layers' declaration, for four of them.</summary>
    public const string Declared = "/OCGs [10 0 R 11 0 R 12 0 R 13 0 R]";

    /// <summary>Opens a document whose <c>/OCProperties</c> holds <paramref name="properties"/>, with <paramref name="objects"/> besides the four layers.</summary>
    public static PdfDocument Open(string properties, params ReadOnlySpan<(int Number, string Body)> objects) =>
        Open(properties, PdfReaderOptions.Default, objects);

    /// <summary>Opens a document as <see cref="Open(string, ReadOnlySpan{ValueTuple{int, string}})"/> does, under <paramref name="options"/>.</summary>
    public static PdfDocument Open(string properties, PdfReaderOptions options, params ReadOnlySpan<(int Number, string Body)> objects) =>
        new PdfReader(options).Open(Bytes(properties, objects));

    /// <summary>Gives the bytes of such a document.</summary>
    public static byte[] Bytes(string properties, params ReadOnlySpan<(int Number, string Body)> objects)
    {
        var bodies = new SortedDictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {properties} >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            [10] = "<< /Type /OCG /Name (A) >>",
            [11] = "<< /Type /OCG /Name (B) >>",
            [12] = "<< /Type /OCG /Name (C) >>",
            [13] = "<< /Type /OCG /Name (D) >>",
        };

        foreach (var (number, body) in objects)
        {
            bodies[number] = body;
        }

        var builder = new TestPdfBuilder();

        foreach (var (number, body) in bodies)
        {
            builder.WithObject(number, body);
        }

        return builder.BuildClassic(1);
    }

    extension(PdfDocument document)
    {
        /// <summary>Gives what a content waits on that names object <paramref name="number"/>.</summary>
        public PdfLayerCondition? Condition(int number) => document.Layers.ConditionOf(new PdfReference(new PdfObjectId(number, 0), document.ObjectSource));

        /// <summary>Gives the names of the layers shown for <paramref name="event"/>, one after the other.</summary>
        public string Shown(PdfLayerEvent @event = PdfLayerEvent.View, PdfLayerContext? context = null, PdfLayerConfiguration? configuration = null)
        {
            var visibility = document.Layers.VisibilityFor(@event, configuration, context);
            return document.Layers.Where(visibility.Shows).Names();
        }
    }

    /// <summary>Gives the names of <paramref name="layers"/>, one after the other.</summary>
    public static string Names(this IEnumerable<PdfLayer> layers) => string.Concat(layers.Select(static layer => layer.Name));
}
