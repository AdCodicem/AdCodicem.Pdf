namespace AdCodicem.Pdf.Html;

/// <summary>
/// The engine's guards: bounds on what a document may make it do, set against hostile input, which a sound document can nonetheless exceed. Immutable, and
/// safe to share.
/// </summary>
/// <remarks>
/// Every guard is active by default. Reaching one keeps what fits within it and is reported as a warning under a <c>limit.*</c> code, or the one the guard names, of
/// <see cref="Diagnostics.PdfDiagnosticCode"/>, whose message names the property that lifts it; with <see cref="PdfRenderOptions.ThrowOnLimit"/> it throws
/// <see cref="Diagnostics.PdfLimitExceededException"/> instead.
/// </remarks>
public sealed record PdfRenderLimits
{
    /// <summary>Gets the guards in force when none are given.</summary>
    public static PdfRenderLimits Default { get; } = new();

    /// <summary>Gets every guard at the most the engine can count. For documents the application trusts.</summary>
    public static PdfRenderLimits Unbounded { get; } = new()
    {
        MaxDocumentLength = int.MaxValue,
        MaxNodes = int.MaxValue,
        MaxBoxDepth = int.MaxValue,
        MaxPages = int.MaxValue,
        MaxLayoutPasses = int.MaxValue,
        MaxTableColumns = int.MaxValue,
        MaxSelectorMatchingSteps = int.MaxValue,
        MaxSelectorDepth = int.MaxValue,
        MaxShapingStepsPerCharacter = int.MaxValue,
        MaxCustomPropertyExpansion = int.MaxValue,
        MaxResourceCount = int.MaxValue,
        MaxResourceLength = int.MaxValue,
        MaxTotalResourceLength = int.MaxValue,
        MaxTotalStylesheetLength = int.MaxValue,
        MaxImportDepth = int.MaxValue,
    };

    /// <summary>
    /// Gets how long a document may be, or each of its sections where it is given in sections: in characters for a text, in bytes for a file or a stream;
    /// 32 Mi (33,554,432) by default. What comes after is not read, and <see cref="Diagnostics.PdfDiagnosticCode.LimitDocumentLength"/> reported.
    /// </summary>
    /// <remarks>
    /// The text its stylesheets add is counted as well, apart and in characters, with the counters they ask for: what goes past as many, for the document or for each of its sections, is left out, and reported too.
    /// A document is held whole while it is laid out, and weighs many times its text then.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxDocumentLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxDocumentLength));
            field = value;
        }
    } = 32 * 1024 * 1024;

    /// <summary>
    /// Gets how many elements and attributes a document may have, or each of its sections where it is given in sections, and how many comments beside them;
    /// 1,000,000 by default. What comes after is not read, and <see cref="Diagnostics.PdfDiagnosticCode.LimitNodes"/> reported.
    /// </summary>
    /// <remarks>
    /// Those HTML adds count too: where <c>&lt;b&gt;</c> is not closed, each paragraph after it has one of its own. So a short document can ask for millions.
    /// Comments are counted apart: a document may have as many of them as of the others. So are, each time they are laid out again, the floats and the positioned elements
    /// that go on from a page to the next, and what is cut in them: past as many, what is left of them is left out.
    /// So are, in tables, the places that have no cell of their own: those a
    /// <c>rowspan</c> takes in the rows under its own, and, where borders are collapsed, those that only a <c>col</c> is in. A few bytes for a cell and a few for a row can ask for
    /// millions of them. The rows that come after are not shown.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxNodes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxNodes));
            field = value;
        }
    } = 1_000_000;

    /// <summary>
    /// Gets how deep the elements of a document may be nested, its <c>html</c> element being the first; 512 by default. Those deeper are laid out side by side
    /// under the last allowed, and <see cref="Diagnostics.PdfDiagnosticCode.LimitBoxDepth"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxBoxDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxBoxDepth));
            field = value;
        }
    } = 512;

    /// <summary>
    /// Gets how many pages a document may have; 100,000 by default. What comes after the last is left out, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitPages"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxPages
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxPages));
            field = value;
        }
    } = 100_000;

    /// <summary>
    /// Gets how many times a document may be laid out; 4 by default. It is once, unless its text says how many pages there are, by <c>counter(pages)</c>: it is then laid
    /// out again with their number until that is what it says. Past it the document stays as it is, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LayoutForwardReferenceUnsettled"/> is reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxLayoutPasses
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxLayoutPasses));
            field = value;
        }
    } = 4;

    /// <summary>
    /// Gets how many columns a table may have, each that a <c>colspan</c> takes counted; 10,000 by default. Those past it are not shown, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitTableColumns"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxTableColumns
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxTableColumns));
            field = value;
        }
    } = 10_000;

    /// <summary>
    /// Gets how many steps matching the selectors of the stylesheets with the elements of a document, or of each section of one, and making the styles of these, may take; 50,000,000 by default. Past it, a selector
    /// with a combinator or with others in it (<c>:has()</c>, <c>:is()</c>, <c>:not()</c>, <c>:nth-child(… of …)</c>, <c>&amp;</c> in a nested rule) matches nothing, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitSelectorCost"/> is reported; once as many more were taken, no selector matches
    /// any more. The element this happens at keeps the rules found for it. From there on a <c>style</c> attribute
    /// that goes back in the cascade (<c>revert</c>, <c>revert-layer</c>) finds nothing, a custom property registered as not inherited is, and a unit of a font not
    /// measured yet has the usual proportions.
    /// </summary>
    /// <remarks>
    /// A step is an element read beside the one a selector is for, or a selector of a list tried: <c>:has()</c> asks for the most. Trying a rule on an element
    /// takes an eighth of one or more, and looking for a text in a long attribute more, by their lengths. A rule that matches takes one more, and a style that no
    /// other element has takes its own: an eighth or more for each rule and declaration it is made from, more for a variable, for what <c>revert</c> passes over, and for a font to measure.
    /// At <see cref="int.MaxValue"/> it bounds nothing.
    /// The <c>@page</c> rules asked of the pages are counted apart, and may take as many: past it, a page and those that follow have none.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxSelectorMatchingSteps
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxSelectorMatchingSteps));
            field = value;
        }
    } = 50_000_000;

    /// <summary>
    /// Gets how deep the selectors of the stylesheets may be within each other, as <c>:not(:is(a))</c> is two deep, and how deep rules may be nested in each
    /// other; 32 by default. What is deeper is left out, with the selector it is in, and <see cref="Diagnostics.PdfDiagnosticCode.LimitSelectorDepth"/> reported.
    /// </summary>
    /// <remarks>
    /// At most 10,000 levels are read whatever the value, which is more than browsers read; past them,
    /// <see cref="Diagnostics.PdfDiagnosticCode.CssSelectorUnsupported"/> is reported.
    /// To <c>@supports selector()</c>, a selector too deep is one that is not supported: that is the answer, and
    /// nothing is reported.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxSelectorDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxSelectorDepth));
            field = value;
        }
    } = 32;

    /// <summary>
    /// Gets how many steps a font's tables of layout (<c>GSUB</c>, <c>GPOS</c>, <c>kern</c>), which choose and place its glyphs, may ask for a character of a text; 2,000 by default. A text in a font that asks for
    /// more is drawn without them: without ligatures or kerning, and with letters that do not join in a script that joins them. <see cref="Diagnostics.PdfDiagnosticCode.LimitShapingCost"/> is reported.
    /// </summary>
    /// <remarks>
    /// A step is a thousand glyphs compared with what a rule looks for, or what takes as long. It is counted from what the tables may ask for, which is far above what is done for most texts: the heaviest font known asks for some 500 a
    /// character, and most for far fewer. Above the default, the limits on the tables themselves, such as how many lookups one has, grow in proportion; below, they stay. At
    /// <see cref="int.MaxValue"/> nothing is counted, and a font made for it may hold a render for hours, past a cancellation.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxShapingStepsPerCharacter
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxShapingStepsPerCharacter));
            field = value;
        }
    } = 2000;

    /// <summary>
    /// Gets how much CSS a value may have once its <c>var()</c> are replaced, in tokens, a long text counting as several; 65,536 by default. A longer one is not
    /// valid: its property has its inherited or initial value, and <see cref="Diagnostics.PdfDiagnosticCode.LimitCustomPropertyExpansion"/> is reported.
    /// </summary>
    /// <remarks>
    /// Custom properties that each name the one before twice double at every step: thirty short lines ask for a billion tokens. All the elements of a document, or of a section of one,
    /// have 64 times the limit together for the values that are made for each of them, those of 32 tokens or fewer not counted: what <c>var()</c> are replaced
    /// by, the custom properties an element does not share, those registered with a type, and lists in units of the font. A value that is one <c>var()</c> alone
    /// is not made again, and may be as long as what it names.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxCustomPropertyExpansion
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxCustomPropertyExpansion));
            field = value;
        }
    } = 65_536;

    /// <summary>
    /// Gets how many resources a document may ask for, those refused and those not found counted; 1,024 by default. Those after are not asked for, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitResourceCount"/> reported.
    /// </summary>
    /// <remarks>A resource asked for again is counted once. What a <c>data:</c> address holds is part of what names it, and counts in none of the limits on resources.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxResourceCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxResourceCount));
            field = value;
        }
    } = 1024;

    /// <summary>
    /// Gets how many bytes a resource may have; 32 Mi (33,554,432) by default. A longer one is left out whole, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitResourceLength"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxResourceLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxResourceLength));
            field = value;
        }
    } = 32 * 1024 * 1024;

    /// <summary>
    /// Gets how many bytes the resources of a document may have together; 512 Mi (536,870,912) by default. One that goes past is left out whole, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitResourceTotalLength"/> reported. What is read counts, kept or not: of one that a stream gives without saying
    /// its length, what is read before it is found too long, or before it fails.
    /// </summary>
    /// <remarks>They are held until the render ends, so that an address gives the same bytes wherever it is named.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxTotalResourceLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxTotalResourceLength));
            field = value;
        }
    } = 512 * 1024 * 1024;

    /// <summary>
    /// Gets how long the stylesheets of a document may be together, or those of the head of its sections, of each of them, or of the options: in characters for a
    /// text, in bytes for what is loaded or what a <c>data:</c> address holds; 8 Mi (8,388,608) by default. One that goes past is left out whole, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitStylesheetTotalLength"/> reported.
    /// </summary>
    /// <remarks>
    /// Each counts as often as it is named or imported, since its rules apply each time, and weighs many times its text. What a <c>style</c> element and a
    /// <c>data:</c> address hold counts too, and so does, each time one is named, the address it is relative to.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxTotalStylesheetLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxTotalStylesheetLength));
            field = value;
        }
    } = 8 * 1024 * 1024;

    /// <summary>
    /// Gets how many stylesheets may import one another, one below the other, under one the document names or has; 8 by default. Those deeper are left out, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitImportDepth"/> reported.
    /// </summary>
    /// <remarks>A stylesheet that imports itself, or one that imports it, is left out whatever the limit.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxImportDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxImportDepth));
            field = value;
        }
    } = 8;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfRenderLimitsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these limits, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfRenderLimitsBuilder ToBuilder() => new(this);
}
