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
