using System.Globalization;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>A CFF font made part by part, sound unless a test has it otherwise.</summary>
internal sealed class CffFile
{
    private static readonly Dictionary<string, byte[]> Operators = new(StringComparer.Ordinal)
    {
        ["hstem"] = [1],
        ["vstem"] = [3],
        ["vmoveto"] = [4],
        ["rlineto"] = [5],
        ["hlineto"] = [6],
        ["vlineto"] = [7],
        ["rrcurveto"] = [8],
        ["callsubr"] = [10],
        ["return"] = [11],
        ["endchar"] = [14],
        ["hstemhm"] = [18],
        ["hintmask"] = [19],
        ["cntrmask"] = [20],
        ["rmoveto"] = [21],
        ["hmoveto"] = [22],
        ["vstemhm"] = [23],
        ["rcurveline"] = [24],
        ["rlinecurve"] = [25],
        ["vvcurveto"] = [26],
        ["hhcurveto"] = [27],
        ["callgsubr"] = [29],
        ["vhcurveto"] = [30],
        ["hvcurveto"] = [31],
        ["dotsection"] = [12, 0],
        ["and"] = [12, 3],
        ["or"] = [12, 4],
        ["not"] = [12, 5],
        ["abs"] = [12, 9],
        ["add"] = [12, 10],
        ["sub"] = [12, 11],
        ["div"] = [12, 12],
        ["neg"] = [12, 14],
        ["eq"] = [12, 15],
        ["drop"] = [12, 18],
        ["put"] = [12, 20],
        ["get"] = [12, 21],
        ["ifelse"] = [12, 22],
        ["random"] = [12, 23],
        ["mul"] = [12, 24],
        ["sqrt"] = [12, 26],
        ["dup"] = [12, 27],
        ["exch"] = [12, 28],
        ["index"] = [12, 29],
        ["roll"] = [12, 30],
        ["hflex"] = [12, 34],
        ["flex"] = [12, 35],
        ["hflex1"] = [12, 36],
        ["flex1"] = [12, 37],
    };

    /// <summary>Gets the glyphs' charstrings; glyph 0 draws nothing.</summary>
    public List<byte[]> Glyphs { get; init; } = [Code("endchar")];

    /// <summary>Gets the subroutines every glyph may call.</summary>
    public List<byte[]> Global { get; init; } = [];

    /// <summary>Gets the subroutines the glyphs of each Font DICT may call: one list for a font keyed by names.</summary>
    public List<List<byte[]>> Local { get; init; } = [[]];

    /// <summary>Gets the default width and the nominal one of each Font DICT.</summary>
    public List<(int Default, int Nominal)> Widths { get; init; } = [(500, 600)];

    /// <summary>Gets the character set: its bytes, or null for the one <see cref="PredefinedSet"/> names.</summary>
    public byte[]? Set { get; init; }

    public int PredefinedSet { get; init; }

    /// <summary>Gets the encoding: its bytes, or null for the one <see cref="PredefinedEncoding"/> names.</summary>
    public byte[]? Encoding { get; init; }

    public int PredefinedEncoding { get; init; }

    /// <summary>Gets what says which Font DICT each glyph has; null for a font keyed by names.</summary>
    public byte[]? Select { get; init; }

    /// <summary>Gets what is added to the Top DICT.</summary>
    public byte[] Top { get; init; } = [];

    /// <summary>Gets the font's name.</summary>
    public string Name { get; init; } = "Hand-Made";

    /// <summary>Gets what is added to each Private DICT.</summary>
    public byte[] Private { get; init; } = [];

    /// <summary>Gets how many bytes an offset of the charstrings' INDEX takes.</summary>
    public int OffsetSize { get; init; } = 2;

    /// <summary>Writes a charstring from its numbers and the names of its operators; <c>#</c> and hexadecimal digits are bytes as they are.</summary>
    public static byte[] Code(string text) => [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(token =>
        token[0] == '#' ? Convert.FromHexString(token.AsSpan(1))
        : Operators.TryGetValue(token, out var bytes) ? bytes
        : token.Contains('.', StringComparison.Ordinal) ? [255, .. FontFile.Longs((long)(double.Parse(token, CultureInfo.InvariantCulture) * 65536))]
        : [28, .. FontFile.Words(int.Parse(token, CultureInfo.InvariantCulture))])];

    /// <summary>Writes a DICT's integers, each on five bytes, and their operator.</summary>
    public static byte[] Entry(int code, params int[] operands) =>
        [.. operands.SelectMany(operand => (byte[])[29, .. FontFile.Longs(operand)]), .. code >= 0x0C00 ? (byte[])[12, (byte)code] : [(byte)code]];

    /// <summary>Writes an INDEX of objects.</summary>
    public static byte[] Index(IReadOnlyCollection<byte[]> objects, int offsetSize = 2)
    {
        if (objects.Count == 0)
        {
            return [0, 0];
        }

        var offsets = new List<byte>();
        var at = 1;

        foreach (var length in objects.Select(item => item.Length).Append(0))
        {
            offsets.AddRange(FontFile.Longs(at)[^offsetSize..]);
            at += length;
        }

        return [.. FontFile.Words(objects.Count), (byte)offsetSize, .. offsets, .. objects.SelectMany(item => item)];
    }

    /// <summary>Gives the font's bytes.</summary>
    public byte[] ToArray()
    {
        // The parts the DICTs place follow the Top DICT, whose length does not depend on where they lie.
        var parts = Parts(new int[6 + (2 * Widths.Count)]);
        var places = new int[parts.Count];
        var at = Start(new int[parts.Count]).Length;

        for (var i = 0; i < parts.Count; i++)
        {
            places[i] = at;
            at += parts[i].Length;
        }

        return [.. Start(places), .. Parts(places).SelectMany(part => part)];
    }

    private byte[] Start(int[] places)
    {
        byte[] top =
        [
            .. Select is null ? [] : Entry(0x0C1E, 391, 392, 0), .. Top, .. Entry(15, Set is null ? PredefinedSet : places[0]),
            .. Entry(16, Encoding is null ? PredefinedEncoding : places[1]), .. Entry(17, places[2]),
            .. Select is null ? Entry(18, PrivateLength, places[5]) : [.. Entry(0x0C24, places[4]), .. Entry(0x0C25, places[3])],
        ];
        return [1, 0, 4, 2, .. Index([System.Text.Encoding.ASCII.GetBytes(Name)]), .. Index([top]), .. Index([]), .. Index(Global)];
    }

    private int PrivateLength => Private.Length + Entry(20, 0).Length + Entry(21, 0).Length + Entry(19, 0).Length;

    private List<byte[]> Parts(int[] places) =>
    [
        Set ?? [], Encoding ?? [], Index(Glyphs, OffsetSize), Select ?? [],
        Select is null ? [] : Index([.. Widths.Select((_, i) => Entry(18, PrivateLength, places[5 + (2 * i)]))]),
        .. Widths.SelectMany((width, i) => (byte[][])
        [
            [.. Private, .. Entry(20, width.Default), .. Entry(21, width.Nominal), .. Entry(19, Local[i].Count == 0 ? 0 : PrivateLength)],
            Local[i].Count == 0 ? [] : Index(Local[i]),
        ]),
        [],
    ];
}
