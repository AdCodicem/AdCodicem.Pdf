using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>When two outline targets are one (<see cref="PdfOtherTarget"/>, <see cref="PdfNamedDestinationTarget"/>).</summary>
public class OutlineTargetTests
{
    [Fact]
    public void An_action_of_another_kind_is_equal_to_itself_alone_wherever_it_was_read()
    {
        var action = new PdfDictionary();
        var target = new PdfOtherTarget(action);
        var again = new PdfOtherTarget(action) { Document = new object(), Reference = new PdfReference(new PdfObjectId(3, 0)) };

        again.Should().Be(target);
        again.GetHashCode().Should().Be(target.GetHashCode());
        target.Should().NotBe(new PdfOtherTarget(new PdfDictionary()), "an action is compared as an object, never by what it holds");
        target.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_named_destination_is_equal_by_its_name_whatever_it_leads_to()
    {
        var found = new PdfNamedDestinationTarget("chapter") { Destination = new PdfDestination((PdfPageIndex)4) };
        var lacking = new PdfNamedDestinationTarget("chapter");

        found.Should().Be(lacking);
        found.GetHashCode().Should().Be(lacking.GetHashCode());
        found.Should().NotBe(new PdfNamedDestinationTarget("Chapter"));
        found.Equals(null).Should().BeFalse();
    }
}
