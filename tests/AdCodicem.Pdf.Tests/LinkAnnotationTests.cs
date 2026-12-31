using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>The links put on existing pages, and where those a file has lead.</summary>
public sealed class LinkAnnotationTests
{
    private const string Names = "/Names << /Dests << /Names [(chapter) [20 0 R /FitH 100] (lost) [99 0 R /Fit]] >> >>";

    private const string Rgb = "/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 43 0 R >>]";

    private static readonly PdfRectangle Line = new(20, 200, 120, 212);
    private static readonly PdfAnnotator Annotator = new();

    public static TheoryData<PdfLinkTarget, string, int> Targets => new()
    {
        { PdfLinkTarget.ToPage((PdfPageIndex)1), "Page 2", 14 },
        { PdfLinkTarget.ToPage(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.XYZ, Top = 120 }), "Page 1", 14 },
        { new PdfNamedDestinationTarget("chapter") { Destination = new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.FitH, Top = 100 } }, "chapter", 14 },
        { PdfLinkTarget.ToNamedDestination("later"), "later", 14 },
        { PdfLinkTarget.ToRemote("pièces/12.pdf", "annexe"), "pièces/12.pdf", 14 },
        { PdfLinkTarget.ToEmbedded("lease.pdf", new PdfDestination((PdfPageIndex)3)), "lease.pdf", 16 },
        { PdfLinkTarget.ToUri("https://example.com/a?b=c"), "https://example.com/a?b=c", 14 },
    };

    [Theory]
    [MemberData(nameof(Targets))]
    public void A_link_leads_where_it_is_told_and_says_so_in_a_tagged_document(PdfLinkTarget target, string said, int version)
    {
        foreach (var isTagged in (bool[])[false, true])
        {
            using var document = Open($"{Names} {(isTagged ? "/StructTreeRoot 40 0 R" : "")}", "", "");

            var added = Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, target)).Should().BeOfType<PdfLinkAnnotation>().Subject;

            added.Target.Should().Be(target);
            added.Area.Should().Be(Line);
            added.Quads.Should().BeEmpty();
            added.Contents.Should().Be(isTagged ? said : null);
            added.HasAppearance.Should().BeFalse();
            added.Color.Should().BeNull();
            added.Flags.Should().Be(PdfAnnotationFlags.Print);
            Dictionary(document, added).GetArray(PdfName.Get("Border"))!.Select(entry => entry.AsNumber()).Should().Equal(0, 0, 0);

            var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

            using (written)
            {
                written.Annotations.Should().ContainSingle().Which.Should().BeOfType<PdfLinkAnnotation>().Which.Target.Should().Be(target);
                written.Version!.Value.ToString().Should().Be($"1.{(isTagged && version < 15 ? 15 : version) % 10}", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"tagged: {isTagged}"));
            }
        }
    }

    [Fact]
    public void A_link_over_lines_has_their_quads_and_its_frame()
    {
        using var document = Open("", "");
        PdfQuad[] quads = [new(Line), new(new PdfRectangle(20, 186, 60, 198))];

        var added = (PdfLinkAnnotation)Annotator.Add(document, (PdfPageIndex)0, PdfLink.Over(quads, PdfLinkTarget.ToPage((PdfPageIndex)0), link => link.Framed(1.5, new PdfRgbColor(0, 0, 1)).Saying("See above")));

        added.Quads.Should().Equal(quads);
        added.Area.Should().Be(new PdfRectangle(20, 186, 120, 212));
        added.Color.Should().Be(new PdfRgbColor(0, 0, 1));
        added.Contents.Should().Be("See above");
        Dictionary(document, added).GetArray(PdfName.Get("Border"))!.Select(entry => entry.AsNumber()).Should().Equal(0, 0, 1.5);
        Dictionary(document, added).GetArray(PdfName.Get("QuadPoints"))!.Select(entry => entry.AsNumber())
            .Should().Equal(20, 212, 120, 212, 20, 200, 120, 200, 20, 198, 60, 198, 20, 186, 60, 186);
        using var output = new MemoryStream();
        document.Save(output);
        Encoding.ASCII.GetString(output.ToArray(), 0, 8).Should().Be("%PDF-1.6");
    }

    /// <summary>pdf.js reads no quad of an annotation where one goes past its rectangle, by however little.</summary>
    [Fact]
    public void No_quad_goes_past_the_rectangle_it_is_written_with()
    {
        using var document = Open("", "");
        PdfQuad[] quads = [new(new PdfRectangle(20.12346, 200.98764, 120.45674, 212.34563)), new(new PdfRectangle(20.12349, 186.00006, 60, 198))];
        var link = Annotator.Add(document, (PdfPageIndex)0, PdfLink.Over(quads, PdfLinkTarget.ToPage((PdfPageIndex)0)));
        var highlight = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(quads));

        foreach (var added in (PdfAnnotation[])[link, highlight])
        {
            Numbers(added, "Rect").Should().Equal(20.1234, 186, 120.4568, 212.3457);
            Numbers(added, "QuadPoints").Should().Equal(
                20.1235, 212.3456, 120.4567, 212.3456, 20.1235, 200.9876, 120.4567, 200.9876, 20.1235, 198, 60, 198, 20.1235, 186.0001, 60, 186.0001);
        }

        // A viewer brings the box of what is drawn to the rectangle, which moves nothing where they are the same.
        ((PdfStream)Dictionary(document, highlight).GetDictionary(PdfName.Get("AP"))!.Get(PdfName.Get("N"))!).Dictionary.GetArray(PdfName.Get("BBox"))!
            .Select(static entry => entry.AsNumber()!.Value).Should().Equal(Numbers(highlight, "Rect"));

        IEnumerable<double> Numbers(PdfAnnotation added, string key) => Dictionary(document, added).GetArray(PdfName.Get(key))!.Select(static entry => entry.AsNumber()!.Value);
    }

    [Fact]
    public void An_action_the_document_runs_is_run_by_another_link_and_no_other_document_s_is()
    {
        const string script = "<< /Subtype /Link /Rect [0 0 1 1] /A << /S /JavaScript /JS 41 0 R >> >>";
        using var document = Open("/StructTreeRoot 40 0 R", file => file.WithObject(41, "(app.beep)").WithObject(42, "<< /S /Named /N /Print >>"), $"/Annots [{script} << /Subtype /Link /A 42 0 R >>]");
        using var other = Open("", $"/Annots [{script}]");
        var read = document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target).ToList();
        read.Should().AllBeOfType<PdfOtherTarget>();

        var added = read.ConvertAll(target => (PdfLinkAnnotation)Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, target!)));

        added[0].Contents.Should().Be("Link");
        added[0].Target.Should().BeOfType<PdfOtherTarget>().Which.Action.GetName(PdfName.Get("S"))!.Value.Should().Be("JavaScript");
        ((PdfReference)Dictionary(document, added[1]).GetRaw(PdfName.Get("A"))!).Id.Number.Should().Be(42);
        var foreign = ((PdfLinkAnnotation)other.Annotations.Single()).Target!;
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, foreign))).Should().Throw<ArgumentException>().WithMessage("*does not hold*");
        document.RemoveObject(new PdfObjectId(41, 0));
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, read[0]!))).Should().Throw<ArgumentException>();
    }

    /// <summary>A corner no reader holds is refused as the link is made, whichever its form and its corner, not as the document is saved.</summary>
    [Theory]
    [InlineData(1e39)]
    [InlineData(-1e39)]
    public void A_link_no_file_can_hold_is_refused(double far)
    {
        var target = PdfLinkTarget.ToPage((PdfPageIndex)0);
        PdfPoint[] corners = [new(10, 20), new(50, 20), new(10, 10), new(50, 10)];

        for (var i = 0; i < 8; i++)
        {
            PdfPoint[] moved = [.. corners];
            moved[i / 2] = i % 2 == 0 ? new(far, corners[i / 2].Y) : new(corners[i / 2].X, far);
            PdfQuad[] quads = [new(new PdfRectangle(10, 10, 50, 20)), new(moved[0], moved[1], moved[2], moved[3])];

            FluentActions.Invoking(() => PdfLink.Over(quads, target)).Should().Throw<ArgumentException>().WithParameterName("quads");
            FluentActions.Invoking(() => PdfLink.CreateBuilder(quads, target)).Should().Throw<ArgumentException>().WithParameterName("quads");
        }

        FluentActions.Invoking(() => PdfLink.In(new PdfRectangle(-1e39, 10, 50, 20), target)).Should().Throw<ArgumentException>().WithParameterName("area").WithMessage("The corner*reader holds*");
        FluentActions.Invoking(() => PdfLink.In(new PdfRectangle(10, -1e39, 50, 20), target)).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLink.In(new PdfRectangle(10, 10, 1e39, 20), target)).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLink.CreateBuilder(new PdfRectangle(10, 10, 50, 1e39), target)).Should().Throw<ArgumentException>().WithParameterName("area");
        PdfLink.In(new PdfRectangle(-3.4e38, 10, 50, 3.4e38), target).Area.Top.Should().Be(3.4e38);
    }

    [Fact]
    public void What_is_no_link_is_refused()
    {
        using var document = Open("", "", "");
        var target = PdfLinkTarget.ToPage((PdfPageIndex)2);

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, target))).Should().Throw<ArgumentException>().WithMessage("The link leads to page 2, counted from 0, and the document has 2 pages.*");
        document.Changes.Should().BeNull();
        FluentActions.Invoking(() => PdfLink.In(Line, null!)).Should().Throw<ArgumentNullException>().WithParameterName("target");
        FluentActions.Invoking(() => PdfLink.In(new PdfRectangle(1, 1, 1, 2), target)).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLink.In(Line, target, null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfLink.Over([], target)).Should().Throw<ArgumentException>().WithParameterName("quads");
        FluentActions.Invoking(() => PdfLink.Over(null!, target)).Should().Throw<ArgumentNullException>().WithParameterName("quads");
        FluentActions.Invoking(() => PdfLink.Over([new PdfQuad(Line)], target, null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => new PdfLinkFrame((PdfLength)1, null!)).Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => PdfLink.In(Line, target, link => link.Framed(0, new PdfGrayColor(0)))).Should().Throw<ValueObjectException>();

        PdfLink.Over([new PdfQuad(Line)], target).Should().Be(PdfLink.Over([new PdfQuad(Line)], target)).And.NotBe(PdfLink.In(Line, target));
        PdfLink.In(Line, target, link => link.Saying("a").Unframed()).Contents.Should().Be("a");
    }

    [Theory]
    [InlineData("/Dest [20 0 R /Fit]", "PdfPageTarget")]
    [InlineData("/Dest (chapter) /A << /S /URI /URI (x:y) >>", "PdfNamedDestinationTarget")]
    [InlineData("/A << /S /GoTo /D (chapter) >>", "PdfNamedDestinationTarget")]
    [InlineData("/A 41 0 R", "PdfUriTarget")]
    [InlineData("/A << /S /Launch /F (a.exe) >>", "PdfOtherTarget")]
    [InlineData("/Dest [99 0 R /Fit]", null)]
    [InlineData("/A 3", null)]
    [InlineData("", null)]
    public void Where_a_link_of_a_file_leads_is_read_as_an_outline_item_s_is(string entries, string? kind)
    {
        using var document = Open(
            $"{Names} /Outlines 43 0 R", file => file.WithObject(41, "<< /S /URI /URI (https://example.com/) >>")
                .WithObject(43, "<< /First 44 0 R /Last 44 0 R >>").WithObject(44, $"<< /Title (a) /Parent 43 0 R {entries} >>"),
            $"/Annots [<< /Subtype /Link /Rect [0 0 1 1] {entries} >>]", "");

        var target = document.Annotations.Should().ContainSingle().Which.Should().BeOfType<PdfLinkAnnotation>().Subject.Target;

        target?.GetType().Name.Should().Be(kind);

        if (kind != "PdfOtherTarget")
        {
            target.Should().Be(document.Outline.Items[0].Target);
        }
    }

    [Fact]
    public void Links_of_many_addresses_are_read_without_holding_them_all()
    {
        // Each of 300 addresses of 800 characters is an object two links share, under a limit of 100,000 characters.
        using var document = OfLinks(600, 300, at => $"<< /S /URI /URI (x:{at:D4}{new string('a', 800)}) >>", throws: true);

        string[] addresses = [.. document.Annotations.Cast<PdfLinkAnnotation>().Select(link => ((PdfUriTarget)link.Target!).Uri)];

        addresses.Select(address => address[2..6]).Should().Equal(Enumerable.Range(0, 600).Select(at => $"{at % 300:D4}"));
        Enumerable.Range(0, 300).Should().NotContain(at => ReferenceEquals(addresses[at], addresses[at + 300]), "an address read long ago was let go, and is read again");
    }

    [Fact]
    public void Long_addresses_that_links_share_are_not_read_again_past_the_limit()
    {
        // Seven of 30,000 characters, counted as bytes and as text, cycled through: two pass the limit of 100,000.
        using var document = OfLinks(400, 8, at => $"<< /S /URI /URI (x:{at:D4}{new string('a', at == 7 ? 10 : 30_000)}) >>", throws: false);

        var targets = document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target).ToList();

        targets.Take(2).Should().AllBeOfType<PdfUriTarget>();
        targets.Skip(2).Where((_, at) => (at + 2) % 8 != 7).Should().OnlyContain(target => target == null);
        targets.Where((_, at) => at % 8 == 7).Should().HaveCount(50).And.AllBeOfType<PdfUriTarget>("a short one costs no more than its link");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline).Which.Message.Should().Contain("links");

        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = document.Annotations.Count();
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(5_000_000, "350 addresses would take 21 MB");

        var address = $"https://example.com/{new string('b', 5_000)}";
        ((PdfLinkAnnotation)Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToUri(address)))).Target.Should().Be(PdfLinkTarget.ToUri(address), "the caller gave it");
        document.Annotations.Cast<PdfLinkAnnotation>().Last().Target.Should().BeNull("one its link holds is no shorter");
    }

    [Fact]
    public void Long_addresses_past_the_limit_throw_where_the_caller_asks_for_it()
    {
        using var document = OfLinks(8, 8, at => $"<< /S /URI /URI (x:{at:D4}{new string('a', 30_000)}) >>", throws: true);

        FluentActions.Invoking(() => document.Annotations.Count()).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => document.Annotations.Count()).Should().Throw<PdfLimitExceededException>("a link without its target is never given in silence");
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToUri(new string('b', 200_000))))).Should().NotThrow();
    }

    [Theory]
    [InlineData("100 0 R", 20_000)]
    [InlineData("<< /Subtype /Link /A << /S /URI /URI 101 0 R >> >>", 60_000)]
    public void A_long_link_leads_there_however_often_it_is_read(string link, int limit)
    {
        var address = $"(x:{new string('a', 10_000)})";
        using var document = Open(
            "", file => file.WithObject(100, $"<< /Subtype /Link /A << /S /URI /URI {address} >> >>").WithObject(101, address),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = limit }, ThrowOnLimit = true }, $"/Annots [{link}]", $"/Annots [{link}]");

        var targets = Enumerable.Range(0, 10).SelectMany(_ => document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target)).ToList();

        targets.Should().HaveCount(20).And.AllBeOfType<PdfUriTarget>();
    }

    // Past the limit, by a first link of 120,000 characters, each says where it leads by what is read again for each of 14 pages: at once, by an
    // object, by an object of its own that leads to one all share, and behind a /Dest that is null.
    [Theory]
    [InlineData("/A << /S /URI /URI (x:LONG) >>")]
    [InlineData("/A << /S /URI /URI 4001 0 R >>")]
    [InlineData("/A 4002 0 R")]
    [InlineData("/Dest 4999 0 R /A << /S /URI /URI (x:LONG) >>")]
    [InlineData("/Dest [ARRAY]")]
    [InlineData("/Dest [NESTED]")]
    [InlineData("/A << /S /URI KEYS >>")]
    [InlineData("/Dest (LONG)")]
    [InlineData("/Dest OWN 0 R")]
    public void Past_the_limit_nothing_long_is_read_again(string leads)
    {
        const int Pages = 14;
        const int Length = 1_000_000;
        var text = new string('a', Length);
        var array = string.Join(' ', Enumerable.Repeat("0", Length));
        var nested = string.Concat(Enumerable.Repeat("[]", 100_000));
        var keys = string.Concat(Enumerable.Range(0, 100_000).Select(at => $"/K{at}[]"));
        using var document = Open(
            "",
            file =>
            {
                _ = file
                    .WithObject(4000, $"<< /Subtype /Link {leads.Replace("LONG", text, StringComparison.Ordinal).Replace("ARRAY", array, StringComparison.Ordinal).Replace("NESTED", nested, StringComparison.Ordinal).Replace("KEYS", keys, StringComparison.Ordinal)} >>")
                    .WithObject(4001, $"(x:{text})").WithObject(4002, $"<< /S /URI /URI (x:{text}) >>").WithObject(4003, $"[{array}]");

                for (var page = 0; page < Pages; page++)
                {
                    _ = file.WithObject(5_000 + page, "4003 0 R").WithObject(6_000 + page, $"<< /Subtype /Link /Dest {5_000 + page} 0 R >>");
                }
            },
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 100_000 } },
            [$"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 120_000)}) >> >>]", "", "", "", // the fourth page's object is the structure's root
                .. Enumerable.Range(0, Pages).Select(page => leads.Contains("OWN", StringComparison.Ordinal) ? $"/Annots [{6_000 + page} 0 R]" : "/Annots [4000 0 R]")]);
        _ = document.Annotations.Take(3).Count();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var targets = document.Annotations.Cast<PdfLinkAnnotation>().Skip(1).Select(link => link.Target).ToList();

        targets.Should().HaveCount(Pages).And.OnlyContain(target => target == null);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(10_000_000, "one address of these takes 2 MB, 14 of them 28 MB");
    }

    [Fact]
    public void Past_the_limit_what_a_link_left_out_shares_is_still_read_for_another()
    {
        using var document = Open(
            "", file => file.WithObject(101, $"({new string('f', 1_800)})"),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } },
            $"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> << /Subtype /Link /A << /S /GoToR /X ({new string('x', 3_000)}) /F 101 0 R /D [0 /Fit] >> >> << /Subtype /Link /A << /S /GoToR /F 101 0 R /D [0 /Fit] >> >>]");

        document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target is null).Should().Equal(false, true, false);
    }

    [Fact]
    public void Past_the_limit_a_link_long_by_the_last_it_says_has_no_target_either()
    {
        using var document = Open(
            "", file => file.WithObject(101, $"(x:{new string('a', 3_000)})"),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } },
            $"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> << /Subtype /Link /A << /S /URI /URI 101 0 R >> >>]");

        document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target is null).Should().Equal(false, true);
    }

    // What a link holds is weighed at 16 for each value, beside the characters of its keys, its names and its strings, and of its texts once read.
    [Theory]
    [InlineData("<< /S /URI /URI (x:TEXT) >>", 4_039, true)] // 55, and the address.
    [InlineData("<< /S /URI /URI (x:TEXT) >>", 4_040, false)]
    [InlineData("<< /S /URI /URI 101 0 R >>", 2_038, true)] // 16, and the address twice.
    [InlineData("<< /S /URI /URI 101 0 R >>", 2_039, false)]
    public void Past_the_limit_a_link_is_read_that_holds_as_much_as_a_short_one_may(string action, int length, bool isRead)
    {
        var text = new string('a', length);
        using var document = PastTheLimit(file => file.WithObject(101, $"(x:{text})"), $"<< /Subtype /Link /A {action.Replace("TEXT", text, StringComparison.Ordinal)} >>");

        (document.Annotations.Cast<PdfLinkAnnotation>().Last().Target is not null).Should().Be(isRead);
    }

    [Fact]
    public void Short_links_are_not_counted_among_the_long()
    {
        using var document = Open(
            "", file => Enumerable.Range(0, 6).ToList().ForEach(at => file.WithObject(101 + at, $"(x:{at}{new string('a', 2_037)})")),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 10_000 } },
            $"/Annots [{string.Join(' ', Enumerable.Range(0, 6).Select(at => $"<< /Subtype /Link /A << /S /URI /URI {101 + at} 0 R >> >>"))}]");

        document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target).Should().HaveCount(6).And.AllBeOfType<PdfUriTarget>();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Theory]
    [InlineData(20_000, false, true)]
    [InlineData(19_999, true, false)]
    public void Long_links_may_hold_as_much_as_the_limit(int limit, bool isPassedByTheFirst, bool isSecondRead)
    {
        using var document = Open(
            "", static _ => { }, new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = limit } },
            $"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('a', 19_998)}) >> >> << /Subtype /Link /A << /S /URI /URI (x:{new string('b', 5_000)}) >> >> << /Subtype /Link /A << /S /URI /URI (x:{new string('c', 5_000)}) >> >>]");

        _ = document.Annotations.First();
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline).Should().Be(isPassedByTheFirst);
        document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target is not null).Should().Equal(true, isSecondRead, false);
    }

    [Fact]
    public void Past_the_limit_what_a_link_left_out_read_in_part_is_read_whole_for_another()
    {
        const string Leads = "/S /GoToR /F 101 0 R /D [0 /Fit]";
        using var document = PastTheLimit(
            file => file.WithObject(101, "<< /Type /Filespec /UF 102 0 R >>").WithObject(102, $"({new string('f', 1_800)})"),
            $"<< /Subtype /Link /A << {Leads} /X ({new string('x', 3_000)}) >> >>", $"<< /Subtype /Link /A << {Leads} >> >>");

        document.Annotations.Cast<PdfLinkAnnotation>().Skip(1).Select(link => link.Target?.GetType()).Should().Equal(null, typeof(PdfRemoteTarget));
    }

    [Fact]
    public void Past_the_limit_an_action_as_long_as_a_short_link_leads_another_link()
    {
        using var document = PastTheLimit(
            file => file.WithObject(103, $"<< /S /Launch /P ({new string('p', 4_040)}) >>"), // 56, and what it is padded with.
            $"<< /Subtype /Link /Dest 103 0 R /A << /X ({new string('x', 3_000)}) >> >>", "<< /Subtype /Link /A 103 0 R >>");

        document.Annotations.Cast<PdfLinkAnnotation>().Skip(1).Select(link => link.Target?.GetType()).Should().Equal(null, typeof(PdfOtherTarget));
    }

    [Fact]
    public void Past_the_limit_a_link_added_leads_where_the_long_action_it_is_given_does()
    {
        using var document = Open(
            "/Outlines 43 0 R", file => file.WithObject(43, "<< /First 44 0 R /Last 44 0 R >>").WithObject(44, "<< /Title (a) /Parent 43 0 R /A 103 0 R >>")
                .WithObject(103, $"<< /S /Launch /F (a.exe) /X ({new string('x', 5_000)}) >>"),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } },
            $"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> << /Subtype /Link /A 103 0 R >>]");
        var target = document.Outline.Items[0].Target!;
        document.Annotations.Cast<PdfLinkAnnotation>().Last().Target.Should().BeNull();

        ((PdfLinkAnnotation)Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, target))).Target.Should().BeOfType<PdfOtherTarget>();
    }

    [Fact]
    public void Past_the_limit_what_names_the_destinations_is_weighed_whole()
    {
        var names = string.Join(' ', Enumerable.Range(0, 400).Select(at => $"(name{at:D4}) [20 0 R /Fit]"));
        using var document = PastTheLimit(
            file => file.WithObject(104, "<< /Names [(first) [20 0 R /Fit]] >>").WithObject(105, $"<< /Names [{names}] >>"),
            "<< /Subtype /Link /Dest (name0100) >>");

        document.Annotations.Cast<PdfLinkAnnotation>().Last().Target.Should().BeOfType<PdfNamedDestinationTarget>().Which.Destination.Should().BeNull();
    }

    [Fact]
    public void Past_the_limit_long_values_the_reader_let_go_are_not_parsed_again()
    {
        const int Values = 100;
        using var document = Open(
            "", file => Enumerable.Range(0, Values).ToList().ForEach(at => file.WithObject(1_000 + at, $"(x:{new string('a', 100_000)})")),
            new PdfReaderOptions { ObjectCacheCapacity = 0, Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } },
            $"/Annots [{string.Join(' ', Enumerable.Range(0, 10 * Values).Select(at => $"<< /Subtype /Link /A << /S /URI /URI {1_000 + (at % Values)} 0 R >> >>"))}]");
        _ = document.Annotations.Take(Values).Count();
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Annotations.Cast<PdfLinkAnnotation>().Skip(1).Should().OnlyContain(link => link.Target == null);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(30_000_000, "the values take 10 MB to parse once, 100 MB ten times");
    }

    [Fact]
    public void What_was_let_go_leaves_room_for_what_comes_next()
    {
        // Fifty addresses pass the limit, and the two links after them share one.
        using var document = Open(
            "", file => Enumerable.Range(0, 51).ToList().ForEach(at => file.WithObject(101 + at, $"(x:{new string('a', 1_500)})")),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 100_000 } },
            $"/Annots [{string.Join(' ', Enumerable.Range(0, 52).Select(at => $"<< /Subtype /Link /A << /S /URI /URI {101 + Math.Min(at, 50)} 0 R >> >>"))}]");

        string[] addresses = [.. document.Annotations.Cast<PdfLinkAnnotation>().Select(link => ((PdfUriTarget)link.Target!).Uri)];

        addresses[51].Should().BeSameAs(addresses[50]);
    }

    [Fact]
    public void An_address_that_holds_as_much_as_the_limit_is_kept_for_the_next_link()
    {
        // 55 for the action, and the address twice.
        using var document = Open(
            "", file => file.WithObject(101, $"<< /S /URI /URI (x:{new string('a', 9_998)}) >>"),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 20_055 } }, "/Annots [<< /Subtype /Link /A 101 0 R >> << /Subtype /Link /A 101 0 R >>]");

        document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target).Should().HaveCount(2).And.AllBeOfType<PdfUriTarget>();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void Past_the_limit_names_read_by_the_source_while_a_link_is_read_do_not_leave_the_link_out()
    {
        var names = string.Join(' ', Enumerable.Range(0, 400).Select(at => $"/name{at:D4} [20 0 R /Fit]"));
        var far = $"({new string('z', 3_000_000)})";
        var file = ImposedDocument.Of(
            [$"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> << /Subtype /Link /A << /S /GoTo /D 5001 0 R >> >>]", "/Annots [<< /Subtype /Link /Dest (name0100) >>]"],
            $"/Dests << {names} >>", more => more.WithObject(5_000, far).WithObject(5_001, "[20 0 R /Fit]").WithObject(5_002, far));
        var source = new CallingSource(file, file.AsSpan().IndexOf("\n5001 0 obj"u8));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } }).Open(source, true);
        _ = document.Pages.Select(page => page.Dictionary).ToList();
        PdfAnnotation? within = null;
        source.Call = () => within = document.Annotations.OnPage((PdfPageIndex)1).Single();

        var links = document.Annotations.OnPage((PdfPageIndex)0).Cast<PdfLinkAnnotation>().ToList();

        within.Should().NotBeNull();
        links[1].Target.Should().BeOfType<PdfPageTarget>();
    }

    /// <summary>A file whose reading at a place calls the caller, once.</summary>
    private sealed class CallingSource(byte[] file, long at) : PdfFileSource
    {
        public Action? Call { get; set; }

        public override long Length => file.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (Call is { } call && offset <= at && at < offset + buffer.Length)
            {
                Call = null;
                call();
            }

            var read = (int)Math.Clamp(file.Length - offset, 0, buffer.Length);
            file.AsSpan((int)offset, read).CopyTo(buffer);
            return read;
        }
    }

    /// <summary>Gives a document whose first link passes a limit of 30,000 characters by itself, and that has <paramref name="links"/> after it.</summary>
    private static PdfDocument PastTheLimit(Action<TestPdfBuilder> more, params string[] links) =>
        Open(
            "/Names << /Dests << /Kids [104 0 R 105 0 R] >> >>", more, new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } },
            $"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> {string.Join(' ', links)}]", "");

    private static PdfDocument OfLinks(int links, int actions, Func<int, string> action, bool throws) =>
        Open(
            "", file =>
            {
                for (var i = 0; i < actions; i++)
                {
                    _ = file.WithObject(100 + i, action(i));
                }
            },
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 100_000 }, ThrowOnLimit = throws },
            $"/Annots [{string.Join(' ', Enumerable.Range(0, links).Select(at => $"<< /Subtype /Link /A {100 + (at % actions)} 0 R >>"))}]");

    [Theory]
    [InlineData("pdfaid:part=\"2\"", "/S /Launch", "ISO 19005-2, 6.5.1")]
    [InlineData("pdfaid:part=\"1\"", "/S /JavaScript", "ISO 19005-1, 6.6.1")]
    [InlineData("pdfaid:part=\"4\"", "/S /JavaScript", null)]
    [InlineData("pdfaid:part=\"1\"", "/S /GoToE", "ISO 19005-1, 6.6.1")]
    [InlineData("pdfaid:part=\"2\"", "/S /GoToE", null)]
    [InlineData("pdfaid:part=\"2\"", "/S /Named /N /Print", "ISO 19005-2, 6.5.1")]
    [InlineData("pdfaid:part=\"2\"", "/S /Named /N /NextPage", null)]
    [InlineData("pdfaid:part=\"2\"", "/S /Named /N /PrevPage", null)]
    [InlineData("pdfaid:part=\"2\"", "/S /Named /N /FirstPage", null)]
    [InlineData("pdfaid:part=\"2\"", "/S /Named /N /LastPage", null)]
    [InlineData("pdfaid:part=\"2\"", "/S /Thread", null)]
    [InlineData("pdfuaid:part=\"1\"", "/S /Launch", null)]
    public void A_link_that_runs_an_action_pdfa_forbids_breaks_its_claim(string claim, string action, string? clause)
    {
        using var document = Claiming(claim, $"/Annots [<< /Subtype /Link /A << {action} >> >>]");
        var target = document.Annotations.Cast<PdfLinkAnnotation>().Single().Target!;

        Judged(document, PdfLink.In(Line, target), clause);
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\"", "embedded", "", "ISO 19005-1, 6.6.1")]
    [InlineData("pdfaid:part=\"2\"", "embedded", "", null)]
    [InlineData("pdfaid:part=\"1\"", "framed", "", "ISO 19005-1, 6.2.3.3")]
    [InlineData("pdfaid:part=\"1\"", "framed", Rgb, null)]
    [InlineData("pdfaid:part=\"1\"", "gray", "/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 44 0 R >>]", "ISO 19005-1, 6.5.3")]
    [InlineData("pdfaid:part=\"2\"", "framed", "", "ISO 19005-2, 6.2.4.3")]
    [InlineData("pdfaid:part=\"2\"", "framed", Rgb, null)]
    [InlineData("pdfuaid:part=\"2\"", "page", "", "ISO 14289-2, 8.8")]
    [InlineData("pdfuaid:part=\"2\"", "uri", "", null)]
    [InlineData("pdfuaid:part=\"2\"", "uri", "/StructTreeRoot null", "ISO 14289-2, 8.9")]
    [InlineData("pdfuaid:part=\"2\"", "uri", "/Lang null", "ISO 14289-2, 8.4.4")]
    public void A_link_is_judged_by_what_the_claims_ask_of_it(string claim, string kind, string catalog, string? clause)
    {
        using var document = Claiming(claim, "", catalog);
        var uri = PdfLinkTarget.ToUri("https://example.com/");

        Judged(
            document,
            kind switch
            {
                "embedded" => PdfLink.In(Line, PdfLinkTarget.ToEmbedded("lease.pdf")),
                "framed" => PdfLink.In(Line, uri, link => link.Framed(1, new PdfRgbColor(1, 0, 0))),
                "gray" => PdfLink.In(Line, uri, link => link.Framed(1, new PdfGrayColor(0.5))),
                "page" => PdfLink.In(Line, PdfLinkTarget.ToPage((PdfPageIndex)0)),
                _ => PdfLink.In(Line, uri),
            },
            clause);
    }

    private static void Judged(PdfDocument document, PdfLink link, string? clause)
    {
        var add = FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, link));

        if (clause is null)
        {
            add.Should().NotThrow();
        }
        else
        {
            add.Should().Throw<PdfConformanceException>().WithMessage($"*{clause})*");
            document.Changes.Should().BeNull();
        }
    }

    private static PdfDocument Claiming(string claim, string page, string catalog = "") =>
        Open(
            $"/Metadata 41 0 R {(catalog.StartsWith("/Lang", StringComparison.Ordinal) ? "" : "/Lang (en)")} {(catalog.StartsWith("/Struct", StringComparison.Ordinal) ? "" : "/StructTreeRoot 40 0 R")} {catalog}",
            file => file
                .Stream(41, "/Type /Metadata /Subtype /XML", $"""
                    <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                    <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" {claim}/></rdf:RDF></x:xmpmeta>
                    """)
                .Stream(43, "/N 3", "profile")
                .Stream(44, "/N 4", "profile"),
            page);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Names_past_the_limit_of_an_outline_are_not_known_to_a_link(bool throws)
    {
        var names = string.Join(' ', Enumerable.Range(0, 200).Select(at => $"(name{at:D4}) [20 0 R /Fit]"));
        using var document = Open(
            $"/Names << /Dests << /Kids [41 0 R 42 0 R] >> >>", file => file.WithObject(41, "<< /Names [(first) [20 0 R /Fit]] >>").WithObject(42, $"<< /Names [{names}] >>"),
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 1_000 }, ThrowOnLimit = throws },
            "/Annots [<< /Subtype /Link /Dest (name0100) >> << /Subtype /Link /Dest (name0101) >>]", "");

        var read = () => document.Annotations.Cast<PdfLinkAnnotation>().Select(link => link.Target).ToList();

        if (throws)
        {
            read.Should().Throw<PdfLimitExceededException>();
            return;
        }

        read().Should().Equal(PdfLinkTarget.ToNamedDestination("name0100"), PdfLinkTarget.ToNamedDestination("name0101"));
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void Links_put_in_a_row_read_the_names_of_the_document_once()
    {
        using var document = Open(Names, "", "");
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToNamedDestination("chapter")));
        var reader = document.Annotations.Targets();

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToNamedDestination("chapter")));

        document.Annotations.Targets().Should().BeSameAs(reader);
        document.SetObject(new PdfObjectId(1, 0), document.Catalog!.Clone());
        document.Annotations.Targets().Should().NotBeSameAs(reader);
    }

    [Theory]
    [InlineData("page", "ISO 14289-2, 8.8")]
    [InlineData("bare", "ISO 14289-2, 8.8")]
    [InlineData("structured", null)]
    [InlineData("uri", null)]
    public void A_link_within_a_document_keeps_a_pdfua2_claim_where_it_names_an_element(string to, string? clause)
    {
        using var document = (PdfDocument)new PdfReader().Open(
            PdfUA2Document.Build(catalog: "/Names << /Dests << /Names [(bare) [4 0 R /Fit] (structured) << /D [4 0 R /Fit] /SD [14 0 R /Fit] >>] >> >>"));
        var target = to switch { "page" => PdfLinkTarget.ToPage((PdfPageIndex)1), "uri" => PdfLinkTarget.ToUri("x:y"), _ => (PdfLinkTarget)PdfLinkTarget.ToNamedDestination(to) };
        var add = () => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, target));

        if (clause is null)
        {
            add.Should().NotThrow();
        }
        else
        {
            add.Should().Throw<PdfConformanceException>().WithMessage($"*{clause}*");
        }
    }

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDocument Open(string catalog, params string[] pages) => Open(catalog, static _ => { }, pages);

    private static PdfDocument Open(string catalog, Action<TestPdfBuilder> more, params string[] pages) => Open(catalog, more, PdfReaderOptions.Default, pages);

    private static PdfDocument Open(string catalog, Action<TestPdfBuilder> more, PdfReaderOptions options, params string[] pages) =>
        (PdfDocument)new PdfReader(options).Open(Early(ImposedDocument.Of(pages, catalog, file =>
        {
            _ = file.WithObject(40, "<< /Type /StructTreeRoot >>");
            more(file);
        })));

    /// <summary>Declares PDF 1.4, below what some links need.</summary>
    private static byte[] Early(byte[] file)
    {
        "%PDF-1.4"u8.CopyTo(file);
        return file;
    }
}
