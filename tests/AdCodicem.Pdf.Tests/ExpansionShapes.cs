using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Writes the files of #356: a stream whose dictionary takes a value from a member of an object stream, which a rebuild
/// takes in only as it expands the object streams, in every order the file's numbers can be met in.
/// </summary>
internal static class ExpansionShapes
{
    /// <summary>The shapes, each a stream that takes a value from a member: what it takes, and where the member lies.</summary>
    public static readonly string[] Names =
    [
        "/N",
        "/N, from a stream written after it",
        "/First",
        "/Filter",
        "/N, through an object written directly",
        "/Type",
        "a stream's /Length",
    ];

    /// <summary>Gives each shape with each order its numbers can be met in.</summary>
    public static TheoryData<string, string> WithOrders()
    {
        var data = new TheoryData<string, string>();

        foreach (var shape in Names)
        {
            foreach (var order in Orders(Numbers(shape)))
            {
                data.Add(shape, order);
            }
        }

        return data;
    }

    /// <summary>
    /// Gives the orders <paramref name="numbers"/> can be met in: as written, and each order of them, which an earlier
    /// definition of each, written first in that order, makes the order the scan meets them in.
    /// </summary>
    public static IEnumerable<string> Orders(int[] numbers)
    {
        yield return "as written";

        foreach (var permutation in Permutations(numbers))
        {
            yield return string.Join(' ', permutation);
        }
    }

    /// <summary>
    /// Writes the file of <paramref name="shape"/>, its numbers met in <paramref name="order"/>; where
    /// <paramref name="chain"/> is true, a classic table indexes the catalog, its page tree, and object 4 at the catalog's
    /// header, so that reading 4 rebuilds the index; otherwise the file has no index to read.
    /// </summary>
    public static byte[] File(string shape, string order, bool chain = false)
    {
        var file = new HandWrittenFile(version: "1.5");

        if (order != "as written")
        {
            foreach (var number in order.Split(' '))
            {
                file.Object(int.Parse(number, CultureInfo.InvariantCulture), "null");
            }
        }

        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = rows[1];
        (int Number, string Body)[] members = [(30, "(thirty)"), (31, "(thirty-one)")];

        switch (shape)
        {
            case "/N":
                file.Object(5, "1");
                file.ObjectStream(10, [(5, "2")]);
                file.Object(20, Stream(members, "/N 5 0 R"));
                break;
            case "/N, from a stream written after it":
                file.Object(5, "1");
                file.Object(20, Stream(members, "/N 5 0 R"));
                file.ObjectStream(10, [(5, "2")]);
                break;
            case "/First":
                file.Object(5, "0");
                file.ObjectStream(10, [(5, First(members).ToString(CultureInfo.InvariantCulture))]);
                file.Object(20, Stream(members, "/First 5 0 R"));
                break;
            case "/Filter":
                file.Object(5, "/FlateDecode");
                file.ObjectStream(10, [(5, "/ASCIIHexDecode")]);
                file.Object(20, Stream(members, "/Filter 5 0 R", hex: true));
                break;
            case "/N, through an object written directly":
                file.Object(12, "13 0 R");
                file.ObjectStream(10, [(13, "2")]);
                file.Object(20, Stream(members, "/N 12 0 R"));
                break;
            case "/Type":
                file.ObjectStream(10, [(7, "/ObjStm")]);
                file.Object(20, Stream(members, "/Type 7 0 R"));
                break;
            default:
                file.ObjectStream(10, [(9, "10")]);
                file.Object(8, "<< /Length 9 0 R >>\nstream\n0123456789\nendstream");
                break;
        }

        if (chain)
        {
            file.Table(5, rows, "/Size 5 /Root 1 0 R");
        }
        else
        {
            file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        }

        return file.Bytes;
    }

    /// <summary>
    /// Gives the entries object stream 20's dictionary is written with in <see cref="StreamNumberListedLater"/>, each with
    /// each order its numbers can be met in.
    /// </summary>
    public static TheoryData<string, string> StreamNumberListedLaterCases()
    {
        var data = new TheoryData<string, string>();

        foreach (var entries in (string[])["", "/Extends 99 0 R ", "/Extends [[[[99 0 R]]]] "])
        {
            foreach (var order in Orders([20, 10, 6]))
            {
                data.Add(entries, order);
            }
        }

        return data;
    }

    /// <summary>
    /// Writes object 6 directly, object stream 30 holding 7, object stream 10 holding 6 and 7, and object stream 20, its
    /// dictionary holding <paramref name="entries"/>, holding an object 10, their numbers met in <paramref name="order"/>; where
    /// <paramref name="chain"/> is true, a classic table indexes the catalog, its page tree, and object 4 at the catalog's
    /// header, so that reading 4 rebuilds the index; otherwise the file has no index to read.
    /// </summary>
    public static byte[] StreamNumberListedLater(string entries, string order, bool chain = false)
    {
        var file = new HandWrittenFile(version: "1.5");

        if (order != "as written")
        {
            foreach (var number in order.Split(' '))
            {
                file.Object(int.Parse(number, CultureInfo.InvariantCulture), "null");
            }
        }

        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = rows[1];
        file.Object(6, "(six written directly)");
        file.ObjectStream(30, [(7, "(seven in 30)")]);
        file.ObjectStream(10, [(6, "(six in 10)"), (7, "(seven in 10)")]);
        file.ObjectStream(20, [(10, "(ten in 20)")], entries);

        if (chain)
        {
            file.Table(5, rows, "/Size 5 /Root 1 0 R");
        }
        else
        {
            file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        }

        return file.Bytes;
    }

    /// <summary>
    /// Writes a chain of <paramref name="length"/> object streams, 41 and on, each but the first written taking its /N from
    /// a member of the stream written before it, 61 and on: 40 + <paramref name="length"/>, written first, lists
    /// 59 + <paramref name="length"/> under a direct /N; each stream 40 + k after it takes /N from 60 + k and lists
    /// 59 + k; and 41, written last, takes /N from 61 and lists 30 and 31. The file has no index to read.
    /// </summary>
    public static byte[] Chain(int length)
    {
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.ObjectStream(40 + length, [(59 + length, length == 2 ? "2" : "1")]);

        for (var k = length - 1; k > 1; k--)
        {
            file.Object(40 + k, Stream([(59 + k, k == 2 ? "2" : "1")], string.Create(CultureInfo.InvariantCulture, $"/N {60 + k} 0 R")));
        }

        file.Object(41, Stream([(30, "(thirty)"), (31, "(thirty-one)")], "/N 61 0 R"));
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        return file.Bytes;
    }

    /// <summary>
    /// Gives the numbers of <paramref name="shape"/> whose order matters: the object the stream takes a value from, or the
    /// one that leads to it, and the two streams.
    /// </summary>
    public static int[] Numbers(string shape) => shape switch
    {
        "/N, through an object written directly" => [12, 10, 20],
        "/Type" => [7, 10, 20],
        "a stream's /Length" => [9, 10, 8],
        _ => [5, 10, 20],
    };

    /// <summary>
    /// Writes object stream 20, holding <paramref name="members"/>, its dictionary holding <paramref name="entry"/> in
    /// place of the one it names — its /N, its /First, its /Type — or besides them, its data written in hexadecimal where
    /// <paramref name="hex"/> says so.
    /// </summary>
    private static string Stream((int Number, string Body)[] members, string entry, bool hex = false)
    {
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (member, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        var data = header.ToString() + contents;

        if (hex)
        {
            data = string.Concat(Encoding.Latin1.GetBytes(data).Select(each => each.ToString("X2", CultureInfo.InvariantCulture))) + ">";
        }

        var key = entry[..entry.IndexOf(' ', StringComparison.Ordinal)];
        var type = key == "/Type" ? entry : "/Type /ObjStm";
        var count = key == "/N" ? entry : string.Create(CultureInfo.InvariantCulture, $"/N {members.Length}");
        var first = key == "/First" ? entry : string.Create(CultureInfo.InvariantCulture, $"/First {header.Length}");
        var filter = key == "/Filter" ? " " + entry : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"<< {type} {count} {first}{filter} /Length {data.Length} >>\nstream\n{data}\nendstream");
    }

    /// <summary>Gives where the first of <paramref name="members"/> starts in object stream 20's data.</summary>
    private static int First((int Number, string Body)[] members)
    {
        var header = new StringBuilder();
        var offset = 0;

        foreach (var (member, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{member} {offset} ");
            offset += body.Length + 1;
        }

        return header.Length;
    }

    /// <summary>Gives every order of <paramref name="numbers"/>.</summary>
    private static IEnumerable<int[]> Permutations(int[] numbers)
    {
        if (numbers.Length <= 1)
        {
            yield return numbers;
            yield break;
        }

        for (var first = 0; first < numbers.Length; first++)
        {
            int[] rest = [.. numbers[..first], .. numbers[(first + 1)..]];

            foreach (var tail in Permutations(rest))
            {
                yield return [numbers[first], .. tail];
            }
        }
    }
}
