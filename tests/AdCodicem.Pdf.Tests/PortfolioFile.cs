using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>Builds a portfolio by hand: its collection dictionary, its own pages, and its members, each with its bytes.</summary>
internal sealed class PortfolioFile
{
    /// <summary>The object the first member's file specification is; its embedded file is the next.</summary>
    public const int FirstSpecification = 20;

    private readonly List<(string Key, string Specification, string Stream, byte[] Data)> _members = [];
    private readonly List<(int Number, string Body)> _objects = [];

    /// <summary>
    /// A portfolio of a text file, compressed, and a PDF of one page, whose index is damaged so that it lists no object for
    /// the text until an object it misplaces has it rebuilt: one entry free and another out of the file in a classic table,
    /// or six bytes missing from the rows of a cross-reference stream. The object misplaced in a table is the PDF's file,
    /// read with the members, or, where <paramref name="unread"/>, one nothing refers to.
    /// </summary>
    public static byte[] FoundOnceRebuilt(bool inStream, bool unread = false)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(a) 4 0 R (b) 5 0 R] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] >>")
            .WithObject(4, "<< /Type /Filespec /F (a.txt) /EF << /F 6 0 R >> >>")
            .WithObject(5, "<< /Type /Filespec /F (b.pdf) /EF << /F 7 0 R >> >>")
            .Stream(6, "/Type /EmbeddedFile /Filter /FlateDecode", Deflate("text"u8.ToArray()))
            .Stream(7, "/Type /EmbeddedFile", Pages(101))
            .WithObject(8, "<< >>");
        var file = inStream ? builder.BuildWithXRefStream(1) : builder.BuildClassic(1);
        var text = Encoding.Latin1.GetString(file);

        if (inStream)
        {
            // From the second byte of the sixth row, of seven bytes each.
            var cut = text.IndexOf("stream\n", text.LastIndexOf("/XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length + (5 * 7) + 1;
            return [.. file.AsSpan(0, cut), .. file.AsSpan(cut + 6)];
        }

        var rows = text.LastIndexOf("0000000000 65535 f", StringComparison.Ordinal);
        file[rows + (6 * 20) + 17] = (byte)'f';
        file[rows + ((unread ? 8 : 7) * 20) + 5] = (byte)'9';
        return file;
    }

    /// <summary>What the catalog's <c>/Collection</c> holds.</summary>
    public string Collection { get; set; } = string.Empty;

    /// <summary>What the catalog holds beside it.</summary>
    public string Catalog { get; set; } = string.Empty;

    /// <summary>The width of each of the portfolio's own pages, by which a page is told from another.</summary>
    public int[] Covers { get; set; } = [900];

    /// <summary>What each of its own pages holds beside its size.</summary>
    public string PageEntries { get; set; } = string.Empty;

    /// <summary>A document of a page of each width of <paramref name="widths"/>.</summary>
    public static byte[] Pages(params int[] widths) => new PortfolioFile { Covers = widths, Collection = null! }.Build();

    /// <summary>Adds a member stored as it is.</summary>
    public PortfolioFile Stored(string key, byte[] data, string specification = "", string stream = "")
    {
        _members.Add((key, specification, stream, data));
        return this;
    }

    /// <summary>Adds a member compressed by Flate.</summary>
    public PortfolioFile Deflated(string key, byte[] data, string specification = "")
    {
        _members.Add((key, specification, "/Filter /FlateDecode", Deflate(data)));
        return this;
    }

    /// <summary>Adds a member that names the embedded file of the member at <paramref name="index"/>.</summary>
    public PortfolioFile Same(string key, int index)
    {
        _members.Add((key, string.Create(CultureInfo.InvariantCulture, $"same {FirstSpecification + (2 * index) + 1}"), string.Empty, []));
        return this;
    }

    /// <summary>Adds an object of its own.</summary>
    public PortfolioFile WithObject(int number, string body)
    {
        _objects.Add((number, body));
        return this;
    }

    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();

        using (var stream = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            stream.Write(data);
        }

        return output.ToArray();
    }

    public byte[] Build()
    {
        var builder = new TestPdfBuilder();
        var names = new StringBuilder();

        for (var i = 0; i < _members.Count; i++)
        {
            var (key, specification, stream, data) = _members[i];
            var number = FirstSpecification + (2 * i);
            var file = number + 1;

            if (specification.StartsWith("same ", StringComparison.Ordinal))
            {
                (file, specification) = (int.Parse(specification[5..], CultureInfo.InvariantCulture), string.Empty);
            }
            else
            {
                builder.Stream(file, $"/Type /EmbeddedFile {stream}", data);
            }

            builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Filespec {specification} /EF << /F {file} 0 R >> >>"));
            names.Append(CultureInfo.InvariantCulture, $"({key}) {number} 0 R ");
        }

        foreach (var (number, body) in _objects)
        {
            builder.WithObject(number, body);
        }

        var kids = new StringBuilder();

        for (var i = 0; i < Covers.Length; i++)
        {
            kids.Append(CultureInfo.InvariantCulture, $"{1000 + i} 0 R ");
            builder.WithObject(1000 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /Resources << >> /MediaBox [0 0 {Covers[i]} 100] {PageEntries} >>"));
        }

        builder.WithObject(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {Covers.Length} /Kids [{kids}] >>"));
        builder.WithObject(
            1,
            $"<< /Type /Catalog /Pages 2 0 R {(Collection is null ? string.Empty : $"/Collection << {Collection} >>")} {(_members.Count == 0 ? string.Empty : $"/Names << /EmbeddedFiles << /Names [{names}] >> >>")} {Catalog} >>");
        return builder.BuildClassic(1);
    }
}
