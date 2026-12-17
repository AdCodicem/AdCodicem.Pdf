using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The name trees a merge carries and the attachments list (M06): read in the tree's order, each node once, whatever the file
/// does wrong; written balanced, sorted, limited, and read back as written.
/// </summary>
public class NameTreeTests
{
    [Fact]
    public void A_tree_of_several_levels_gives_its_pairs_in_order()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 3 0 R >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Kids [4 0 R 5 0 R] >>",
            "<< /Limits [(a) (b)] /Names [(a) 1 (b) 2] >>",
            "<< /Kids [6 0 R] >>",
            "<< /Names [(c) 3 (d) 4] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("a", "b", "c", "d");
        pairs.Select(pair => ((PdfInteger)pair.Value).Value).Should().Equal(1, 2, 3, 4);
        faults.IsClean.Should().BeTrue();
    }

    [Fact]
    public void A_node_with_kids_and_names_gives_its_kids_pairs_then_its_own()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 3 0 R >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Kids [4 0 R] /Names [(z) 26] >>",
            "<< /Names [(a) 1] >>");

        Keys(NameTreeReader.Read(document, Tree(document), out _)).Should().Equal("a", "z");
    }

    [Fact]
    public void A_kid_that_names_an_ancestor_or_one_node_twice_is_read_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 3 0 R >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Kids [4 0 R 4 0 R 3 0 R] >>",
            "<< /Names [(a) 1] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("a");
        faults.Should().Be(new NameTreeFaults(2, 0, 0));
        faults.IsClean.Should().BeFalse();
    }

    [Fact]
    public void A_cycle_through_more_objects_than_the_reader_keeps_ends()
    {
        // Each object is an array of one direct node whose kids are the next object; the last names the first again. The
        // reader's cache keeps 8,192 objects: a walk that knew a direct node by its identity would meet new ones forever.
        const int Length = 9_000;
        var bodies = new string[3 + Length];
        bodies[0] = "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids 4 0 R >> >> >>";
        bodies[1] = "<< /Type /Pages /Kids [] /Count 0 >>";
        bodies[2] = "null";

        for (var i = 0; i < Length; i++)
        {
            var next = 4 + ((i + 1) % Length);
            bodies[3 + i] = string.Create(CultureInfo.InvariantCulture, $"[<< /Kids {next} 0 R /Names [(k{i:D5}) 1] >>]");
        }

        using var document = Open(bodies);

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        pairs.Should().HaveCount(Length);
        faults.Nodes.Should().Be(1, "the array that closes the cycle is met again");
    }

    [Fact]
    public void An_array_of_kids_or_names_many_nodes_share_is_walked_once()
    {
        // 2,000 nodes each name object 4 as their kids, and object 4 lists them all; each also names object 5 as its pairs.
        const int Count = 2_000;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids 4 0 R >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
            "[" + string.Join(' ', Enumerable.Range(6, Count).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"))) + "]",
            "[" + string.Join(' ', Enumerable.Range(0, Count).Select(i => string.Create(CultureInfo.InvariantCulture, $"(n{i:D5}) 1"))) + "]",
        };

        for (var i = 0; i < Count; i++)
        {
            bodies.Add(i == 0 ? "<< /Names 5 0 R >>" : "<< /Kids 4 0 R /Names 5 0 R >>");
        }

        using var document = Open([.. bodies]);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        pairs.Should().HaveCount(Count, "the pairs of object 5, taken once");
        faults.Nodes.Should().Be(2 * (Count - 1), "every node but the first meets both arrays again");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Count * 4_000L, "each object is read once, never once a node");
    }

    [Fact]
    public void A_node_reached_through_chains_of_references_is_read_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [4 0 R 5 0 R 6 0 R] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
            "6 0 R",
            "6 0 R",
            "<< /Names [(a) 1] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("a");
        faults.Nodes.Should().Be(2, "the second chain and the node named directly meet object 6 again");
    }

    [Fact]
    public void A_node_past_a_chain_longer_than_a_resolution_follows_reads_as_null_and_is_reported()
    {
        // Kid 4 names 5, which names 6, and so on: 40 references before the node.
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [4 0 R 50 0 R] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
        };

        for (var number = 4; number < 44; number++)
        {
            bodies.Add(string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        bodies.Add("<< /Names [(far) 1] >>");

        for (var number = 45; number < 50; number++)
        {
            bodies.Add("null");
        }

        bodies.Add("<< /Names [(near) 2] >>");
        using var document = Open([.. bodies]);

        var pairs = NameTreeReader.Read(document, Tree(document), out _);

        Keys(pairs).Should().Equal("near");
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(PdfDiagnosticCode.ObjectReferenceChainCut);
    }

    [Theory]
    [InlineData(32, false)]
    [InlineData(33, true)]
    public void A_chain_as_long_as_a_resolution_follows_reaches_its_node_and_one_longer_is_cut(int reads, bool cut)
    {
        // Kid 4 names 5, and so on, the node the chain's last object, read last; kid "node" names the node itself.
        var node = 3 + reads;
        var bodies = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [4 0 R {node} 0 R] >> >> >>"),
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
        };

        for (var number = 4; number < node; number++)
        {
            bodies.Add(string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        bodies.Add("<< /Names [(a) 1] >>");
        using var document = Open([.. bodies]);

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal(["a"], "the node is read once: through the chain, or named directly where the chain is cut");
        faults.Nodes.Should().Be(cut ? 0 : 1, "a node the chain reached is met again");
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Should().Be(cut);
    }

    [Fact]
    public void A_direct_kid_is_read_and_a_missing_one_holds_nothing()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [<< /Names [(a) 1] >> 9 0 R 4 0 R] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
            "<< /Names [(b) 2] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("a", "b");
        faults.IsClean.Should().BeTrue("a kid the file lacks is a missing object, which holds nothing");
    }

    [Fact]
    public void A_kid_that_is_no_dictionary_is_counted()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [3 0 R 4 0 R] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "42",
            "<< /Names [(b) 2] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("b");
        faults.Should().Be(new NameTreeFaults(1, 0, 0));
    }

    [Fact]
    public void A_key_that_is_no_string_and_a_dangling_key_are_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [/a 1 (b) 2 (c)] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        Keys(pairs).Should().Equal("b");
        faults.Should().Be(new NameTreeFaults(0, 2, 0));
        faults.IsClean.Should().BeFalse();
    }

    [Fact]
    public void A_key_met_again_keeps_its_first_value()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Kids [3 0 R 4 0 R] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Names [(a) 1 (a) 2] >>",
            "<< /Names [<61> 3] >>");

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        pairs.Should().ContainSingle().Which.Value.Should().Be(PdfInteger.Create(1));
        faults.Should().Be(new NameTreeFaults(0, 0, 2));
        faults.IsClean.Should().BeFalse();
    }

    [Fact]
    public void A_key_many_pairs_name_is_read_and_decoded_once()
    {
        // Two thousand pairs name object 4, a string of 64 KB, as their key, and two more name object 5, which is no string.
        const int Pairs = 2_000;
        var names = string.Join(' ', Enumerable.Repeat("4 0 R 1", Pairs));
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [{names} 5 0 R 2 5 0 R 3] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
            $"({new string('k', 65_536)})",
            "7");
        var before = GC.GetAllocatedBytesForCurrentThread();

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        pairs.Should().ContainSingle();
        faults.Should().Be(new NameTreeFaults(0, 2, Pairs - 1));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(16L * 1024 * 1024, "the key is decoded once, not once a pair");
    }

    [Fact]
    public void A_key_many_pairs_name_through_chains_is_read_and_decoded_once()
    {
        // Two thousand pairs name objects of their own as their keys, each a link to object 4, a string of 64 KB.
        const int Pairs = 2_000;
        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [{string.Join(' ', Enumerable.Range(10, Pairs).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R 1")))}] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "null",
            $"({new string('k', 65_536)})",
        };

        for (var number = 5; number < 10 + Pairs; number++)
        {
            bodies.Add(number < 10 ? "null" : "4 0 R");
        }

        using var document = Open([.. bodies]);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        pairs.Should().ContainSingle();
        faults.Should().Be(new NameTreeFaults(0, 0, Pairs - 1));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(32L * 1024 * 1024, "the key is decoded once, not once a link");
    }

    [Fact]
    public void No_root_gives_no_pair()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>");

        NameTreeReader.Read(document, null, out _).Should().BeEmpty();
        NameTreeReader.Read(document, PdfInteger.Create(3), out var faults).Should().BeEmpty();
        faults.Nodes.Should().Be(1);
    }

    [Fact]
    public void A_walk_under_an_operation_stops_when_it_is_canceled()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 1] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        document.Reader.BeginOperation(new OperationMonitor(null, cancellation.Token));

        try
        {
            var reading = () => NameTreeReader.Read(document, Tree(document), out _);

            reading.Should().Throw<OperationCanceledException>();
        }
        finally
        {
            document.Reader.EndOperation();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(1025)]
    [InlineData(1100)]
    public void A_tree_written_reads_back_as_its_pairs_balanced_and_limited(int count)
    {
        var sorted = Enumerable.Range(0, count)
            .Select(i => (Key: new PdfString(Encoding.ASCII.GetBytes(i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture))), Value: (PdfObject)PdfInteger.Create(i)))
            .ToList();

        using var document = Written(sorted);

        var pairs = NameTreeReader.Read(document, Tree(document), out var faults);

        faults.IsClean.Should().BeTrue();
        pairs.Select(pair => ((PdfInteger)pair.Value).Value).Should().Equal(Enumerable.Range(0, count).Select(i => (long)i));
        var root = (PdfDictionary)Tree(document)!.Resolve();
        root.ContainsKey(PdfName.Get("Limits")).Should().BeFalse("the root of a name tree has no limits");
        Nodes(root).Should().AllSatisfy(node =>
        {
            var size = node.GetArray(PdfName.Kids)?.Count ?? (node.GetArray(PdfName.Names)!.Count / 2);
            size.Should().BeLessThanOrEqualTo(NameTreeWriter.FanOut);
        });
        Nodes(root).Where(node => !ReferenceEquals(node, root)).Should().AllSatisfy(node =>
        {
            var limits = node.GetArray(PdfName.Get("Limits"))!;
            var keys = Keys(NameTreeReader.Read(document, node, out _));
            limits.Resolved(0).Should().BeOfType<PdfString>().Which.ToText().Should().Be(keys[0]);
            limits.Resolved(1).Should().BeOfType<PdfString>().Which.ToText().Should().Be(keys[^1]);
        });
    }

    [Fact]
    public void Pairs_out_of_order_or_repeated_are_refused()
    {
        var unsorted = new List<(PdfString, PdfObject)> { (PdfString.FromText("b"), PdfNull.Instance), (PdfString.FromText("a"), PdfNull.Instance) };
        var repeated = new List<(PdfString, PdfObject)> { (PdfString.FromText("a"), PdfNull.Instance), (PdfString.FromText("a"), PdfNull.Instance) };

        ((Action)(() => NameTreeWriter.Build(unsorted, _ => throw new InvalidOperationException()))).Should().Throw<ArgumentException>();
        ((Action)(() => NameTreeWriter.Build(repeated, _ => throw new InvalidOperationException()))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Keys_sort_by_the_text_they_read_as_and_keys_of_one_text_by_their_bytes()
    {
        var ascii = new PdfString("MathML.xml"u8.ToArray());
        var utf16 = Utf16("MathML.xml");

        NameTreeWriter.Compare(new PdfString("B"u8.ToArray()), new PdfString("a"u8.ToArray())).Should().BeNegative("B is U+0042, a U+0061");
        NameTreeWriter.Compare(new PdfString("a"u8.ToArray()), new PdfString("ab"u8.ToArray())).Should().BeNegative("a text comes before a longer one it starts");
        NameTreeWriter.Compare(new PdfString("ab"u8.ToArray()), new PdfString("a"u8.ToArray())).Should().BePositive();
        NameTreeWriter.Compare(new PdfString("ab"u8.ToArray()), new PdfString("ab"u8.ToArray(), hexadecimal: true)).Should().Be(0);

        // Acrobat's key in UTF-16BE and a key added in PDFDocEncoding: by text, not by the byte order mark.
        NameTreeWriter.Compare(utf16, new PdfString("a.txt"u8.ToArray())).Should().BeNegative("M comes before a, whatever the encodings");
        NameTreeWriter.Compare(new PdfString("MathML.xml~2"u8.ToArray()), utf16).Should().BePositive();
        NameTreeWriter.Compare(ascii, utf16).Should().BeNegative("one text, so the bytes decide: 4D before FE");
        NameTreeWriter.Compare(utf16, ascii).Should().BePositive();
    }

    [Fact]
    public void Keys_sort_by_scalar_values_as_their_utf8_bytes_do()
    {
        // U+00E9 in PDFDocEncoding is E9; U+2022, the bullet, is 80 there: by bytes the bullet comes first, by text after.
        var accented = new PdfString((byte[])[0xE9]);
        var bullet = new PdfString((byte[])[0x80]);
        var supplementary = Utf16("\U0001F600");
        var privateUse = Utf16("\uE000");

        NameTreeWriter.Compare(accented, bullet).Should().BeNegative();
        NameTreeWriter.Compare(privateUse, supplementary).Should().BeNegative("U+E000 comes before U+1F600, though its UTF-16 unit does not");
    }

    [Fact]
    public void Keys_compare_as_their_decoded_texts_do_and_keys_of_one_text_as_their_bytes_do()
    {
        // Short keys over a few units — a language escape's U+001B and its code, both halves of a surrogate pair, units whose
        // low byte is 1B or a surrogate's high byte — share prefixes often, in one encoding or two, so the comparison meets
        // every case its shortcuts leave to the decoder.
        var units = Gen.Elements('a', 'b', 'e', 'n', '\u001B', '\uD83D', '\uDE00', '\u00E9', '\uE000', '\u00D8', '\u011B');
        var key = Gen.Zip(Gen.ListOf(units).Select(list => list.Take(6).ToArray()), Gen.Choose(0, 4)).Select(pair => Encode(pair.Item1, pair.Item2));
        var config = Config.QuickThrowOnFailure.WithMaxTest(2_000).WithReplay(0x931UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

        Check.One(config, Prop.ForAll(Gen.Two(key).ToArbitrary(), pair =>
        {
            var (left, right) = pair;
            var text = Encoding.UTF8.GetBytes(left.ToText()).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(right.ToText()));
            var expected = text != 0 ? text : left.Bytes.Span.SequenceCompareTo(right.Bytes.Span);

            Math.Sign(NameTreeWriter.Compare(left, right)).Should().Be(Math.Sign(expected), $"{left} against {right}");
        }));

        // The units as they are, half a surrogate pair alone included, which an Encoding would replace.
        static PdfString Encode(char[] text, int form) => form switch
        {
            // PDFDocEncoding holds the ASCII units and U+00E9 alone; the rest goes to UTF-16BE.
            0 when text.All(unit => unit is < '\u007F' or '\u00E9') => new PdfString(Encoding.Latin1.GetBytes(text)),
            1 or 0 => new PdfString((byte[])[0xFE, 0xFF, .. text.SelectMany(unit => (byte[])[(byte)(unit >> 8), (byte)unit])]),
            2 => new PdfString((byte[])[0xFE, 0xFF, .. text.SelectMany(unit => (byte[])[(byte)(unit >> 8), (byte)unit]), 0x61]),
            3 => new PdfString((byte[])[0xFF, 0xFE, .. text.SelectMany(unit => (byte[])[(byte)unit, (byte)(unit >> 8)])]),
            _ => new PdfString((byte[])[0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]),
        };
    }

    [Theory]
    [InlineData("FEFF001B007A001B", "FEFF001B006E")]
    [InlineData("FEFF0061001B007A001B", "FEFF0061001B006E")]
    public void A_language_escape_the_keys_share_the_opening_of_is_removed_before_they_are_compared(string first, string second)
    {
        // The first key's escape closes after the units the two share: it reads as nothing, or as a, before the second's text.
        var one = new PdfString(Convert.FromHexString(first));
        var other = new PdfString(Convert.FromHexString(second));

        NameTreeWriter.Compare(one, other).Should().BeNegative($"{one} reads as {one.ToText()}, {other} as {other.ToText()}");
        NameTreeWriter.Compare(other, one).Should().BePositive();
    }

    [Fact]
    public void Pairs_sorted_are_in_the_order_a_tree_is_built_from()
    {
        var pairs = new List<(PdfString Key, PdfObject Value)>
        {
            (new PdfString("b"u8.ToArray()), PdfInteger.Create(1)),
            (Utf16("a"), PdfInteger.Create(2)),
            (new PdfString("a"u8.ToArray()), PdfInteger.Create(3)),
            (Utf16("c"), PdfInteger.Create(4)),
        };

        NameTreeWriter.Sort(pairs);

        pairs.Select(pair => ((PdfInteger)pair.Value).Value).Should().Equal(3, 2, 1, 4);
        ((Action)(() => NameTreeWriter.Build(pairs, _ => throw new InvalidOperationException()))).Should().NotThrow();
    }

    [Fact]
    public void A_tree_read_for_a_merge_reports_what_its_walk_left_out_once_for_the_document_and_the_tree()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /JavaScript 3 0 R /AP (no tree) /Templates << /Names [(t) 1] >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Kids [4 0 R 5 0 R 4 0 R] >>",
            "<< /Names [(a) 1 /b 2] >>",
            "<< /Names [(a) 3 (c)] >>");
        var names = document.Catalog.GetDictionary(PdfName.Names)!;
        var javaScript = PdfName.Get("JavaScript");
        var ap = PdfName.Get("AP");
        var templates = PdfName.Get("Templates");

        Keys(NameTreeReader.Read(document, names.GetRaw(javaScript), javaScript)).Should().Equal("a");
        _ = NameTreeReader.Read(document, names.GetRaw(javaScript), javaScript);
        NameTreeReader.Read(document, names.GetRaw(ap), ap).Should().BeEmpty();
        Keys(NameTreeReader.Read(document, names.GetRaw(templates), templates)).Should().Equal("t");

        var reported = document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.NameTreeEntriesIgnored).ToList();
        reported.Select(diagnostic => diagnostic.Message).Should().Equal(
            "The name tree /Names /JavaScript holds 1 key(s) met again, 2 pair(s) whose key is no string and 1 node(s) met again or no dictionary: what they hold is not read, and a merge carries none of it.",
            "The name tree /Names /AP holds 0 key(s) met again, 0 pair(s) whose key is no string and 1 node(s) met again or no dictionary: what they hold is not read, and a merge carries none of it.");
        reported.Should().AllSatisfy(diagnostic =>
        {
            diagnostic.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
            diagnostic.Position.Should().Be(-1);
        });
    }

    private static PdfObject? Tree(PdfDocument document) =>
        document.Catalog.GetDictionary(PdfName.Names)?.GetRaw(PdfName.Get("EmbeddedFiles"));

    private static List<string> Keys(List<(PdfString Key, PdfObject Value)> pairs) => [.. pairs.Select(pair => pair.Key.ToText())];

    private static PdfString Utf16(string text) => new((byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);

    private static List<PdfDictionary> Nodes(PdfDictionary root)
    {
        var nodes = new List<PdfDictionary>();
        var pending = new Stack<PdfDictionary>([root]);

        while (pending.Count > 0)
        {
            var node = pending.Pop();
            nodes.Add(node);

            if (node.GetArray(PdfName.Kids) is { } kids)
            {
                for (var i = 0; i < kids.Count; i++)
                {
                    pending.Push((PdfDictionary)kids.Resolved(i));
                }
            }
        }

        return nodes;
    }

    private static PdfDocument Written(List<(PdfString Key, PdfObject Value)> sorted)
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var root = NameTreeWriter.Write(writer, sorted, BalancedPageTree.OwnNumbers.Instance, objectStreams: false);
            var pages = writer.Reserve();
            writer.WriteObject(pages, Dictionary((PdfName.Type, PdfName.Pages), (PdfName.Kids, new PdfArray()), (PdfName.Count, PdfInteger.Create(0))));
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary(
                (PdfName.Type, PdfName.Catalog),
                (PdfName.Pages, new PdfReference(pages)),
                (PdfName.Names, Dictionary((PdfName.Get("EmbeddedFiles"), new PdfReference(root))))));
            writer.Finish(Dictionary((PdfName.Root, new PdfReference(catalog))));
        }

        return new PdfReader().Open(output.ToArray());
    }

    private static PdfDictionary Dictionary(params (PdfName Key, PdfObject Value)[] entries)
    {
        var dictionary = new PdfDictionary(entries.Length);

        foreach (var (key, value) in entries)
        {
            dictionary.Set(key, value);
        }

        return dictionary;
    }

    private static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }
}
