using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <see cref="PdfPageIndex"/>, a page's index (ADR 65): never negative, an <see cref="int"/> where one is expected, the first
/// page by default.
/// </summary>
public class PageIndexTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void A_negative_index_is_refused_however_it_is_made(int index)
    {
        FluentActions.Invoking(() => PdfPageIndex.Create(index)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => (PdfPageIndex)index).Should().Throw<ValueObjectException>();
        PdfPageIndex.TryCreate(index, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void An_index_is_the_number_it_was_made_from(int index)
    {
        int converted = (PdfPageIndex)index;

        converted.Should().Be(index);
        PdfPageIndex.Create(index).Value.Should().Be(index);
    }

    [Fact]
    public void The_default_index_is_the_first_page()
    {
        default(PdfPageIndex).Should().Be((PdfPageIndex)0);
        PdfPageIndex.From(null).Should().BeNull();
        PdfPageIndex.From(3).Should().Be((PdfPageIndex)3);
    }
}
