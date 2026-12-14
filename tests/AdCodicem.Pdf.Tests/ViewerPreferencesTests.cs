using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's typed viewer preferences, page mode and layout: read from a document's catalog, and set by the caller over the
/// base's in a merge (<c>ViewerPreferencesEntries</c>, <c>ViewerPreferencesMerge</c>).
/// </summary>
public class ViewerPreferencesTests
{
    private static readonly PdfName Preferences = PdfName.Get("ViewerPreferences");

    [Fact]
    public void Every_preference_ISO_32000_defines_is_read_typed()
    {
        using var document = Document(
            "/ViewerPreferences << /HideToolbar true /HideMenubar false /HideWindowUI true /FitWindow true /CenterWindow false " +
            "/DisplayDocTitle true /NonFullScreenPageMode /UseOutlines /Direction /R2L /PrintScaling /None " +
            "/Duplex /DuplexFlipLongEdge /PickTrayByPDFSize true /PrintPageRange [1 2 5 5] /NumCopies 3 /Enforce [/PrintScaling] >> " +
            "/PageMode /FullScreen /PageLayout /TwoPageRight");

        document.ViewerPreferences.Should().BeEquivalentTo(new PdfViewerPreferences
        {
            HideToolbar = true,
            HideMenubar = false,
            HideWindowUI = true,
            FitWindow = true,
            CenterWindow = false,
            DisplayDocTitle = true,
            NonFullScreenPageMode = PdfPageMode.UseOutlines,
            Direction = PdfReadingDirection.RightToLeft,
            PrintScaling = PdfPrintScaling.None,
            Duplex = PdfDuplex.DuplexFlipLongEdge,
            PickTrayByPdfSize = true,
            PrintPageRange = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)1), PdfPageRange.Of((PdfPageIndex)4)],
            NumCopies = 3,
            Enforce = [PdfName.Get("PrintScaling")],
        });
        document.PageMode.Should().Be(PdfPageMode.FullScreen);
        document.PageLayout.Should().Be(PdfPageLayout.TwoPageRight);
    }

    [Fact]
    public void A_document_that_gives_none_reads_as_none()
    {
        using var document = Document(string.Empty);

        document.ViewerPreferences.Should().BeSameAs(PdfViewerPreferences.None);
        document.PageMode.Should().BeNull();
        document.PageLayout.Should().BeNull();
    }

    [Fact]
    public void A_preference_of_another_kind_reads_as_null_and_the_others_are_read_all_the_same()
    {
        using var document = Document(
            "/ViewerPreferences << /HideToolbar 1 /FitWindow 4 0 R /Direction (R2L) /Duplex /Use#00Edge /NumCopies 0 " +
            "/PrintPageRange [0 2 3 1 2 (x) 2 2 7] /Enforce [1 (PrintScaling)] /DisplayDocTitle true >> " +
            "/PageMode (UseOutlines) /PageLayout /Use#00Columns",
            "true");

        var preferences = document.ViewerPreferences;
        preferences.HideToolbar.Should().BeNull("an integer is no boolean");
        preferences.FitWindow.Should().BeTrue("a reference is resolved");
        preferences.Direction.Should().BeNull("a string is no name");
        preferences.Duplex.Should().BeNull("a name holding a null byte is no value of the type");
        preferences.NumCopies.Should().BeNull("no copy is no count of copies");
        preferences.PrintPageRange.Should().Equal([PdfPageRange.Of((PdfPageIndex)1)], "only the pair 2 2 names pages; 7 has no pair");
        preferences.Enforce.Should().BeNull("no entry is a name");
        preferences.DisplayDocTitle.Should().BeTrue();
        document.PageMode.Should().BeNull();
        document.PageLayout.Should().BeNull();
    }

    [Fact]
    public void Numbers_past_what_a_count_or_a_page_index_holds_read_as_nothing()
    {
        using var document = Document(
            "/ViewerPreferences << /NumCopies 4294967296 /PrintPageRange [1 2147483647 2147483647 2147483647 1 3000000000 2 2] >>");

        var preferences = document.ViewerPreferences;
        preferences.NumCopies.Should().BeNull();
        preferences.PrintPageRange.Should().Equal(
            new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(int.MaxValue - 1)),
            PdfPageRange.Of((PdfPageIndex)(int.MaxValue - 1)),
            PdfPageRange.Of((PdfPageIndex)1));
    }

    [Fact]
    public void A_list_none_of_whose_entries_reads_is_null()
    {
        using var document = Document("/ViewerPreferences << /PrintPageRange [0 0 3 1 (x) 2] /Enforce [1 (PrintScaling)] >>");

        document.ViewerPreferences.PrintPageRange.Should().BeNull();
        document.ViewerPreferences.Enforce.Should().BeNull();
    }

    [Fact]
    public void A_first_page_past_a_page_index_leaves_its_pair_unread()
    {
        // The second number of the pair is a chain of references that loops: reading it would be reported.
        using var document = Document("/ViewerPreferences << /PrintPageRange [3000000000 4 0 R] >>", "5 0 R", "4 0 R");

        document.ViewerPreferences.PrintPageRange.Should().BeNull();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut);
    }

    [Fact]
    public void Preferences_that_differ_in_any_one_value_are_not_equal()
    {
        var full = Full();
        PdfViewerPreferences[] others =
        [
            full with { HideToolbar = null },
            full with { HideMenubar = null },
            full with { HideWindowUI = null },
            full with { FitWindow = null },
            full with { CenterWindow = null },
            full with { DisplayDocTitle = null },
            full with { NonFullScreenPageMode = null },
            full with { Direction = null },
            full with { PrintScaling = null },
            full with { Duplex = null },
            full with { PickTrayByPdfSize = null },
            full with { NumCopies = null },
            full with { PrintPageRange = null },
            full with { Enforce = null },
        ];

        full.Should().Be(Full()).And.NotBeSameAs(Full());
        full.GetHashCode().Should().Be(Full().GetHashCode());
        PdfViewerPreferences.None.GetHashCode().Should().Be(new PdfViewerPreferences().GetHashCode());

        foreach (var other in others)
        {
            full.Equals(other).Should().BeFalse();
        }
    }

    [Fact]
    public void Every_preference_the_caller_gives_is_written_as_it_reads_back()
    {
        using var document = Document(string.Empty);

        var (_, merged) = Merge(new AssemblySettings { ViewerPreferences = Full() }, document);

        using (merged)
        {
            merged.ViewerPreferences.Should().Be(Full());
        }
    }

    [Fact]
    public void Preferences_read_twice_are_equal_their_lists_compared_in_order()
    {
        using var document = Document("/ViewerPreferences << /PrintPageRange [1 2] /Enforce [/PrintScaling] /DisplayDocTitle true >>");

        var preferences = document.ViewerPreferences;
        preferences.Should().Be(document.ViewerPreferences);
        preferences.GetHashCode().Should().Be(document.ViewerPreferences.GetHashCode());
        preferences.Should().NotBe(preferences with { PrintPageRange = [PdfPageRange.Of((PdfPageIndex)0)] });
        preferences.Should().NotBe(preferences with { PrintPageRange = [PdfPageRange.Of((PdfPageIndex)0), PdfPageRange.Of((PdfPageIndex)1)] });
        preferences.Should().NotBe(preferences with { Enforce = null });
        preferences.Should().NotBe(preferences with { DisplayDocTitle = false });
        preferences.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_name_ISO_32000_does_not_define_is_read_as_it_is()
    {
        using var document = Document("/ViewerPreferences << /PrintScaling /Fit >> /PageMode /UseBookmarks /PageLayout /Grid");

        document.ViewerPreferences.PrintScaling!.Value.Value.Should().Be("Fit");
        document.PageMode!.Value.Value.Should().Be("UseBookmarks");
        document.PageLayout!.Value.Value.Should().Be("Grid");
    }

    [Fact]
    public void The_caller_s_preferences_replace_the_base_s_and_keep_its_other_keys()
    {
        using var first = Document("/ViewerPreferences 4 0 R /PageMode /UseThumbs /PageLayout /OneColumn", "<< /DisplayDocTitle false /FitWindow true /Private 7 >>");
        using var second = Document("/ViewerPreferences << /HideToolbar true >> /PageMode /FullScreen");
        var settings = new AssemblySettings
        {
            ViewerPreferences = new PdfViewerPreferences
            {
                DisplayDocTitle = true,
                Duplex = PdfDuplex.Simplex,
                PrintPageRange = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)1)],
                NumCopies = 2,
                Enforce = [PdfName.Get("PrintScaling")],
            },
            PageMode = PdfPageMode.UseOutlines,
        };

        var (result, merged) = Merge(settings, first, second);

        using (merged)
        {
            var catalog = merged.Catalog!;
            var preferences = catalog.GetDictionary(Preferences)!;
            preferences.Keys.Select(key => key.Value).Should().BeEquivalentTo(
                "DisplayDocTitle", "FitWindow", "Private", "Duplex", "PrintPageRange", "NumCopies", "Enforce");
            preferences.GetInteger(PdfName.Get("Private")).Should().Be(7, "a key the library does not type is kept");
            preferences.GetArray(PdfName.Get("PrintPageRange"))!.Select(number => ((PdfInteger)number).Value).Should().Equal(1, 2);
            merged.ViewerPreferences.Should().BeEquivalentTo(settings.ViewerPreferences with { FitWindow = true });
            merged.PageMode.Should().Be(PdfPageMode.UseOutlines);
            merged.PageLayout.Should().Be(PdfPageLayout.OneColumn, "the caller gives none: the base's is kept");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void The_caller_s_preferences_are_written_where_the_base_gives_none()
    {
        using var first = Document(string.Empty);
        using var second = Document("/ViewerPreferences << /HideToolbar true >> /PageMode /FullScreen /PageLayout /TwoPageLeft");
        var settings = new AssemblySettings
        {
            ViewerPreferences = new PdfViewerPreferences { HideToolbar = false, HideMenubar = true },
            PageLayout = PdfPageLayout.TwoColumnRight,
        };

        var (_, merged) = Merge(settings, first, second);

        using (merged)
        {
            merged.ViewerPreferences.Should().BeEquivalentTo(settings.ViewerPreferences);
            merged.PageMode.Should().BeNull("neither the base nor the caller gives one");
            merged.PageLayout.Should().Be(PdfPageLayout.TwoColumnRight);
        }
    }

    [Fact]
    public void What_the_caller_replaces_is_never_carried()
    {
        // The base's /Enforce and /PageMode are objects of their own, which nothing would name once replaced.
        using var first = Document("/ViewerPreferences << /Enforce 4 0 R /HideToolbar true >> /PageMode 5 0 R", "[/Marker]", "/UseThumbs");
        var settings = new AssemblySettings
        {
            ViewerPreferences = new PdfViewerPreferences { Enforce = [PdfName.Get("PrintScaling")] },
            PageMode = PdfPageMode.UseOutlines,
        };

        var (_, merged) = Merge(settings, first);

        using (merged)
        {
            merged.ViewerPreferences.Should().BeEquivalentTo(new PdfViewerPreferences { HideToolbar = true, Enforce = [PdfName.Get("PrintScaling")] });
            merged.PageMode.Should().Be(PdfPageMode.UseOutlines);
            var size = merged.Trailer.GetInteger(PdfName.Size, 0);

            for (var number = 1; number < size; number++)
            {
                merged.GetObject(number).Should().NotBeOfType<PdfArray>().And.NotBe(PdfName.Get("UseThumbs"));
            }
        }
    }

    [Theory]
    [InlineData("/ViewerPreferences /Odd", null, "Odd")]
    [InlineData("/ViewerPreferences /Odd", "none", "Odd")]
    [InlineData("/ViewerPreferences /Odd", "FitWindow", null)]
    [InlineData("/ViewerPreferences 4 0 R", null, "stream")]
    [InlineData("/ViewerPreferences 4 0 R", "none", "stream")]
    [InlineData("/ViewerPreferences 4 0 R", "FitWindow", null)]
    public void Preferences_of_another_kind_are_carried_as_written_unless_the_caller_gives_some(string entries, string? given, string? kept)
    {
        using var document = Document(entries, "<< /Length 0 >>\nstream\n\nendstream");
        var settings = new AssemblySettings
        {
            ViewerPreferences = given switch
            {
                null => null,
                "none" => PdfViewerPreferences.None,
                _ => new PdfViewerPreferences { FitWindow = true },
            },
        };

        var (_, merged) = Merge(settings, document);

        using (merged)
        {
            var value = merged.Catalog!.Get(Preferences);

            switch (kept)
            {
                case null:
                    merged.ViewerPreferences.FitWindow.Should().BeTrue();
                    var size = merged.Trailer.GetInteger(PdfName.Size, 0);

                    for (var number = 1; number < size; number++)
                    {
                        merged.GetObject(number).Should().NotBeOfType<PdfStream>("what the caller's preferences replace is never carried");
                    }

                    break;
                case "stream":
                    value.Should().BeOfType<PdfStream>();
                    break;
                default:
                    value.Should().Be(PdfName.Get(kept));
                    break;
            }
        }
    }

    [Fact]
    public void An_entry_that_names_nothing_is_left_out()
    {
        // A reference to an object the file does not hold is null (ISO 32000-1, 7.3.10): no key is written for it.
        using var document = Document("/ViewerPreferences << /Enforce 9 0 R /HideToolbar true >> /PageMode 9 0 R /PageLayout 9 0 R");

        var output = new MemoryStream();
        var options = PdfSaveOptions.Default with { CrossReference = PdfCrossReferenceFormat.Table, ObjectStreams = PdfObjectStreamMode.Never };

        _ = PageAssemblyWriter.Write([new PageAssemblyWriter.Part(document, [0])], output, options, default, new AssemblySettings());

        // A reader takes a null entry for none: only the bytes tell that none is written.
        var written = System.Text.Encoding.Latin1.GetString(output.ToArray());
        written.Should().Contain("/HideToolbar").And.NotContain("/Enforce").And.NotContain("/PageMode").And.NotContain("/PageLayout");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/ViewerPreferences << >>")]
    [InlineData("/ViewerPreferences 9 0 R")]
    public void No_preference_given_writes_no_dictionary(string entries)
    {
        using var document = Document(entries);

        var (_, merged) = Merge(new AssemblySettings { ViewerPreferences = PdfViewerPreferences.None }, document);

        using (merged)
        {
            merged.Catalog!.ContainsKey(Preferences).Should().BeFalse();
        }
    }

    [Fact]
    public void Preferences_are_immutable_copies_and_refuse_what_names_nothing()
    {
        var ranges = new List<PdfPageRange> { PdfPageRange.Of((PdfPageIndex)0) };
        var names = new List<PdfName> { PdfName.Get("PrintScaling") };
        var preferences = new PdfViewerPreferences { PrintPageRange = ranges, Enforce = names };
        ranges.Clear();
        names.Clear();

        preferences.PrintPageRange.Should().ContainSingle();
        preferences.Enforce.Should().ContainSingle();
        (preferences with { PrintPageRange = null, Enforce = null }).Should().Be(PdfViewerPreferences.None);
        FluentActions.Invoking(() => new PdfViewerPreferences { PrintPageRange = [] }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfViewerPreferences { Enforce = [] }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfViewerPreferences { Enforce = [null!] }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfViewerPreferences { Enforce = [PdfName.Get("Caf\u0100")] }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfViewerPreferences { NumCopies = 0 }).Should().Throw<ArgumentOutOfRangeException>();
        new PdfViewerPreferences { NumCopies = 1 }.NumCopies.Should().Be(1);
    }

    [Theory]
    [InlineData("UseOutlines", true)]
    [InlineData("UseBookmarks", true)]
    [InlineData("Caf\u00E9", true)]
    [InlineData("Caf\u00FF", true)]
    [InlineData("", false)]
    [InlineData("Use\0Outlines", false)]
    [InlineData("Caf\u0100", false)]
    public void A_name_value_holds_a_name_s_bytes(string value, bool accepted)
    {
        PdfPageMode.TryCreate(value, out _).Should().Be(accepted);
        PdfPageLayout.TryCreate(value, out _).Should().Be(accepted);
        PdfReadingDirection.TryCreate(value, out _).Should().Be(accepted);
        PdfPrintScaling.TryCreate(value, out _).Should().Be(accepted);
        PdfDuplex.TryCreate(value, out _).Should().Be(accepted);
    }

    [Fact]
    public void A_name_value_is_no_longer_than_a_reader_takes()
    {
        PdfPageMode.TryCreate(new string('a', 127), out _).Should().BeTrue();
        FluentActions.Invoking(() => PdfPageMode.Create(new string('a', 128))).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void The_names_ISO_32000_defines_are_known()
    {
        PdfPageMode.KnownValues.Select(mode => mode.Value).Should().Equal("UseNone", "UseOutlines", "UseThumbs", "FullScreen", "UseOC", "UseAttachments");
        PdfPageLayout.KnownValues.Select(layout => layout.Value).Should().Equal("SinglePage", "OneColumn", "TwoColumnLeft", "TwoColumnRight", "TwoPageLeft", "TwoPageRight");
        PdfReadingDirection.KnownValues.Select(direction => direction.Value).Should().Equal("L2R", "R2L");
        PdfPrintScaling.KnownValues.Select(scaling => scaling.Value).Should().Equal("None", "AppDefault");
        PdfDuplex.KnownValues.Select(duplex => duplex.Value).Should().Equal("Simplex", "DuplexFlipShortEdge", "DuplexFlipLongEdge");
    }

    /// <summary>Preferences that give every value, each other than a reader's default.</summary>
    private static PdfViewerPreferences Full() => new()
    {
        HideToolbar = true,
        HideMenubar = true,
        HideWindowUI = true,
        FitWindow = true,
        CenterWindow = true,
        DisplayDocTitle = true,
        NonFullScreenPageMode = PdfPageMode.UseThumbs,
        Direction = PdfReadingDirection.RightToLeft,
        PrintScaling = PdfPrintScaling.None,
        Duplex = PdfDuplex.DuplexFlipShortEdge,
        PickTrayByPdfSize = true,
        PrintPageRange = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)2), PdfPageRange.Of((PdfPageIndex)7)],
        NumCopies = 2,
        Enforce = [PdfName.Get("PrintScaling")],
    };

    private static PdfDocument Document(string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(4 + i, objects[i]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(AssemblySettings settings, params PdfDocument[] documents)
    {
        var parts = documents.Select(document => new PageAssemblyWriter.Part(document, [0])).ToArray();
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default, settings);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
