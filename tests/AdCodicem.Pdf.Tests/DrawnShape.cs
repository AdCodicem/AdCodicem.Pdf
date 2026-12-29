using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>A rectangle a content stream draws, or a form it draws does, taken to the page by every matrix on the way.</summary>
/// <param name="Origin">Where its own lower-left corner lands.</param>
/// <param name="Across">Where its own lower-right corner lands.</param>
/// <param name="Up">Where its own upper-left corner lands.</param>
/// <param name="Opacity">What the graphics states set around it make of its opacity, multiplied.</param>
/// <param name="Forms">The forms it is in, the outermost first.</param>
internal sealed record DrawnShape((double X, double Y) Origin, (double X, double Y) Across, (double X, double Y) Up, double Opacity, IReadOnlyList<PdfObjectId> Forms)
{
    /// <summary>Reads the shapes of a content stream and of the forms it draws, in their order.</summary>
    public static List<DrawnShape> Of(string content, PdfDictionary resources) => Of(Encoding.Latin1.GetBytes(content), resources, ContentMatrix.Identity, 1, []);

    private static List<DrawnShape> Of(ReadOnlyMemory<byte> content, PdfDictionary resources, ContentMatrix matrix, double opacity, PdfObjectId[] forms)
    {
        var shapes = new List<DrawnShape>();
        var saved = new Stack<(ContentMatrix, double)>();
        using var reader = new PdfContentReader(content, new PdfDiagnostics());

        while (reader.Read())
        {
            var operands = new PdfObject[reader.Operands.Length];

            for (var i = 0; i < operands.Length; i++)
            {
                operands[i] = reader.ToObject(reader.Operands[i]);
            }

            switch (Encoding.Latin1.GetString(reader.Operator))
            {
                case "q":
                    saved.Push((matrix, opacity));
                    break;
                case "Q":
                    // The wrapper's own was saved by the stream before.
                    (matrix, opacity) = saved.TryPop(out var before) ? before : (matrix, opacity);
                    break;
                case "cm":
                    matrix = Matrix(operands).Then(matrix);
                    break;
                case "gs":
                    var state = resources.Get(PdfName.Get("ExtGState")).AsDictionary()!.Get((PdfName)operands[0]).AsDictionary()!;
                    state.Get(PdfName.Get("CA"))!.AsNumber().Should().Be(state.Get(PdfName.Get("ca"))!.AsNumber());
                    opacity *= state.Get(PdfName.Get("ca"))!.AsNumber()!.Value;
                    break;
                case "re":
                    var (x, y, width, height) = (Number(operands[0]), Number(operands[1]), Number(operands[2]), Number(operands[3]));
                    shapes.Add(new DrawnShape(matrix.Apply(x, y), matrix.Apply(x + width, y), matrix.Apply(x, y + height), opacity, forms));
                    break;
                case "Do":
                    var named = resources.Get(PdfName.XObject).AsDictionary()!.GetRaw((PdfName)operands[0]).Should().BeOfType<PdfReference>().Subject;
                    var drawn = named.Resolve().Should().BeOfType<PdfStream>().Subject;

                    var own = drawn.Dictionary.Get(PdfName.Get("Matrix")).AsArray() is { } placed ? Matrix([.. placed]) : ContentMatrix.Identity;
                    shapes.AddRange(Of(drawn.Decode(), drawn.Dictionary.Get(PdfName.Resources).AsDictionary() ?? new PdfDictionary(0), own.Then(matrix), opacity, [.. forms, named.Id]));
                    break;
            }
        }

        return shapes;
    }

    private static ContentMatrix Matrix(PdfObject[] values) =>
        new(Number(values[0]), Number(values[1]), Number(values[2]), Number(values[3]), Number(values[4]), Number(values[5]));

    private static double Number(PdfObject value) => value.AsNumber()!.Value;
}
