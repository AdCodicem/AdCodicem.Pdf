using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's open parameters of an address (#1116; RFC 8118, section 3), read and written.</summary>
public class PdfOpenParametersTests
{
    [Fact]
    public void What_is_written_reads_back_the_same()
    {
        foreach (var (parameters, text) in new[]
        {
            (new PdfOpenParameters { Page = (PdfPageIndex)2 }, "page=3"),
            (new PdfOpenParameters { Page = (PdfPageIndex)(int.MaxValue - 1) }, "page=2147483647"),
            (new PdfOpenParameters { NamedDestination = "pièce 1 & suite" }, "nameddest=pi%C3%A8ce%201%20%26%20suite"),
            (new PdfOpenParameters { NamedDestination = "a", Page = (PdfPageIndex)0, View = PdfOpenView.Magnified(1.5) }, "nameddest=a&page=1&zoom=150"),
            (new PdfOpenParameters { View = PdfOpenView.Magnified(0.5, 36, -72.25) }, "zoom=50,36,-72.25"),
            (new PdfOpenParameters { View = PdfOpenView.Fitted(PdfDestinationFit.FitB) }, "view=FitB"),
            (new PdfOpenParameters { View = PdfOpenView.Fitted(PdfDestinationFit.FitBV, 12) }, "view=FitBV,12"),
            (new PdfOpenParameters { View = PdfOpenView.Fitted(PdfDestinationFit.FitH) }, "view=FitH"),
            (new PdfOpenParameters { View = PdfOpenView.Rectangle(0, 72, 200, 1e8) }, "viewrect=0,72,200,100000000"),
            (PdfOpenParameters.None, string.Empty),
        })
        {
            parameters.Format().Should().Be(text);
            parameters.ToString().Should().Be(text);
            PdfOpenParameters.Parse(text).Should().Be(parameters);
            PdfOpenParameters.Parse("#" + text).Should().Be(parameters);
        }
    }

    [Theory]
    [InlineData("PAGE=2&page=3", "page=3")]
    [InlineData("page=2&page=0&page=-1&page=+4&page=x&page=99999999999", "page=2")]
    [InlineData("page=2#zoom=100", "page=2&zoom=100")]
    [InlineData("nameddest=a&nameddest=&nameddest=b", "nameddest=b")]
    [InlineData("zoom=100&view=Fit&zoom=0&zoom=1,2&zoom=1,2,3,4&zoom=1e3&zoom=&zoom=NaN", "view=Fit")]
    [InlineData("view=Fit,3", "view=Fit")]
    [InlineData("view=FitH,x", "view=FitH")]
    [InlineData("view=FitH,&view=XYZ,1,2,3&view=FitR,1,2,3,4&view=Fitting&view=fit", "view=FitH")]
    [InlineData("viewrect=1,2,3,4&viewrect=1,2,3&viewrect=1,2,0,4&viewrect=1,2,3,-4&viewrect=1,2,3,4,5", "viewrect=1,2,3,4")]
    [InlineData("toolbar=0&search=%22a%22&page=2&highlight=1,2,3,4&&page", "page=2")]
    [InlineData("page=2&ef=annex.pdf&page=5", "page=2")]
    [InlineData("chapter%201", "nameddest=chapter%201")]
    [InlineData("##", "")]
    public void The_last_of_each_kind_stands_and_what_is_malformed_or_says_something_else_is_passed_over(string fragment, string read) =>
        PdfOpenParameters.Parse(fragment).Format().Should().Be(read);

    [Fact]
    public void What_no_address_says_is_refused()
    {
        foreach (var refused in new Action[]
        {
            () => PdfOpenView.Magnified(1, double.NaN, 0),
            () => PdfOpenView.Magnified(1, 0, double.NaN),
            () => PdfOpenView.Fitted(PdfDestinationFit.XYZ),
            () => PdfOpenView.Fitted(PdfDestinationFit.FitR),
            () => PdfOpenView.Fitted(default),
            () => PdfOpenView.Fitted(PdfDestinationFit.Fit, 1),
            () => PdfOpenView.Fitted(PdfDestinationFit.FitH, double.NaN),
            () => PdfOpenView.Rectangle(0, 0, 0, 1),
            () => PdfOpenView.Rectangle(0, 0, 1, -1),
            () => PdfOpenView.Rectangle(double.NaN, 0, 1, 1),
            () => _ = new PdfOpenParameters { NamedDestination = "" },
            () => PdfOpenParameters.Parse(null!),
        })
        {
            refused.Should().Throw<ArgumentException>();
        }

        FluentActions.Invoking(() => PdfOpenView.Magnified(0)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfOpenView.Magnified(double.PositiveInfinity, 0, 0)).Should().Throw<ValueObjectException>();
    }
}
