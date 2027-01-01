namespace AdCodicem.Pdf.TestSupport;

/// <summary>The fonts of <c>tests/fonts</c>, whose <c>README.md</c> says where each comes from.</summary>
public static class TestFonts
{
    /// <summary>Noto Sans as its project publishes it: TrueType outlines, its characters in the first plane.</summary>
    public const string NotoSans = "NotoSans-Regular.ttf";

    /// <summary>Noto Sans without its Cyrillic, among others: small enough to be mutated.</summary>
    public const string NotoSansLatin = "NotoSans-Latin.ttf";

    /// <summary>Two faces of Noto Sans, Latin then Cyrillic, which share tables.</summary>
    public const string NotoSansCollection = "NotoSans-Collection.ttc";

    /// <summary>A sample of Noto Sans CJK: CFF outlines keyed by CID, two characters past the first plane, variation sequences.</summary>
    public const string NotoSansCjk = "NotoSansCJKjp-Sample.otf";

    /// <summary>The letters, the marks and the digits of Arabic in Noto Sans Arabic: they join, and some make a ligature.</summary>
    public const string NotoSansArabic = "NotoSansArabic-Sample.ttf";

    /// <summary>STIX as its project publishes it: CFF outlines keyed by name, letters past the first plane.</summary>
    public const string Stix = "STIX-Regular.otf";

    /// <summary>The Latin subset as WOFF 1.0.</summary>
    public const string NotoSansLatinWoff = "NotoSans-Latin.woff";

    /// <summary>The Latin subset as WOFF 2.0.</summary>
    public const string NotoSansLatinWoff2 = "NotoSans-Latin.woff2";

    /// <summary>The Latin subset as a WOFF 2.0 web font whose metrics are transformed as well as its outlines.</summary>
    public const string NotoSansLatinMetricsWoff2 = "NotoSans-Latin-Metrics.woff2";

    /// <summary>The collection as WOFF 2.0.</summary>
    public const string NotoSansCollectionWoff2 = "NotoSans-Collection.woff2";

    /// <summary>The CJK subset as WOFF 2.0.</summary>
    public const string NotoSansCjkWoff2 = "NotoSansCJKjp-Sample.woff2";

    /// <summary>Gets every face of the test fonts.</summary>
    public static IReadOnlyList<(string File, int Face)> Faces { get; } =
        [(NotoSans, 0), (NotoSansLatin, 0), (NotoSansCollection, 0), (NotoSansCollection, 1), (NotoSansCjk, 0), (Stix, 0)];

    /// <summary>Gives the path of a font of the directory.</summary>
    public static string PathOf(string file) => Path.Combine(Path.GetDirectoryName(Corpus.Root)!, "fonts", file);

    /// <summary>Reads a font of the directory.</summary>
    public static byte[] Read(string file) => File.ReadAllBytes(PathOf(file));
}
