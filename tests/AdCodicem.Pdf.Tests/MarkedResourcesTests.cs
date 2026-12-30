using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a page keeps of its resources once its marks go: those its record says, or those it has now where another changed them.</summary>
public sealed class MarkedResourcesTests
{
    private const string Had = "<< /ProcSet [/PDF] /XObject << /X1 11 0 R >> >>";
    private const string Named = "<< /XObject << /AdcX1 12 0 R >> >>";
    private const string Now = "<< /ProcSet [/PDF] /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>";

    [Theory]
    [InlineData(Had, Named, Now)]
    [InlineData("<< /ProcSet 13 0 R >>", Named, "<< /ProcSet 13 0 R /XObject << /AdcX1 12 0 R >> >>")]
    [InlineData("<< /ProcSet 13 0 R >>", Named, "<< /ProcSet [/PDF] /XObject << /AdcX1 12 0 R >> >>")]
    [InlineData("<< /XObject 14 0 R >>", Named, "<< /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>")]
    public void Resources_as_the_library_left_them_are_those_of_the_record(string had, string named, string now)
    {
        var record = Record(had, named);
        new MarkedResources(static _ => { }).Of(Parsed(now), record).Should().BeSameAs(record);
    }

    [Theory]
    [InlineData("a category removed", "<< /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>", "/XObject")]
    [InlineData("the marks' category removed", "<< /ProcSet [/PDF] >>", "/ProcSet")]
    [InlineData("a value changed", "<< /ProcSet [/Text] /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>", "/ProcSet /XObject")]
    [InlineData("a value replaced by another object", "<< /ProcSet 15 0 R /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>", "/ProcSet /XObject")]
    [InlineData("a category added", "<< /ProcSet [/PDF] /Font << >> /XObject << /X1 11 0 R /AdcX1 12 0 R >> >>", "/ProcSet /Font /XObject")]
    [InlineData("a name added", "<< /ProcSet [/PDF] /XObject << /X1 11 0 R /X2 11 0 R /AdcX1 12 0 R >> >>", "/ProcSet /XObject")]
    [InlineData("a name changed", "<< /ProcSet [/PDF] /XObject << /X1 13 0 R /AdcX1 12 0 R >> >>", "/ProcSet /XObject")]
    [InlineData("a name of the marks changed", "<< /ProcSet [/PDF] /XObject << /X1 11 0 R /AdcX1 13 0 R >> >>", "/ProcSet /XObject")]
    [InlineData("a name in the place of the marks'", "<< /ProcSet [/PDF] /XObject << /X1 11 0 R /X2 12 0 R >> >>", "/ProcSet /XObject")]
    public void Resources_changed_since_are_those_the_page_has_but_for_the_marks(string change, string now, string keys)
    {
        var record = Record(Had, Named) with { IsInherited = true };
        var left = new MarkedResources(static _ => { }).Of(Parsed(now), record);

        left.Should().NotBeSameAs(record, change);
        left.IsInherited.Should().BeFalse();
        var resources = (PdfDictionary)left.Resources!;
        string.Join(' ', resources.Select(entry => $"/{entry.Key.Value}")).Should().Be(keys);
        (resources.Get(PdfName.XObject) as PdfDictionary)?.ContainsKey(PdfName.Get("AdcX1")).Should().BeFalse();
    }

    [Theory]
    [InlineData("<< /ProcSet 13 0 R >>")]
    [InlineData("<< /ProcSet 15 0 R /XObject << /AdcX1 12 0 R >> >>")]
    public void Resources_without_the_marks_or_of_another_object_are_changed(string now)
    {
        var record = Record("<< /ProcSet 13 0 R >>", Named) with { IsInherited = true };
        var left = new MarkedResources(static _ => { }).Of(Parsed(now), record);

        left.IsInherited.Should().BeFalse();
        ((PdfDictionary)left.Resources!).Select(entry => entry.Key).Should().Equal(PdfName.Get("ProcSet"));
    }

    /// <summary>Data of two streams is not read to know whether they are one.</summary>
    [Fact]
    public void Two_streams_are_never_the_same()
    {
        var had = new PdfDictionary();
        had.Set(PdfName.Get("Odd"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("a"u8.ToArray())));
        var now = Parsed(Named).Clone();
        now.Set(PdfName.Get("Odd"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("a"u8.ToArray())));
        var record = Record(Had, Named) with { Resources = had };

        new MarkedResources(static _ => { }).Of(now, record).Should().NotBeSameAs(record);
    }

    /// <summary>A category may hold another without being the same: one answer is not given for the other question.</summary>
    [Fact]
    public void What_was_compared_is_remembered_by_what_was_asked()
    {
        var all = Parsed("<< /X1 11 0 R /AdcX1 12 0 R >>");
        var some = Parsed("<< /X1 11 0 R >>");
        var resources = new MarkedResources(static _ => { });
        var holds = Record(Had, Named) with { Resources = Of(some) };
        resources.Of(Of(all), holds).Should().BeSameAs(holds);

        var other = Record(Had, "<< /Font << /AdcF1 12 0 R >> >>") with { Resources = Of(some) };
        var now = Of(all);
        now.Set(PdfName.Font, Parsed("<< /AdcF1 12 0 R >>"));
        resources.Of(now, other).Should().NotBeSameAs(other);
    }

    /// <summary>Pages follow each other with the same resources; a file of many others would fill the memory.</summary>
    [Fact]
    public void Only_the_last_compared_are_remembered()
    {
        var weighed = 0L;
        var resources = new MarkedResources(size => weighed += size);
        var pages = Enumerable.Range(0, 9).Select(static page => Of(Parsed($"<< /X1 {20 + page} 0 R /AdcX1 12 0 R >>"))).ToArray();
        var had = Parsed("<< /X1 11 0 R >>");
        var record = Record(Had, Named) with { Resources = Of(had) };

        long Weigh(int page)
        {
            weighed = 0;
            _ = resources.Of(pages[page], record);
            return weighed;
        }

        var whole = Weigh(0);
        whole.Should().Be(16 + PageResources.WeightOf(had) + 32);
        Weigh(0).Should().Be(16, "what was compared, and what was left, are known");

        for (var page = 1; page < 9; page++)
        {
            Weigh(page).Should().Be(whole);
        }

        Weigh(8).Should().Be(16);
        Weigh(0).Should().Be(whole, "it was forgotten");
    }

    [Fact]
    public void A_category_is_left_without_the_names_of_the_marks_asked()
    {
        var category = Parsed("<< /X1 11 0 R /X2 11 0 R /AdcX1 12 0 R /AdcX2 12 0 R /AdcX3 12 0 R >>");
        var resources = new MarkedResources(static _ => { });

        Left("<< /AdcX1 12 0 R /AdcX2 12 0 R >>").Should().Equal("X1", "X2", "AdcX3");
        Left("<< /AdcX1 12 0 R >>").Should().Equal("X1", "X2", "AdcX2", "AdcX3");
        Left("<< /AdcX3 12 0 R >>").Should().Equal("X1", "X2", "AdcX1", "AdcX2");

        IEnumerable<string> Left(string names) =>
            ((PdfDictionary)((PdfDictionary)resources.Of(Of(category), Record("<< >>", $"<< /XObject {names} >>")).Resources!).GetRaw(PdfName.XObject)!).Select(entry => entry.Key.Value);
    }

    private static PdfDictionary Of(PdfDictionary category)
    {
        var resources = new PdfDictionary();
        resources.Set(PdfName.XObject, category);
        return resources;
    }

    private static PageMarks Record(string had, string named) =>
        new(null, Parsed(had), false, PageTransform.None, [new PageMarks.Mark((PdfMarkId)"first", PdfMarkDepth.Over, default, Parsed(named), IsSeparator: false, new PdfArray())]);

    private static readonly PdfDocument s_file = new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
        .WithObject(13, "[/PDF]")
        .WithObject(14, "<< /X1 11 0 R >>")
        .WithObject(15, "[/Text]")
        .BuildClassic(1));

    /// <summary>Gives a dictionary whose references are all of one file.</summary>
    private static PdfDictionary Parsed(string text)
    {
        using var written = new PdfReader().Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").WithObject(3, text).BuildClassic(1));
        return (PdfDictionary)Here(written.GetObject(new PdfObjectId(3))!);

        static PdfObject Here(PdfObject value) => value switch
        {
            PdfReference reference => s_file.ReferenceTo(reference.Id),
            PdfArray array => new PdfArray([.. array.Select(Here)]),
            PdfDictionary dictionary => dictionary.Aggregate(new PdfDictionary(), static (held, entry) =>
            {
                held.Set(entry.Key, Here(entry.Value));
                return held;
            }),
            _ => value,
        };
    }
}
