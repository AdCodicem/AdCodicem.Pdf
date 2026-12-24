using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a destination's page number, fit and operands are, each an object of its own or not (<see cref="DestinationOperands"/>):
/// what a document reaches only through its cost, or through another document read after it.
/// </summary>
public sealed class DestinationOperandsTests
{
    [Fact]
    public void What_is_neither_a_name_a_number_nor_null_is_not_held()
    {
        using var document = Open("[1 2 3]", "(a text)", "/Fit");
        var operands = new DestinationOperands();

        operands.Read(Reference(document, 90)).Should().BeNull();
        operands.Read(Reference(document, 91)).Should().BeNull();
        operands.Read(new PdfArray()).Should().BeNull();
        operands.Read(Reference(document, 92)).Should().BeSameAs(PdfName.Get("Fit"));
    }

    [Fact]
    public void Nothing_read_of_a_document_let_go_is_read_in_the_next()
    {
        using var first = Open("1", "92 0 R", "2");
        using var second = Open("3", "4", "5");
        var operands = new DestinationOperands();
        int[] numbers = [90, 91];

        numbers.Select(number => operands.Read(Reference(first, number)).AsNumber()).Should().Equal(1, 2);
        operands.Clear();

        numbers.Select(number => operands.Read(Reference(second, number)).AsNumber()).Should().Equal(3, 4);
    }

    /// <summary>Opens a document whose objects from 90 on are <paramref name="objects"/>.</summary>
    private static PdfDocument Open(params string[] objects) =>
        PdfSplitterTests.Document(1, "", [.. objects.Select((body, at) => (90 + at, body))]);

    private static PdfReference Reference(PdfDocument document, int number) => new(new PdfObjectId(number), document.Reader);
}
