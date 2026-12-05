using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

internal static partial class ConvergenceShapes
{
    /// <summary>The smallest cache the reader keeps, which <see cref="PdfReaderOptions.ObjectCacheCapacity"/> below it gives.</summary>
    internal const int SmallestCache = 64;

    /// <summary>
    /// The files of #312 and of the review of its closing: object stream 6 holds 7 and takes its parameters from 50, which
    /// object stream 5 holds, and whose value depends on how 5's decoding reads its last Flate step's predictor (see
    /// <see cref="HolderWithPredictedMember"/>): <c>7 0 R</c>, which closes 6's loop, or <c>77 0 R</c>, which leads nowhere.
    /// Each file makes 5's decoding depend on what the reader read before, or on its cache: the walk follows 50 only where 5
    /// decodes alike in every read order, and the verdict is the same whatever was read — at the default cache, and at the
    /// smallest, which lets go of a stream a decoding parsed before meeting it again.
    /// </summary>
    private static IEnumerable<ConvergenceShape> HolderShapes()
    {
        PdfObjectId[][] reads = [[new(50)], [new(5)], [new(6)], [new(7)], [new(5), new(7)], [new(50), new(7)], [new(7), new(50)]];

        foreach (var capacity in (int[])[8192, SmallestCache])
        {
            var cache = capacity == SmallestCache ? ", the smallest cache" : string.Empty;

            // 5's predictor is stream 20, whose /Length names 20 itself: 6's first Flate step reads 20, re-entering it, and the
            // reader reads 20 as null for the rest of 6's decoding, 5's included when it decodes inside it. 5 met 20 again
            // while its parse was in flight, and does not decode alike. With 20's /Length written directly, it does: 50 is
            // followed to 7, and 6 is circular.
            yield return new($"a holder reading a stream that names itself as its /Length{cache}", NullBefore("20 0 R"), PdfReaderLimits.Default, [.. reads, [new(20), new(7)]], capacity);
            yield return new($"a holder reading a stream whose /Length is written directly{cache}", NullBefore("2"), PdfReaderLimits.Default, [.. reads, [new(20), new(7)]], capacity);

            // 5's own /Length names 5, or names 30, whose /Length names 5: the reader parses 5 again while it holds it, and reads
            // it as null for the rest of 5's decoding, which takes 5 as its own parameters, unless a read before left 5 in its
            // cache.
            yield return new($"a holder whose /Length names itself{cache}", OwnLength("5 0 R"), PdfReaderLimits.Default, reads, capacity);
            yield return new($"a holder whose /Length names a stream naming it{cache}", OwnLength("30 0 R"), PdfReaderLimits.Default, [.. reads, [new(30), new(7)]], capacity);
            yield return new($"a holder whose /Length is written directly{cache}", OwnLength(string.Empty), PdfReaderLimits.Default, reads, capacity);

            // 5's /Length names 60, which names stream 100, heading 61 streams by /Length, the last naming 5: the reader meets 5
            // again at its deepest load when 5 is decoded first, and asks whether it holds 5 before it counts the depth when 5
            // decodes inside 6, deeper: a stream read as null for the rest of every decoding in flight, 6's included.
            yield return new($"a holder whose /Length leads back to it through a link and 61 streams{cache}", OwnLengthThrough(61, ownParameters: true), PdfReaderLimits.Default, [.. reads, [new(100), new(7)], [new(60), new(7)]], capacity);
            yield return new($"a holder whose /Length leads back to it through a link and 61 streams, its parameters direct{cache}", OwnLengthThrough(61, ownParameters: false), PdfReaderLimits.Default, [.. reads, [new(100), new(7)], [new(60), new(7)]], capacity);

            // 5 reads stream 20 twice, whose /Length leads through a chain of streams back to 20: at 62 streams, the reader
            // re-enters 20 at its 65th load when 5 is decoded first, and is cut a load earlier when it decodes inside 6.
            foreach (var links in (int[])[61, 62, 63])
            {
                yield return new($"a holder reading a stream twice whose /Length leads back to it through {links} streams{cache}", ReentryAt(links), PdfReaderLimits.Default, [.. reads, [new(20), new(7)]], capacity);
            }

            // 5 parses stream 22 inside 21's parse, cut at the reader's deepest load; 80 streams later, a cache of 64 has let
            // go of 22, and 5 parses it again two levels higher, where it re-enters 22.
            yield return new($"a holder parsing a stream again once its cache let it go{cache}", Reparsed(40), PdfReaderLimits.Default, [.. reads, [new(22), new(7)]], capacity);
            yield return new($"a holder parsing a stream again with nothing between{cache}", Reparsed(0), PdfReaderLimits.Default, [.. reads, [new(22), new(7)]], capacity);

            // Object stream 3, walked first, parses 140, whose nest of 61 streams the reader's nesting cuts at 20; 5's decoding
            // reads 20, whose /Length is 140: taken there, the nest's cut re-enters 20.
            yield return new($"a holder taking a nest whose cut re-enters a stream in flight{cache}", NestCut(), PdfReaderLimits.Default, [.. reads, [new(20), new(7)]], capacity);

            // 9 parses stream 300, whose nest of 64 streams by /Length the reader's nesting cuts however deep 9 is decoded: the
            // cut places a stream's data, the stream's own, and 9 decodes alike.
            yield return new($"a holder parsing a nest the reader's nesting cuts below it{cache}", NestBelow(64), PdfReaderLimits.Default, [[new(50)], [new(5)], [new(7)], [new(330)], [new(360), new(7)], [new(300), new(50)]], capacity);

            // 14's decoding loads 32 objects of a chain, the last two the first of a run the walk kept, or every one of them
            // the first 32 of a run a stream's /Length kept, which goes on to an object of the first of 62 holders, each
            // reading the next's: taken whole, the run lent 14 the reach of holders its decoding never loads, where the cache
            // kept it.
            yield return new($"a holder whose chain ends inside a run kept from a longer chain{cache}", RunPastTheLoadsLeft(62), PdfReaderLimits.Default, [[new(40)], [new(41)], [new(14)], [new(16)], [new(1001)], [new(1003), new(40)]], capacity);
            yield return new($"a holder whose chain ends inside a run kept from a stream's /Length{cache}", LengthRunPastTheLoadsLeft(62), PdfReaderLimits.Default, [[new(40)], [new(41)], [new(14)], [new(52)], [new(1101)], [new(1003), new(40)]], capacity);
        }

        // #312: 7 takes its parameters from 100, which 9 holds; 9 from 170, which 11 holds; 100 is 5 0 R, which 7 holds.
        foreach (var parameters in (string[])["100, directly", "100, through 99, written in the file", "100, once stream 3 has read 170"])
        {
            yield return new(
                $"a loop through the value of an object whose stream needs another, {parameters}",
                LoopThroughAHolder(parameters),
                PdfReaderLimits.Default,
                [[new(5)], [new(6)], [new(100)], [new(170)], [new(100), new(6)], [new(170), new(6)], [new(5), new(6)]]);
        }

        // #163: 9, which holds 170, is first parsed at the reader's deepest load, its /Length cut there, after a read of 100;
        // at 61 streams it is parsed a level higher, and whole.
        yield return new(
            "a holder first parsed a level above the reader's deepest load",
            Shallow(61),
            PdfReaderLimits.Default,
            [[new(100)], [new(6)], [new(170)], [new(100), new(6)], [new(6), new(100)]]);

        // #313: 6 and 21 need each other, and 21 holds 7, which 19's header takes a value from: the probe reads 7 as null, as
        // the walk does, whichever of 6 and 21 the reader decoded first.
        foreach (var key in (string[])["/Type", "/Filter", "/DecodeParms", "an entry"])
        {
            yield return new(
                $"an object stream whose header takes a value from a loop of object streams, {key}",
                ValueHeldOnALoop(key),
                PdfReaderLimits.Default,
                [[new(7)], [new(20)], [new(21)], [new(19)], [new(10)], [new(31)], [new(6)], [new(31), new(7)], [new(21), new(6)], [new(6), new(21)]]);
        }

        // #163: at 62 streams, a read of 100 has the reader parse 9 at its deepest load, its /Length cut there; what that
        // parse gave serves no read from a shallower place.
        yield return new(
            "a holder first parsed at the reader's deepest load",
            Shallow(62),
            PdfReaderLimits.Default,
            [[new(100)], [new(6)], [new(170)], [new(100), new(6)], [new(6), new(100)]]);

        // #163: 30, kept from a shallow read, is not served past the reader's nesting, where a fresh read cuts it.
        yield return new(
            "a link kept from a shallow read met past the reader's deepest load",
            CachedPastTheCut(62),
            PdfReaderLimits.Default,
            [[new(30)], [new(50)], [new(30), new(50)], [new(50), new(30)], [new(20)], [new(100)]]);

        // A rebuild redefines the stream holding 7's parameters: the walk follows the chain's, which needs nothing, and not
        // the rebuilt one, which the reader serves.
        yield return new(
            "a holder a rebuild defines again",
            RedefinedHolder(laterOnly: false),
            PdfReaderLimits.Default,
            [[new(30)], [new(6)], [new(100)], [new(5)], [new(30), new(6)], [new(30), new(100), new(6)], [new(6), new(30)], [new(8)]]);

        // 7's /N leads through 61 streams to 170, which 9 holds, met at the 63rd load: the reader's nesting cuts 9's decoding
        // there, and 9's /Length too, at a first read of 6.
        yield return new(
            "a holder met where the reader's nesting cuts its decoding",
            Edge(61, indirectLength: true, endstreamInside: true),
            PdfReaderLimits.Default,
            [[new(6)], [new(170)], [new(9)], [new(7)], [new(170), new(6)], [new(9), new(6)], [new(6), new(170)]]);

        // 7's /N leads through 61 streams, or 60, to 170, which 9 holds, met at the 63rd load, or the 62nd: 9's decoding reads
        // its parameters through 70, which 11 holds, loading 11 two levels below 170, which the reader's nesting cuts at 61.
        // Where 11's decoding reads its own parameters from 72, which 13 holds, 13 is loaded a level further, cut at 60.
        // 7's parameters lead through 61 streams, or 62, to 50, which 9 holds, met at the 63rd load, or at the 64th, where
        // the reader reads it as null before it decodes 9.
        foreach (var streams in (int[])[61, 62])
        {
            yield return new(
                $"a holder's object a parse meets {(streams == 62 ? "at" : "a level above")} the reader's deepest load",
                NeedAtTheCut(streams),
                PdfReaderLimits.Default,
                [[new(5)], [new(6)], [new(8)], [new(50)], [new(100)], [new(50), new(6)], [new(8), new(5)]]);
        }

        foreach (var (streams, third) in ((int, bool)[])[(61, false), (60, false), (60, true), (59, true)])
        {
            yield return new(
                $"a holder whose decoding reads another's object{(third ? ", whose stream reads a third's," : string.Empty)} met {64 - streams} levels above the reader's deepest load",
                ThroughARun(streams, third),
                PdfReaderLimits.Default,
                [[new(6)], [new(170)], [new(9)], [new(70)], [new(7)], [new(170), new(6)], [new(70), new(6)], [new(6), new(170)]]);
        }

        // #410: 5, holding 7, which 19's header takes a value from, is placed by a rebuilt index a byte from the chain's row:
        // it decodes alike there, and the probe reads 7 as the reader serves it; or its /Length leads to a loop of streams the
        // reader meets in its loads, and the probe reads 7 as null, whatever the reader read before.
        foreach (var (entries, seven, looping) in ((string, string, bool)[])[("/N 7 0 R", "2", false), ("/N 2 /Filter 7 0 R", "/FlateDecode", false), ("/N 7 0 R", "2", true)])
        {
            yield return new(
                $"an object stream whose header takes a value from a holder a rebuild places a byte off, {entries}{(looping ? ", its /Length looping" : string.Empty)}",
                HolderARebuildPlacesAByteOff(entries, seven, looping),
                PdfReaderLimits.Default,
                [[new(10)], [new(7)], [new(5)], [new(19)], [new(40)], [new(7), new(10)], [new(40), new(10)]]);
        }

        // #413: 7's first step meets 90 through a chain of streams where 9's decoding is too deep for the reader's nesting,
        // cutting 60's parse; 7's second step parses 60 again, higher up, and 90 leads to 5.
        yield return new(
            "a member of a holder too deep for its reach met through a /Length chain",
            AlikeHolderTooDeepForItsReach(8),
            PdfReaderLimits.Default with { MaxNestedLoads = 8 },
            [[new(6)], [new(90)], [new(60)], [new(50)], [new(95)], [new(90), new(6)], [new(60), new(6)]]);
    }

    /// <summary>
    /// Gives the data of object stream 5, holding 50 as <c>7 0 R</c> read through a PNG predictor of 12 columns, and as
    /// <c>77 0 R</c> without one: its last Flate step's data is a row tag, 0, then <c>50 0 77 0 R </c>, and its <c>/First</c>
    /// is 6, which the tag, left in place when no predictor reads it, moves a byte. Compressed as many times as
    /// <paramref name="flates"/> says, the last but one step's data predicted when <paramref name="predicted"/> says so.
    /// </summary>
    internal static byte[] HolderWithPredictedMember(int flates, bool predicted)
    {
        byte[] data = [0, .. "50 0 77 0 R "u8.ToArray()];
        data = HostileInputTests.Compress(data);

        for (var step = 1; step < flates; step++)
        {
            data = HostileInputTests.Compress(predicted && step == 1 ? PngRows(data, 12) : data);
        }

        return data;
    }

    /// <summary>Gives <paramref name="data"/> as the rows of a PNG predictor of <paramref name="columns"/> bytes, each tagged 0.</summary>
    internal static byte[] PngRows(byte[] data, int columns)
    {
        var rows = (data.Length + columns - 1) / columns;
        var predicted = new byte[rows * (columns + 1)];

        for (var row = 0; row < rows; row++)
        {
            var length = Math.Min(columns, data.Length - (row * columns));
            data.AsSpan(row * columns, length).CopyTo(predicted.AsSpan((row * (columns + 1)) + 1));

            // Past the data, the last row is padded with blanks, which follow the last object.
            predicted.AsSpan((row * (columns + 1)) + 1 + length, columns - length).Fill((byte)' ');
        }

        return predicted;
    }

    /// <summary>
    /// Object stream 19, holding 10, <c>(ten)</c>, and 11, takes <paramref name="entries"/> — its <c>/N</c>, or its
    /// <c>/Filter</c>, from 7, <paramref name="seven"/> —, which plain object stream 5 holds. 5's row points a byte before its
    /// header, and object 3's at offset 1, where no object is, so that a validation rebuilds the index, which places 5 where
    /// its header starts. Where <paramref name="looping"/> says so, 5 takes its <c>/Length</c> from stream 40, whose
    /// <c>/Length</c> is 41, whose <c>/Length</c> is 40 again. Where <paramref name="listed"/> says not, the chain's index has
    /// no row for 5, which only the rebuild finds.
    /// </summary>
    internal static byte[] HolderARebuildPlacesAByteOff(string entries, string seven, bool looping, bool listed = true)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, Catalog), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [3] = (1, 1, 0),
        };
        var (five, fiveFirst) = ObjectStreamData((7, seven));
        var length = looping ? "40 0 R" : five.Length.ToString(CultureInfo.InvariantCulture);
        var at = file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First {fiveFirst} /Length {length} >>\nstream\n{five}\nendstream")) - 1;

        if (listed)
        {
            rows[5] = (1, at, 0);
        }

        rows[40] = (1, file.Object(40, "<< /Length 41 0 R >>\nstream\nx\nendstream"), 0);
        rows[41] = (1, file.Object(41, "<< /Length 40 0 R >>\nstream\nx\nendstream"), 0);
        var (members, first) = ObjectStreamData((10, "(ten)"), (11, "(eleven)"));
        var data = entries.Contains("/Filter", StringComparison.Ordinal) ? Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes(members))) : members;
        rows[19] = (1, file.Object(19, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm {entries} /First {first} /Length {data.Length} >>\nstream\n{data}\nendstream")), 0);
        rows[7] = (2, 5, 0);
        rows[10] = (2, 19, 0);
        rows[11] = (2, 19, 1);
        file.CrossReferenceStream(50, 51, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Object stream 7 holds 5, <c>1</c>, and 6, and its two Flate steps take their parameters from streams 50 and 60. 50
    /// heads streams by <c>/Length</c>, the last naming 60, met at the load two short of <paramref name="maxLoads"/>, the
    /// reader's nesting; 60's <c>/Length</c> is 90, which object stream 9 holds, reading <c>5 0 R</c>. 9 takes its
    /// <c>/N</c> from 95, which object stream 11 holds, so that its decoding reaches three loads deep.
    /// </summary>
    internal static byte[] AlikeHolderTooDeepForItsReach(int maxLoads)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [60] = ("/Length 90 0 R", "x"u8.ToArray()),
            [11] = FlateObjectStream(string.Empty, (95, "1")),
        };
        var nine = FlateObjectStream(string.Empty, (90, "5 0 R"));
        objects[9] = (nine.Entries.Replace("/N 1", "/N 95 0 R", StringComparison.Ordinal), nine.Data);
        var chain = maxLoads - 5;

        for (var stream = 0; stream <= chain; stream++)
        {
            objects[stream == 0 ? 50 : 300 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream < chain ? 301 + stream : 60)} 0 R"), "x"u8.ToArray());
        }

        var (data, first) = ObjectStreamData((5, "1"), (6, "(six)"));
        objects[7] = (
            string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 2 /First {first} /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [50 0 R 60 0 R]"),
            HostileInputTests.Compress(HostileInputTests.Compress(Encoding.Latin1.GetBytes(data))));
        return StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [90] = (9, 0), [95] = (11, 0) });
    }

    /// <summary>
    /// Gives the data of an object stream holding <paramref name="members"/>, each followed by a blank, and where its first
    /// object starts in it, past the header that lists them.
    /// </summary>
    internal static (string Data, int First) ObjectStreamData(params (int Number, string Body)[] members)
    {
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (number, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{number} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        return (header.ToString() + contents, header.Length);
    }

    /// <summary>
    /// Gives the entries and the data of an object stream holding <paramref name="members"/>, Flate-compressed, its
    /// dictionary holding <paramref name="entries"/> besides its own, <c>@L</c> standing for the data's length.
    /// </summary>
    internal static (string Entries, byte[]? Data) FlateObjectStream(string entries, params (int Number, string Body)[] members)
    {
        var (data, first) = ObjectStreamData(members);
        return (
            string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N {members.Length} /First {first} /Length @L /Filter /FlateDecode {entries}"),
            HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
    }

    /// <summary>
    /// Writes a file of catalog 1, an empty page tree 2, <paramref name="objects"/> — each a dictionary's entries and, for a
    /// stream, its data, <c>@L</c> in the entries standing for the data's length —, the objects <paramref name="members"/>
    /// places in object streams, and a cross-reference stream after them.
    /// </summary>
    internal static byte[] StreamsAndMembers(SortedDictionary<int, (string Entries, byte[]? Data)> objects, Dictionary<int, (int Stream, int Index)> members)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, Catalog), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        foreach (var (number, (entries, data)) in objects)
        {
            rows[number] = (1, data is null
                ? file.Object(number, entries)
                : file.Object(number, $"<< {entries.Replace("@L", data.Length.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"), 0);
        }

        foreach (var (number, (stream, index)) in members)
        {
            rows[number] = (2, stream, index);
        }

        var size = rows.Keys.Max() + 1;
        file.CrossReferenceStream(size, size + 1, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Object stream 6, holding 7, <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>, compressed once, and taking its parameters from
    /// <paramref name="parameters"/>; with <paramref name="others"/> besides, and 50 in 5.
    /// </summary>
    private static byte[] ReadingFifty(SortedDictionary<int, (string Entries, byte[]? Data)> others, string filters = "/FlateDecode", string parameters = "50 0 R", byte[]? data = null)
    {
        others[6] = ($"/Type /ObjStm /N 1 /First 4 /Length @L /Filter {filters} /DecodeParms {parameters}", data ?? HostileInputTests.Compress("7 0\n<< /Predictor 1 >>\n"u8.ToArray()));
        return StreamsAndMembers(others, new() { [50] = (5, 0), [7] = (6, 0) });
    }

    /// <summary>
    /// The file of the review of #312's closing: object stream 5 takes its last Flate step's predictor from stream 20,
    /// <c>/Predictor 12 /Columns 12</c>, whose <c>/Length</c> is <paramref name="length"/>; 6 takes the same stream as its
    /// first step's parameters, and 50 as its second's.
    /// </summary>
    internal static byte[] NullBefore(string length) =>
        ReadingFifty(
            new()
            {
                [20] = ($"/Predictor 12 /Columns 12 /Length {length}", "rr"u8.ToArray()),
                [5] = ("/Type /ObjStm /N 1 /First 6 /Length @L /Filter /FlateDecode /DecodeParms 20 0 R", HolderWithPredictedMember(1, predicted: false)),
            },
            "[/FlateDecode /FlateDecode]",
            "[20 0 R 50 0 R]",
            HostileInputTests.Compress(PngRows(HostileInputTests.Compress("7 0\n<< /Predictor 1 >>\n"u8.ToArray()), 12)));

    /// <summary>
    /// Object stream 5 takes its own dictionary as its parameters, <c>/Predictor 12 /Columns 12</c>, and its <c>/Length</c>
    /// from <paramref name="length"/>: itself, <c>5 0 R</c>; stream 30, whose <c>/Length</c> names 5, <c>30 0 R</c>; or,
    /// empty, the length of its data.
    /// </summary>
    internal static byte[] OwnLength(string length)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [5] = ($"/Type /ObjStm /N 1 /First 6 /Length {(length.Length > 0 ? length : "@L")} /Filter /FlateDecode /DecodeParms 5 0 R /Predictor 12 /Columns 12", HolderWithPredictedMember(1, predicted: false)),
        };

        if (length == "30 0 R")
        {
            objects[30] = ("/Length 5 0 R", "x"u8.ToArray());
        }

        return ReadingFifty(objects);
    }

    /// <summary>
    /// Object stream 5 takes <c>/Predictor 12 /Columns 12</c> as its parameters, from its own dictionary when
    /// <paramref name="ownParameters"/> says so, written directly otherwise, and its <c>/Length</c> from 60, written in the
    /// file, <c>100 0 R</c>; streams 100 onward, <paramref name="streams"/> of them, each take their <c>/Length</c> from the
    /// next, the last from 5.
    /// </summary>
    internal static byte[] OwnLengthThrough(int streams, bool ownParameters)
    {
        var parameters = ownParameters ? "5 0 R /Predictor 12 /Columns 12" : "<< /Predictor 12 /Columns 12 >>";
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [5] = ("/Type /ObjStm /N 1 /First 6 /Length 60 0 R /Filter /FlateDecode /DecodeParms " + parameters, HolderWithPredictedMember(1, predicted: false)),
            [60] = ("100 0 R", null),
        };

        for (var stream = 0; stream < streams; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < streams ? 101 + stream : 5)} 0 R"), "x"u8.ToArray());
        }

        return ReadingFifty(objects);
    }

    /// <summary>
    /// Object stream 5 takes both its Flate steps' parameters from stream 20, <c>/Predictor 12 /Columns 12</c>, whose
    /// <c>/Length</c> leads through streams 100 onward, <paramref name="links"/> of them, each naming the next, the last
    /// naming 20.
    /// </summary>
    internal static byte[] ReentryAt(int links)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [20] = ("/Predictor 12 /Columns 12 /Length 100 0 R", "rr"u8.ToArray()),
            [5] = ("/Type /ObjStm /N 1 /First 6 /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [20 0 R 20 0 R]", HolderWithPredictedMember(2, predicted: true)),
        };

        for (var link = 0; link < links; link++)
        {
            objects[100 + link] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(link == links - 1 ? 20 : 101 + link)} 0 R"), "x"u8.ToArray());
        }

        return ReadingFifty(objects);
    }

    /// <summary>
    /// Object stream 5 runs five Flate steps, taking their parameters from 21, 24, 25, 22 and 22: 21's <c>/Length</c> names
    /// stream 22, <c>/Predictor 12 /Columns 12</c>, whose own leads through 62 streams back to 22; 24 and 25 each head
    /// <paramref name="spacers"/> streams by <c>/Length</c>, which a cache of 64 objects lets go of 22 past.
    /// </summary>
    internal static byte[] Reparsed(int spacers)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [21] = ("/Length 22 0 R", "pp"u8.ToArray()),
            [22] = ("/Predictor 12 /Columns 12 /Length 100 0 R", "rr"u8.ToArray()),
            [24] = (spacers > 0 ? "/Length 300 0 R" : "/Length 2", "ss"u8.ToArray()),
            [25] = (spacers > 0 ? "/Length 400 0 R" : "/Length 2", "ss"u8.ToArray()),
            [5] = (
                "/Type /ObjStm /N 1 /First 6 /Length @L /Filter [/FlateDecode /FlateDecode /FlateDecode /FlateDecode /FlateDecode] /DecodeParms [21 0 R 24 0 R 25 0 R 22 0 R 22 0 R]",
                HolderWithPredictedMember(5, predicted: true)),
        };

        for (var link = 0; link < 62; link++)
        {
            objects[100 + link] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(link == 61 ? 22 : 101 + link)} 0 R"), "x"u8.ToArray());
        }

        foreach (var head in (int[])[300, 400])
        {
            for (var spacer = 0; spacer < spacers; spacer++)
            {
                objects[head + spacer] = (spacer == spacers - 1 ? "/Length 1" : string.Create(CultureInfo.InvariantCulture, $"/Length {head + 1 + spacer} 0 R"), "y"u8.ToArray());
            }
        }

        return ReadingFifty(objects);
    }

    /// <summary>
    /// Object stream 3, holding 8, takes its <c>/Length</c> from stream 140, which heads streams 141 to 201 by
    /// <c>/Length</c>, the last naming stream 20, <c>/Predictor 12 /Columns 12</c>, whose own <c>/Length</c> names 140;
    /// object stream 5 takes both its Flate steps' parameters from 20.
    /// </summary>
    internal static byte[] NestCut()
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [3] = ("/Type /ObjStm /N 1 /First 4 /Length 140 0 R /Filter /FlateDecode", HostileInputTests.Compress("8 0\n<< >>\n"u8.ToArray())),
            [20] = ("/Predictor 12 /Columns 12 /Length 140 0 R", "rr"u8.ToArray()),
            [5] = ("/Type /ObjStm /N 1 /First 6 /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [20 0 R 20 0 R]", HolderWithPredictedMember(2, predicted: true)),
        };

        for (var stream = 140; stream <= 201; stream++)
        {
            objects[stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream == 201 ? 20 : stream + 1)} 0 R"), "x"u8.ToArray());
        }

        objects[6] = ("/Type /ObjStm /N 1 /First 4 /Length @L /Filter /FlateDecode /DecodeParms 50 0 R", HostileInputTests.Compress("7 0\n<< /Predictor 1 >>\n"u8.ToArray()));
        return StreamsAndMembers(objects, new() { [50] = (5, 0), [7] = (6, 0), [8] = (3, 0) });
    }

    /// <summary>
    /// Object stream 7 holds 5 and 6, and takes its parameters from 50, which 9 holds, <c>5 0 R</c>; 9 takes its own from
    /// 101, which object stream 100 holds; <paramref name="holders"/> object streams, 100, 102 and so on, each hold one
    /// object, <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>, and take their parameters from the next one's, the last none. When
    /// <paramref name="throughLength"/> says so, 9 takes its <c>/Length</c> from 101 instead, its <c>/Filter</c> from 14,
    /// <c>/FlateDecode</c>, which object stream 13 holds, and its <c>/DecodeParms</c> from 12, which object stream 11 holds;
    /// 11 and 13 need nothing. When <paramref name="colorsHeldApart"/> says so, 101 is <c>&lt;&lt; /Predictor 12 /Colors 16 0 R
    /// &gt;&gt;</c>, object stream 15 holds 16, <c>1</c>, which needs nothing, and 9's data is predicted as they say.
    /// </summary>
    internal static byte[] HolderChain(int holders, bool throughLength = false, bool colorsHeldApart = false)
    {
        var (nine, nineFirst) = ObjectStreamData((50, "5 0 R"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = throughLength
                ? (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {nineFirst} /Length 101 0 R /Filter 14 0 R /DecodeParms 12 0 R"), HostileInputTests.Compress(Encoding.Latin1.GetBytes(nine)))
                : FlateObjectStream("/DecodeParms 101 0 R", (50, "5 0 R")),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) };

        if (throughLength)
        {
            objects[11] = FlateObjectStream(string.Empty, (12, "<< /Predictor 1 >>"));
            objects[13] = FlateObjectStream(string.Empty, (14, "/FlateDecode"));
            (members[12], members[14]) = ((11, 0), (13, 0));
        }

        if (colorsHeldApart)
        {
            // 9's data is written as the rows of a PNG predictor of one byte, which 101 and 16 make it.
            objects[9] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {nineFirst} /Length @L /Filter /FlateDecode /DecodeParms 101 0 R"), HostileInputTests.Compress(PngRows(Encoding.Latin1.GetBytes(nine), 1)));
            objects[15] = FlateObjectStream(string.Empty, (16, "1"));
            members[16] = (15, 0);
        }

        for (var holder = 0; holder < holders; holder++)
        {
            var number = 100 + (2 * holder);
            var parameters = holder + 1 < holders ? string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {number + 3} 0 R") : string.Empty;
            objects[number] = FlateObjectStream(parameters, (number + 1, holder == 0 && colorsHeldApart ? "<< /Predictor 12 /Colors 16 0 R >>" : "<< /Predictor 1 >>"));
            members[number + 1] = (number, 0);
        }

        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Object stream 3, written as it is, holds 4, and takes its <c>/Length</c> from stream 100, which heads streams 101 to
    /// 160 by <c>/Length</c>, the last naming object stream 9, whose <c>/Length</c> is 180, written in the file,
    /// <c>100 0 R</c>; 9 holds 50, <c>5 0 R</c>; 7 holds 5 and 6, and takes its parameters from 50. When
    /// <paramref name="deeper"/> says so, 160 names 9 through 181, written in the file, and 9's <c>/Length</c> is stream 190,
    /// whose own is 180. When <paramref name="entering"/> says so as well, object stream 11 holds 12, <c>14 0 R</c>, and takes
    /// its parameters from stream 102; 13 holds 14, and takes its parameters from 12. When <paramref name="flattened"/> says
    /// so, 3 takes its parameters from 100 as well, Flate-compressed.
    /// </summary>
    internal static byte[] NestBackToAHolder(bool deeper = false, bool entering = false, bool flattened = false)
    {
        var (three, threeFirst) = ObjectStreamData((4, "<< >>"));
        var nine = HostileInputTests.Compress(Encoding.Latin1.GetBytes(ObjectStreamData((50, "5 0 R")).Data));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [3] = flattened
                ? (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {threeFirst} /Length 100 0 R /Filter /FlateDecode /DecodeParms 100 0 R"), HostileInputTests.Compress(Encoding.Latin1.GetBytes(three)))
                : (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {threeFirst} /Length 100 0 R"), Encoding.Latin1.GetBytes(three)),
            [7] = FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {ObjectStreamData((50, "5 0 R")).First} /Length {(deeper ? 190 : 180)} 0 R /Filter /FlateDecode"), nine),
            [180] = ("100 0 R", null),
        };

        for (var stream = 100; stream <= 160; stream++)
        {
            objects[stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream < 160 ? stream + 1 : deeper ? 181 : 9)} 0 R"), "ab"u8.ToArray());
        }

        if (deeper)
        {
            objects[181] = ("9 0 R", null);
            objects[190] = ("/Length 180 0 R", "ab"u8.ToArray());
        }

        var members = new Dictionary<int, (int Stream, int Index)> { [4] = (3, 0), [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) };

        if (entering)
        {
            objects[11] = FlateObjectStream("/DecodeParms 102 0 R", (12, "14 0 R"));
            objects[13] = FlateObjectStream("/DecodeParms 12 0 R", (14, "<< /Predictor 1 >>"));
            members[12] = (11, 0);
            members[14] = (13, 0);
        }

        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Object stream 7 holds 5, <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>, and 6, <c>8 0 R</c>, and takes its parameters from
    /// stream 100, <c>/Predictor 1</c>, which heads <paramref name="nest"/> streams by <c>/Length</c>, the last naming 50,
    /// which 9 holds; 9 takes its parameters from 5; 11 holds 8, and takes its parameters from 6.
    /// </summary>
    internal static byte[] NeedAtTheCut(int nest)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = FlateObjectStream("/DecodeParms 100 0 R", (5, "<< /Predictor 1 >>"), (6, "8 0 R")),
            [9] = FlateObjectStream("/DecodeParms 5 0 R", (50, "2")),
            [11] = FlateObjectStream("/DecodeParms 6 0 R", (8, "<< /Predictor 1 >>")),
        };

        for (var stream = 0; stream < nest; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Predictor 1 /Length {(stream + 1 < nest ? 101 + stream : 50)} 0 R"), "ab"u8.ToArray());
        }

        return StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [50] = (9, 0), [8] = (11, 0) });
    }

    /// <summary>
    /// Object stream 7 holds 5 and 6, and takes its parameters from 50, which 9 holds, <c>5 0 R</c>; 9 takes its own from
    /// stream 300, <c>/Predictor 1</c>, which heads <paramref name="nest"/> streams by <c>/Length</c>, the last written
    /// directly.
    /// </summary>
    internal static byte[] NestBelow(int nest)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = FlateObjectStream("/DecodeParms 300 0 R", (50, "5 0 R")),
        };

        for (var stream = 0; stream < nest; stream++)
        {
            var length = stream + 1 < nest ? string.Create(CultureInfo.InvariantCulture, $"{301 + stream} 0 R") : "2";
            objects[300 + stream] = ("/Predictor 1 /Length " + length, "ab"u8.ToArray());
        }

        return StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) });
    }

    /// <summary>
    /// #312's file: object stream 7 holds 5 and 6, and takes its parameters from 100, directly or through 99, written in the
    /// file; 9 holds 100, <c>5 0 R</c>, and takes its own from 170, which 11 holds, <c>171 0 R</c>; 171, written in the file,
    /// is <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>. When <paramref name="parameters"/> ends with 170, object stream 3, walked
    /// first, takes its parameters from 170 as well; when it ends with a third, 11 takes its own from 180, which 13 holds,
    /// needing nothing.
    /// </summary>
    internal static byte[] LoopThroughAHolder(string parameters)
    {
        var throughNinetyNine = parameters.Contains("99", StringComparison.Ordinal);
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = FlateObjectStream(throughNinetyNine ? "/DecodeParms 99 0 R" : "/DecodeParms 100 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = FlateObjectStream("/DecodeParms 170 0 R", (100, "5 0 R")),
            [11] = FlateObjectStream(parameters.EndsWith("a third", StringComparison.Ordinal) ? "/DecodeParms 180 0 R" : string.Empty, (170, "171 0 R")),
            [171] = ("<< /Predictor 1 >>", null),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [5] = (7, 0), [6] = (7, 1), [100] = (9, 0), [170] = (11, 0) };

        if (throughNinetyNine)
        {
            objects[99] = ("100 0 R", null);
        }

        if (parameters.EndsWith("170", StringComparison.Ordinal))
        {
            objects[3] = FlateObjectStream("/DecodeParms 170 0 R", (4, "<< >>"));
            members[4] = (3, 0);
        }

        if (parameters.EndsWith("a third", StringComparison.Ordinal))
        {
            objects[13] = FlateObjectStream(string.Empty, (180, "<< /Predictor 1 >>"));
            members[180] = (13, 0);
        }

        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// The files of #313: object stream 6 holds 31, and takes its <c>/Length</c> from 20; 21 holds 7 and 20, <c>0</c>, and
    /// takes its <c>/First</c> from 31, so that 6 and 21 need each other; 19 holds 10 and 11, and takes from 7 its
    /// <c>/Type</c>, its <c>/Filter</c> or its <c>/DecodeParms</c> — with <paramref name="key"/> "an entry", a hex filter
    /// over data whose undecoded bytes list no member.
    /// </summary>
    internal static byte[] ValueHeldOnALoop(string key)
    {
        var (seven, nineteenEntries, nineteenData) = key switch
        {
            "/Type" => ("/ObjStm", "/Type 7 0 R", Encoding.Latin1.GetBytes(ObjectStreamData((10, "(ten)"), (11, "(eleven)")).Data)),
            "/Filter" => ("/FlateDecode", "/Type /ObjStm /Filter 7 0 R", HostileInputTests.Compress(Encoding.Latin1.GetBytes(ObjectStreamData((10, "(ten)"), (11, "(eleven)")).Data))),
            "/DecodeParms" => ("<< /Predictor 12 /Columns 4 >>", "/Type /ObjStm /Filter /FlateDecode /DecodeParms 7 0 R", HostileInputTests.Compress(PredictedUp(Encoding.Latin1.GetBytes(ObjectStreamData((10, "(ten)"), (11, "(eleven)")).Data), 4))),
            _ => ("/ASCIIHexDecode", "/Type /ObjStm /Filter 7 0 R", Encoding.Latin1.GetBytes(Convert.ToHexString(Encoding.Latin1.GetBytes(ObjectStreamData((10, "(ten)"), (11, "(eleven)")).Data)) + ">")),
        };
        var first = ObjectStreamData((10, "(ten)"), (11, "(eleven)")).First;
        var (loop, loopFirst) = ObjectStreamData((7, seven), (20, "0"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [6] = ("/Type /ObjStm /N 1 /First 5 /Length 20 0 R", "31 0 9 "u8.ToArray()),
            [21] = ("/Type /ObjStm /N 2 /First 31 0 R /Length @L", Encoding.Latin1.GetBytes(loop)),
            [19] = (string.Create(CultureInfo.InvariantCulture, $"{nineteenEntries} /N 2 /First {first} /Length @L"), nineteenData),
        };
        objects[6] = (objects[6].Entries, Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"31 0 {loopFirst} ")));
        return StreamsAndMembers(objects, new() { [31] = (6, 0), [7] = (21, 0), [20] = (21, 1), [10] = (19, 0), [11] = (19, 1) });

        // Writes data as a PNG predictor of /Columns columns writes it with Up, one row a filter byte and the differences.
        static byte[] PredictedUp(byte[] data, int columns)
        {
            var rows = (data.Length + columns - 1) / columns;
            var padded = new byte[rows * columns];
            data.CopyTo(padded, 0);
            Array.Fill(padded, (byte)' ', data.Length, padded.Length - data.Length);
            var output = new byte[rows * (columns + 1)];

            for (var row = 0; row < rows; row++)
            {
                output[row * (columns + 1)] = 2;

                for (var column = 0; column < columns; column++)
                {
                    var above = row == 0 ? 0 : padded[((row - 1) * columns) + column];
                    output[(row * (columns + 1)) + 1 + column] = (byte)(padded[(row * columns) + column] - above);
                }
            }

            return output;
        }
    }

    /// <summary>
    /// A file of #163's: object stream 7 holds 5 and 6, and takes its parameters from 170; 9, written as it is,
    /// holds 171, a string holding <c>endstream</c>, and 170, <c>5 0 R</c>, its <c>/Length</c> taken from 50, the true
    /// length; streams 100 onward, <paramref name="nest"/> of them, each take their <c>/Length</c> from the next, the last
    /// from 170. Read first, 100 makes the reader parse 9 at its deepest load, where 50 is cut: 9 ends at the
    /// <c>endstream</c> inside its data, and 170 reads as null there, and whole from a shallower place.
    /// </summary>
    internal static byte[] Shallow(int nest)
    {
        var (nine, first) = ObjectStreamData((171, "(\nendstream\nendobj\n)"), (170, "5 0 R"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = FlateObjectStream("/DecodeParms 170 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 2 /First {first} /Length 50 0 R"), Encoding.Latin1.GetBytes(nine)),
            [50] = (nine.Length.ToString(CultureInfo.InvariantCulture), null),
        };

        for (var stream = 0; stream < nest; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < nest ? 101 + stream : 170)} 0 R"), "ab"u8.ToArray());
        }

        return StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [171] = (9, 0), [170] = (9, 1) });
    }

    /// <summary>
    /// A file of #163's: object stream 5 takes both its Flate steps' parameters from
    /// stream 20, <c>/Predictor 12 /Columns 12</c>, whose <c>/Length</c> leads through streams 100 onward,
    /// <paramref name="nest"/> of them, each naming the next, the last naming 30, written in the file, <c>20 0 R</c>. With 62,
    /// a read of 50 loads 30 at the 65th load, which the reader's nesting cuts, whatever its cache kept of 30 from a read
    /// before.
    /// </summary>
    internal static byte[] CachedPastTheCut(int nest)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [20] = ("/Predictor 12 /Columns 12 /Length 100 0 R", "rr"u8.ToArray()),
            [5] = ("/Type /ObjStm /N 1 /First 6 /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [20 0 R 20 0 R]", HolderWithPredictedMember(2, predicted: true)),
            [30] = ("20 0 R", null),
        };

        for (var stream = 0; stream < nest; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < nest ? 101 + stream : 30)} 0 R"), "x"u8.ToArray());
        }

        return ReadingFifty(objects);
    }

    /// <summary>
    /// Object stream 7, written as it is, holds 5, 2, and 6, and takes its <c>/N</c> from stream 100, which heads
    /// <paramref name="streams"/> streams by <c>/Length</c>, the last naming 180, written in the file, <c>170 0 R</c>; 9 holds
    /// 171, a string holding <c>endstream</c> when <paramref name="endstreamInside"/> says so, and 170, <c>5 0 R</c>, its
    /// <c>/Length</c> taken from 50, the true length, when <paramref name="indirectLength"/> says so, or, when
    /// <paramref name="loopingLength"/> says so, from 60, written in the file, <c>61 0 R</c>, 61 naming 60 in turn.
    /// </summary>
    internal static byte[] Edge(int streams, bool indirectLength, bool endstreamInside, bool loopingLength = false)
    {
        var (nine, first) = ObjectStreamData((171, endstreamInside ? "(\nendstream\nendobj\n)" : "(...................)"), (170, "5 0 R"));
        var (seven, sevenFirst) = ObjectStreamData((5, "2"), (6, "<< /Title (six) >>"));
        var length = loopingLength ? "60 0 R" : indirectLength ? "50 0 R" : "@L";
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 100 0 R /First {sevenFirst} /Length @L"), Encoding.Latin1.GetBytes(seven)),
            [9] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 2 /First {first} /Length {length}"), Encoding.Latin1.GetBytes(nine)),
            [50] = (nine.Length.ToString(CultureInfo.InvariantCulture), null),
            [180] = ("170 0 R", null),
        };

        if (loopingLength)
        {
            objects[60] = ("61 0 R", null);
            objects[61] = ("60 0 R", null);
        }

        for (var stream = 0; stream < streams; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < streams ? 101 + stream : 180)} 0 R"), "ab"u8.ToArray());
        }

        return StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [171] = (9, 0), [170] = (9, 1) });
    }

    /// <summary>
    /// Object stream 7, written as it is, holds 5, 2, and 6, and takes its <c>/N</c> from stream 100, which heads
    /// <paramref name="streams"/> streams by <c>/Length</c>, the last naming 180, written in the file, <c>170 0 R</c>; 9 holds
    /// 170, <c>5 0 R</c> read through a PNG predictor of 12 columns, <c>55 0 R</c> without one, and takes its parameters from
    /// 70, which 11 holds. When <paramref name="third"/> says so, 70 is <c>&lt;&lt; /Predictor 12 /Columns 12 &gt;&gt;</c>
    /// read through the same predictor, which 11 takes from 72, which 13 holds, and broken without it; otherwise 70 is
    /// <c>71 0 R</c>, and 71, written in the file, the predictor.
    /// </summary>
    internal static byte[] ThroughARun(int streams, bool third = false)
    {
        const string Predictor = "<< /Predictor 12 /Columns 12 >>";
        var (seven, sevenFirst) = ObjectStreamData((5, "2"), (6, "<< /Title (six) >>"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 100 0 R /First {sevenFirst} /Length @L"), Encoding.Latin1.GetBytes(seven)),
            [9] = ("/Type /ObjStm /N 1 /First 7 /Length @L /Filter /FlateDecode /DecodeParms 70 0 R", HostileInputTests.Compress([0, .. "170 0 55 0 R"u8.ToArray()])),
            [180] = ("170 0 R", null),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [5] = (7, 0), [6] = (7, 1), [170] = (9, 0), [70] = (11, 0) };

        if (third)
        {
            objects[11] = ("/Type /ObjStm /N 1 /First 5 /Length @L /Filter /FlateDecode /DecodeParms 72 0 R", HostileInputTests.Compress(PngRows(Encoding.Latin1.GetBytes("70 0 " + Predictor), 12)));
            objects[13] = FlateObjectStream(string.Empty, (72, Predictor));
            members[72] = (13, 0);
        }
        else
        {
            objects[11] = FlateObjectStream(string.Empty, (70, "71 0 R"));
            objects[71] = (Predictor, null);
        }

        for (var stream = 0; stream < streams; stream++)
        {
            objects[100 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < streams ? 101 + stream : 180)} 0 R"), "ab"u8.ToArray());
        }

        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Object stream 16 holds 41 and takes its predictor from 40, which 14 holds, <c>41 0 R</c>. 14 takes its own from 1101,
    /// the first of 29 objects written in the file, each naming the next, the last naming 1010, which names 1001; 1001 names
    /// 1002, 1002 names 1003, which object stream 2002 holds, and 1003 names 1004, an integer. 14's decoding loads 32 objects
    /// of that chain, the last 1002, and never 1003. 2002 heads <paramref name="ladder"/> object streams, each taking its
    /// predictor from an object the next holds, so that its decoding reaches as many levels deeper. Streams 10 to 13, walked
    /// first, have the walk keep runs of the chain: 10, whose predictor leads through 30 objects to one 30 holds, naming 1010,
    /// the run of 1010 alone, the last its chain loads; 11, whose predictor leads through two objects to one 31 holds, naming
    /// 1101, the run of 1101 to 1129, as many as its chain has left; 12 and 13, whose predictor is 1001, the run of 1001 to
    /// 1003, once 12 has worked out 2002's standing.
    /// </summary>
    internal static byte[] RunPastTheLoadsLeft(int ladder)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [1001] = ("1002 0 R", null),
            [1002] = ("1003 0 R", null),
            [1004] = ("1", null),
            [1010] = ("1001 0 R", null),
            [1401] = ("1402 0 R", null),
            [1402] = ("1403 0 R", null),
            [10] = FlateObjectStream("/DecodeParms << /Predictor 1201 0 R >>", (50, "<< >>")),
            [11] = FlateObjectStream("/DecodeParms << /Predictor 1401 0 R >>", (51, "<< >>")),
            [12] = FlateObjectStream("/DecodeParms << /Predictor 1001 0 R >>", (52, "<< >>")),
            [13] = FlateObjectStream("/DecodeParms << /Predictor 1001 0 R >>", (53, "<< >>")),
            [14] = FlateObjectStream("/DecodeParms << /Predictor 1101 0 R >>", (40, "41 0 R")),
            [16] = FlateObjectStream("/DecodeParms << /Predictor 40 0 R >>", (41, "<< >>")),
            [30] = FlateObjectStream(string.Empty, (1300, "1010 0 R")),
            [31] = FlateObjectStream(string.Empty, (1403, "1101 0 R")),
        };
        var members = new Dictionary<int, (int Stream, int Index)>
        {
            [50] = (10, 0),
            [51] = (11, 0),
            [52] = (12, 0),
            [53] = (13, 0),
            [40] = (14, 0),
            [41] = (16, 0),
            [1300] = (30, 0),
            [1403] = (31, 0),
        };

        for (var link = 1; link <= 29; link++)
        {
            objects[1100 + link] = (string.Create(CultureInfo.InvariantCulture, $"{(link < 29 ? 1101 + link : 1010)} 0 R"), null);
        }

        for (var link = 1; link <= 30; link++)
        {
            objects[1200 + link] = (string.Create(CultureInfo.InvariantCulture, $"{(link < 30 ? 1201 + link : 1300)} 0 R"), null);
        }

        Ladder(objects, members, ladder, (1003, "1004 0 R"));
        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Object stream 16 holds 41 and takes its predictor from 40, which 14 holds, <c>41 0 R</c>. 14 takes its own from 1101,
    /// the first of 32 objects written in the file, each naming the next, the last naming 1003, which object stream 2002
    /// holds, and which names 1004, an integer: 14's decoding loads the 32, and never 1003. 2002 heads
    /// <paramref name="ladder"/> object streams, as in <see cref="RunPastTheLoadsLeft"/>. Streams 10 and 12, walked first,
    /// have the walk keep the run of 1101 to 1003, 33 objects: 10 takes its predictor from 1003, which works out 2002's
    /// standing, and 12 its <c>/Length</c> from 1101, which a <c>/Length</c> loads one object further than a value.
    /// </summary>
    internal static byte[] LengthRunPastTheLoadsLeft(int ladder)
    {
        var (twelve, first) = ObjectStreamData((52, "<< >>"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [1004] = ("1", null),
            [10] = FlateObjectStream("/DecodeParms << /Predictor 1003 0 R >>", (50, "<< >>")),
            [12] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Length 1101 0 R"), Encoding.Latin1.GetBytes(twelve)),
            [14] = FlateObjectStream("/DecodeParms << /Predictor 1101 0 R >>", (40, "41 0 R")),
            [16] = FlateObjectStream("/DecodeParms << /Predictor 40 0 R >>", (41, "<< >>")),
        };
        var members = new Dictionary<int, (int Stream, int Index)>
        {
            [50] = (10, 0),
            [52] = (12, 0),
            [40] = (14, 0),
            [41] = (16, 0),
        };

        for (var link = 1; link <= 32; link++)
        {
            objects[1100 + link] = (string.Create(CultureInfo.InvariantCulture, $"{(link < 32 ? 1101 + link : 1003)} 0 R"), null);
        }

        Ladder(objects, members, ladder, (1003, "1004 0 R"));
        return StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Adds <paramref name="ladder"/> object streams from 2002 on, the kth, 2000 + 2k, holding 2001 + 2k, an integer, and
    /// taking its predictor from the object the next holds, so that the first one's decoding reaches as many levels deeper;
    /// the first also holds <paramref name="first"/>, after its integer.
    /// </summary>
    internal static void Ladder(SortedDictionary<int, (string Entries, byte[]? Data)> objects, Dictionary<int, (int Stream, int Index)> members, int ladder, params (int Number, string Body)[] first)
    {
        for (var holder = 1; holder <= ladder; holder++)
        {
            var number = 2000 + (2 * holder);
            var entries = holder < ladder ? string.Create(CultureInfo.InvariantCulture, $"/DecodeParms << /Predictor {number + 3} 0 R >>") : string.Empty;
            objects[number] = holder == 1 ? FlateObjectStream(entries, [(number + 1, "1"), .. first]) : FlateObjectStream(entries, (number + 1, "1"));
            members[number + 1] = (number, 0);
        }

        for (var index = 0; index < first.Length; index++)
        {
            members[first[index].Number] = (2002, index + 1);
        }
    }

    /// <summary>
    /// Object stream 7 holds 5, <c>&lt;&lt; /Predictor 10 /Columns 12 &gt;&gt;</c>, 6 and 8, and takes its parameters from
    /// 100, which the chain's index places in 9, <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>, needing nothing. A later object 9,
    /// which no row places, holds 100 through a PNG predictor of 12 columns it takes from 5: <c>8 0 R</c> read through it,
    /// <c>88 0 R</c> without. The row of 30 leads nowhere, so that a load of it rebuilds the index, which finds the later 9.
    /// When <paramref name="laterOnly"/> says so, the chain's row places 9 at the later definition, and there is no 30.
    /// </summary>
    internal static byte[] RedefinedHolder(bool laterOnly)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, Catalog), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, Flate(7, "5 0 6 32 8 51 ", "<< /Predictor 10 /Columns 12 >> << /Title (six) >> << /Predictor 1 >> ", "/N 3 /DecodeParms 100 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [8] = (2, 7, 2),
            [100] = (2, 9, 0),
        };

        var chain = Flate(9, "100 0 ", "<< /Predictor 1 >> ", "/N 1");
        var later = file.Object(9, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 7 /Filter /FlateDecode /DecodeParms 5 0 R /Length {LaterNine.Length} >>\nstream\n{LaterNine}\nendstream"));
        rows[9] = (1, laterOnly ? later : chain, 0);

        if (!laterOnly)
        {
            rows[30] = (1, 1, 0);
            rows[31] = (2, 30, 0);
        }

        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
        return file.Bytes;

        long Flate(int number, string header, string members, string entries)
        {
            var data = Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes(header + members)));
            return file.Object(
                number,
                string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm {entries} /First {header.Length} /Filter /FlateDecode /Length {data.Length} >>\nstream\n{data}\nendstream"));
        }
    }

    /// <summary>
    /// Gives the reads a generated file of <see cref="GeneratedHolders"/> is read with before validating: each holder's
    /// object, the stream judged and its objects, the streams of predictors, and some of them in turn.
    /// </summary>
    internal static PdfObjectId[][] GeneratedReads =>
    [
        [new(50)], [new(51)], [new(52)], [new(3)], [new(4)], [new(6)], [new(7)], [new(8)], [new(20)], [new(21)],
        [new(50), new(7)], [new(51), new(8)], [new(20), new(7)], [new(21), new(52), new(7)], [new(7), new(50)], [new(52), new(51), new(50)],
    ];

    /// <summary>
    /// Writes a file drawn from <paramref name="seed"/>, of the parts that make what an object stream's decoding gives
    /// depend on what the reader read before (#312). Object stream 6 holds 7 and 8, and takes its two Flate steps'
    /// parameters from a stream of predictor, a nest of streams or nothing, then from an object of one of the holders 3, 4
    /// and 5. Holder <c>3 + i</c> holds <c>50 + i</c>, which reads as 7, 8 or 9 — 9 written in the file — where its second
    /// Flate step reads a predictor of 12 columns, and as a number no object has where it does not; it takes its first step's
    /// parameters from nothing, a stream of predictor, a nest or another holder's object, and its second's from a predictor
    /// written directly, a stream of predictor or another holder's object. Streams of predictor 20 and 21 take their
    /// <c>/Length</c> from 2, themselves, each other, a link to themselves, a nest of 1, 30, 61, 62 or 63 streams leading
    /// back to them, or a holder's object; nests 100, 200 and 300 end at a stream of predictor, at 2, or at a holder's
    /// object.
    /// </summary>
    internal static byte[] GeneratedHolders(int seed)
    {
        var random = new Random(seed);
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [9] = ("<< /Predictor 1 >>", null),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [7] = (6, 0), [8] = (6, 1) };

        string Holder() => string.Create(CultureInfo.InvariantCulture, $"{50 + random.Next(3)} 0 R");

        string Nest(int head)
        {
            var count = (int[])[1, 30, 61, 62, 63];
            var length = count[random.Next(count.Length)];
            var last = random.Next(3) switch
            {
                0 => string.Create(CultureInfo.InvariantCulture, $"{20 + random.Next(2)} 0 R"),
                1 => "2",
                _ => Holder(),
            };

            for (var stream = 0; stream < length; stream++)
            {
                objects[head + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream + 1 < length ? $"{head + stream + 1} 0 R" : last)}"), "x"u8.ToArray());
            }

            return string.Create(CultureInfo.InvariantCulture, $"{head} 0 R");
        }

        for (var predictor = 0; predictor < 2; predictor++)
        {
            var number = 20 + predictor;
            var length = random.Next(6) switch
            {
                0 => "2",
                1 => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"),
                2 => string.Create(CultureInfo.InvariantCulture, $"{40 + predictor} 0 R"),
                3 => string.Create(CultureInfo.InvariantCulture, $"{30 + predictor} 0 R"),
                4 => Nest(1000 + (100 * predictor)),
                _ => Holder(),
            };
            objects[number] = ($"/Predictor 12 /Columns 12 /Length {length}", "rr"u8.ToArray());
            objects[30 + predictor] = (string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"), null);
        }

        // 40 names 21 and 41 names 20, which each other's /Length reach through them.
        objects[40] = ("21 0 R", null);
        objects[41] = ("20 0 R", null);

        for (var holder = 0; holder < 3; holder++)
        {
            var first = random.Next(4) switch
            {
                0 => "null",
                1 => string.Create(CultureInfo.InvariantCulture, $"{20 + random.Next(2)} 0 R"),
                2 => Nest(100 * (holder + 1)),
                _ => Holder(),
            };
            var second = random.Next(3) switch
            {
                0 => "<< /Predictor 12 /Columns 12 >>",
                1 => string.Create(CultureInfo.InvariantCulture, $"{20 + random.Next(2)} 0 R"),
                _ => Holder(),
            };
            var target = 7 + random.Next(3);
            var data = HostileInputTests.Compress(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\0{50 + holder} 0 {target}{target} 0 R ")));
            data = HostileInputTests.Compress(first is "20 0 R" or "21 0 R" ? PngRows(data, 12) : data);
            objects[3 + holder] = ($"/Type /ObjStm /N 1 /First 6 /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [{first} {second}]", data);
            members[50 + holder] = (3 + holder, 0);
        }

        var parameters = random.Next(3) switch
        {
            0 => "null",
            1 => string.Create(CultureInfo.InvariantCulture, $"{20 + random.Next(2)} 0 R"),
            _ => Nest(500),
        };
        var (six, sixFirst) = ObjectStreamData((7, "<< /Predictor 1 >>"), (8, "<< /Predictor 1 >>"));
        objects[6] = (
            string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 2 /First {sixFirst} /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [{parameters} {Holder()}]"),
            HostileInputTests.Compress(HostileInputTests.Compress(Encoding.Latin1.GetBytes(six))));
        return StreamsAndMembers(objects, members);
    }

    /// <summary>The data of the later object 9 of <see cref="RedefinedHolder"/>: a row tag, then 100's header and value.</summary>
    private static string LaterNine => Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes("\0" + "100 0 88 0 R")));
}
