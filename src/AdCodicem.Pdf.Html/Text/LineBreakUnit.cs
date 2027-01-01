namespace AdCodicem.Pdf.Html.Text;

/// <summary>A character and the marks on it, which the rules take as one (UAX #14, LB9).</summary>
/// <param name="Class">The class the rules take it by, once what the style asks is done.</param>
/// <param name="Traits">What else the rules ask of it.</param>
/// <param name="CodePoint">The character; -1 for an edge of the text.</param>
/// <param name="End">Past its last UTF-16 unit.</param>
/// <param name="LastCodePoint">The last of its marks; the character where it has none.</param>
/// <param name="Given">The class Unicode gives it.</param>
/// <param name="Style">Its style.</param>
internal readonly record struct LineBreakUnit(
    LineBreakClass Class,
    LineBreakTraits Traits,
    int CodePoint,
    int End,
    int LastCodePoint,
    LineBreakClass Given,
    LineBreakStyle Style)
{
    /// <summary>Gets what is before the first character of a text, and after the last: each rule that names either of them names a space too.</summary>
    public static LineBreakUnit Edge => new(LineBreakClass.SP, LineBreakTraits.None, -1, 0, -1, LineBreakClass.SP, default);

    /// <summary>Gets whether it is no character.</summary>
    public bool IsEdge => CodePoint < 0;

    /// <summary>Gets whether it is an East Asian one: LB19a, LB21a and LB30.</summary>
    public bool IsEastAsian => (Traits & LineBreakTraits.EastAsian) != 0;

    /// <summary>Gets whether it ends a line: LB4 and LB5.</summary>
    public bool IsNewline => Class is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL;

    /// <summary>Gets whether it is a letter or a digit of a word that the line does not part.</summary>
    public bool IsAlphanumeric =>
        Class is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU && (Traits & (LineBreakTraits.Letter | LineBreakTraits.Digit)) != 0;

    /// <summary>Gets whether it is an ideograph to Unicode, or a letter that <c>word-break: break-all</c> takes for one; not a sign that the looser rules take for one.</summary>
    public bool IsIdeograph =>
        Class == LineBreakClass.ID && Given is LineBreakClass.ID or LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU or LineBreakClass.SA;

    /// <summary>Gets whether it is a prefix or a suffix that the looser rules part from its number in Chinese and in Japanese (CSS Text 3, 5.2).</summary>
    public bool IsLooseAffix =>
        (Traits & LineBreakTraits.Broad) != 0 && Style is { Strictness: LineStrictness.Loose, IsChineseOrJapanese: true };

    /// <summary>Gets whether it is a letter a syllable of a Brahmic script is built on, or what stands for one: LB28a.</summary>
    public bool IsSyllableBase => Class is LineBreakClass.AK or LineBreakClass.AS || (Traits & LineBreakTraits.DottedCircle) != 0;

    /// <summary>Gets whether <c>word-break: keep-all</c> keeps it with a neighbor of which the same is true (CSS Text 3, 5.1).</summary>
    public bool IsKept =>
        (Traits & LineBreakTraits.Letter) != 0
        || Given is LineBreakClass.AL or LineBreakClass.NU or LineBreakClass.ID or LineBreakClass.EB or LineBreakClass.EM;

    /// <summary>Gets whether it is of a script whose words only a dictionary tells apart.</summary>
    public bool IsSoutheastAsian => Given == LineBreakClass.SA;

    /// <summary>Gets whether its last mark puts the next letter under it or beside it: the one of Myanmar, of Khmer or of Tai Tham (Indic_Syllabic_Category Invisible_Stacker).</summary>
    public bool StacksNext => LastCodePoint is 0x1039 or 0x17D2 or 0x1A60;
}
