using System.Globalization;
using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Holds what a mark draws to what the document it is put on claims: PDF/A's fonts, colors and transparency (ISO 19005-1, 6.2.3.3, 6.3.4
/// and 6.4; ISO 19005-2 and -3, 6.2.4.3, 6.2.10 and 6.2.11.4.1; ISO 19005-4, 6.2.4.3, 6.2.9 and 6.2.10.4.1), and PDF/UA's fonts and
/// language (ISO 14289-1, 7.2 and 7.21.4.1). What breaks a claim is refused, or remembered for the claim to be taken out, as the policy says.
/// </summary>
/// <remarks>
/// What a caller's drawing names of the document's own objects — an image, a form, a pattern — is the document's, and is not judged.
/// </remarks>
/// <param name="claimed">What the document claims, and what it is judged by.</param>
/// <param name="policy">What is done with what breaks a claim.</param>
/// <param name="isHeld">Whether the claim cannot be taken out of the document, which refuses what breaks it whatever <paramref name="policy"/> says.</param>
/// <param name="subject">What is judged, as what is said of it names it; a mark where it is null.</param>
internal sealed class ClaimJudge(DocumentClaims.Found claimed, PdfConformancePolicy policy, bool isHeld = false, ClaimSubject? subject = null) : IContentJudge
{
    private static readonly PdfName ColorSpace = PdfName.Get("ColorSpace");

    private readonly ConformanceClaims _claims = claimed.Claims;
    private readonly bool _isClaiming = claimed.Any;
    private readonly int _intent = claimed.IntentComponents;
    private readonly bool _statesLanguage = claimed.StatesLanguage;

    private readonly ClaimSubject _subject = subject ?? ClaimSubject.Mark;

    private PdfConformanceException? _refused;

    /// <summary>Gets what judges the marks of a document that claims nothing: every mark holds, and nothing is said of any, so that all such documents share it.</summary>
    public static ClaimJudge None { get; } = new(DocumentClaims.Found.None, PdfConformancePolicy.RefuseConformanceLoss);

    /// <summary>Gets why the PDF/A claim no longer holds; null while it does.</summary>
    public string? BrokenPdfA { get; private set; }

    /// <summary>Gets why the PDF/UA claim no longer holds; null while it does.</summary>
    public string? BrokenPdfUA { get; private set; }

    /// <summary>Gets whether what breaks a claim is let through, for the claim to be taken out.</summary>
    public bool Removes { get; } = policy == PdfConformancePolicy.RemoveBrokenClaims && !isHeld;

    /// <summary>Gets whether a claim no longer holds.</summary>
    public bool HasBroken => BrokenPdfA is not null || BrokenPdfUA is not null;

    /// <summary>Gets whether the document claims PDF/A-4, and still does.</summary>
    public bool KeepsPdfA4 => _claims.PdfAPart == 4 && BrokenPdfA is null;

    /// <summary>Gets whether the document claims PDF/UA, and still does.</summary>
    public bool KeepsPdfUA => _claims.PdfUAPart > 0 && BrokenPdfUA is null;

    /// <summary>Gives what a report says of the claims broken, <paramref name="left"/> being whether the metadata was left out whole.</summary>
    public IEnumerable<PdfOperationEntry> Entries(bool left)
    {
        foreach (var (claim, broken) in new[] { (_claims.PdfA, BrokenPdfA), (_claims.PdfUA, BrokenPdfUA) })
        {
            if (broken is not null)
            {
                yield return new PdfOperationEntry(_subject.ClaimRemoved, left
                    ? $"The {claim} claim no longer holds: {broken}. The metadata makes it in a packet that does not parse, which it cannot be taken out of: the metadata was left out."
                    : $"The {claim} claim was removed: {broken}.");
            }
        }
    }

    /// <summary>
    /// Has the claims fall for a drawing the save alone knows, where the save could not take them out.
    /// </summary>
    public void Unforeseen()
    {
        const string Reason = "what the drawing draws is known as the document is saved, when the claim could no longer be taken out of this metadata";
        BrokenPdfA ??= _claims.PdfAPart > 0 ? Reason : null;
        BrokenPdfUA ??= _claims.PdfUAPart > 0 ? Reason : null;
    }

    /// <summary>Judges what a mark says of itself: all but the files a stamp draws, and what its drawings draw.</summary>
    public void Judge(PdfMark mark)
    {
        if (!_isClaiming)
        {
            return;
        }

        if (mark.Opacity != PdfOpacity.Opaque)
        {
            Transparency("the mark's opacity");
        }

        switch (mark)
        {
            case PdfStamp stamp:
                Judge(stamp.Elements, stamp.Style, stamp.Frame);
                break;
            case PdfExhibitStamp exhibit:
                Judge(exhibit.Lines, exhibit.Style, exhibit.Frame);

                if (exhibit.PageNumbers is not null || exhibit.Separators is not null)
                {
                    Text(exhibit.Style, exhibit.PageNumbers is not null ? "the page number of the exhibit stamp" : "the separator page");
                }

                break;
            case PdfHeaderFooter lines:
                Text(lines.Style, "the header or the footer");
                break;
            case PdfBatesNumbering numbering:
                Text(numbering.Style, "the Bates number");
                break;
        }
    }

    /// <summary>Judges what an annotation says of itself: all but what its appearance draws, which is judged as it is drawn.</summary>
    /// <param name="annotation">What it says.</param>
    /// <param name="isPlaced">Whether it is given a place in the document's structure.</param>
    public void Judge(AnnotationSaying annotation, bool isPlaced)
    {
        if (!_isClaiming)
        {
            return;
        }

        if (annotation.Visibility != PdfVisibility.EverywhereAlike)
        {
            BreakPdfA("the annotation is not shown on the screen and on paper alike", "6.5.3", "6.3.2", "6.3.2", "show it everywhere");
        }

        if (annotation.Layer is not null && _claims.PdfAPart == 1)
        {
            BreakPdfA("the annotation is in a layer, and PDF/A-1 has none", "6.1.13", "", "", "put it in no layer");
        }

        if (annotation.Markup is { } markup)
        {
            if (markup.Opacity != PdfOpacity.Opaque)
            {
                Transparency("the annotation's opacity");
            }

            if (markup.Color is { } color)
            {
                Color(color, "the annotation");
                Colored();
            }
        }

        Structure(isPlaced);

        // Of what is put on a page, a link alone is no markup, and has an element of its own type.
        if (isPlaced && _claims.LacksAnnot && annotation.Markup is not null)
        {
            BreakPdfUA("the annotation is to be in an element of a type PDF/A-1a, which the document claims too, does not have", "7.18.1", "put none on it");
        }
    }

    /// <summary>Judges an annotation of a kind PDF/A-1 does not have.</summary>
    /// <param name="what">What it is, and that it is newer.</param>
    /// <param name="instead">What to do instead.</param>
    public void Newer(string what, string instead)
    {
        if (_isClaiming && _claims.PdfAPart == 1)
        {
            BreakPdfA($"the annotation is {what}, and PDF/A-1 is PDF 1.4", "6.5.2", "", "", instead);
        }
    }

    /// <summary>Judges a mark written as an annotation whose flags say that it is seen on paper or on the screen alone.</summary>
    /// <param name="isPlaced">Whether it is given a place in the document's structure.</param>
    public void SeenByFlags(bool isPlaced)
    {
        // Part 1 has no annotation of this type either.
        BreakPdfA("the mark is seen on paper or on the screen alone, as an annotation whose flags say so", "6.5.2 and 6.5.3", "6.3.2", "6.3.2", "have the mark seen everywhere (EverywhereAlike)");
        Structure(isPlaced);
    }

    /// <summary>Judges where a link leads, and its frame.</summary>
    /// <param name="link">The link.</param>
    /// <param name="value">What it leads there with.</param>
    /// <param name="document">The document.</param>
    public void Link(PdfLink link, PdfObject value, PdfDocument document)
    {
        if (!_isClaiming)
        {
            return;
        }

        if (link.Frame is { } frame)
        {
            Color(frame.Color, "the link's frame");
            Colored();
        }

        if (link.Target is PdfEmbeddedTarget && _claims.PdfAPart == 1)
        {
            BreakPdfA("the link opens an attachment, and PDF/A-1 has none", "6.6.1", "", "", "lead it elsewhere");
        }

        if (link.Target is PdfOtherTarget other && !IsAllowed(other.Action))
        {
            BreakPdfA("the link runs an action PDF/A forbids", "6.6.1", "6.5.1", "6.6.1", "lead it elsewhere");
        }

        if (_claims.PdfUAPart == 2
            && (link.Target is PdfPageTarget || (link.Target is PdfNamedDestinationTarget && document.Annotations.Targets().LacksElement(value))))
        {
            BreakPdfUA("the link leads to a place of the document, and names no structure element there", "8.8", "lead it to a named destination that names one");
        }
    }

    /// <summary>Tells whether PDF/A allows a link an action of <paramref name="action"/>'s type, those a target of its own says left out.</summary>
    private bool IsAllowed(PdfDictionary action) => action.GetName(PdfName.Get("S"))?.Value switch
    {
        "GoTo" or "GoToR" or "URI" or "Thread" or "SubmitForm" => true,
        "GoToE" => _claims.PdfAPart > 1,
        "JavaScript" or "RichMediaExecute" or "GoToDp" => _claims.PdfAPart == 4,
        "Named" => action.GetName(PdfName.Get("N"))?.Value is "NextPage" or "PrevPage" or "FirstPage" or "LastPage",
        _ => false,
    };

    /// <summary>Judges that an annotation has a color, its <c>/C</c>: PDF/A-1 has it of the device's RGB, whatever the number of its components.</summary>
    private void Colored()
    {
        if (_claims.PdfAPart == 1 && _intent != 3)
        {
            BreakPdfA($"the annotation has a color, which PDF/A-1 has only where the colors are RGB, and the document {Intent()}", "6.5.3", "", "", "put it on a document whose output intent is of RGB");
        }
    }

    /// <summary>Judges an annotation by its place in the document's structure, and by the text that stands for it.</summary>
    public void Structure(bool isPlaced)
    {
        if (!isPlaced)
        {
            BreakPdfUA("the annotation has no place in a structure, which the document lacks, or keeps as it was certified", _claims.PdfUAPart == 2 ? "8.9" : "7.18.1", "put none on it");
        }

        if (!_statesLanguage)
        {
            BreakPdfUA("the annotation is described by a text, and the document's catalog states no language for it", _claims.PdfUAPart == 2 ? "8.4.4" : "7.2", "give the catalog a /Lang");
        }
    }

    private void Judge(IReadOnlyList<PdfStampElement> elements, PdfTextStyle style, PdfStampFrame around)
    {
        Frame(around, "the stamp");

        foreach (var element in elements)
        {
            switch (element)
            {
                case PdfStampLine line:
                    Text(line.Style ?? style, "a line of the stamp");
                    break;
                case PdfStampRule rule:
                    Color(rule.Color, "a rule of the stamp");
                    break;
                case PdfStampPage or PdfStampImage or PdfStampDrawing or PdfStampPerPageDrawing:
                    break;
            }
        }
    }

    /// <summary>Judges a layer added for the mark, with <paramref name="options"/>.</summary>
    public void Layer(PdfLayerOptions options)
    {
        var remedy = options.Visibility == PdfVisibility.EverywhereAlike ? "put the mark in no layer" : "have the mark seen everywhere (EverywhereAlike)";

        if (LayerClaims.PdfABreak(_claims, options) is var (reason, clause))
        {
            BreakPdfA(reason, clause, clause, clause, remedy);
        }

        if (LayerClaims.PdfUABreak(_claims, options) is var (broken, rule))
        {
            BreakPdfUA(broken, rule, remedy);
        }
    }

    /// <summary>Judges the frame around <paramref name="what"/>.</summary>
    public void Frame(PdfStampFrame around, string what)
    {
        switch (around)
        {
            case PdfNoFrame:
                break;
            case PdfLineFrame frame:
                Color(frame.Color, $"{what}'s frame");

                if (frame.Fill is { } fill)
                {
                    Color(fill, $"the inside of {what}'s frame");
                }

                break;
        }
    }

    /// <summary>Judges a text in <paramref name="style"/>, whose font a run of glyphs, as <paramref name="isShaped"/> says it is, leaves aside.</summary>
    public void Text(PdfTextStyle style, string? what = null, bool isShaped = false)
    {
        what ??= _subject.Drawing;

        // What is said of a text is written only where a claim may break by it: a page has many.
        if (!_isClaiming)
        {
            return;
        }

        if (!isShaped && style.Font is PdfStandardTextFont font)
        {
            var asked = $"{what} is in {font.Font}, a standard font no file embeds, and every font is to be embedded";
            BreakPdfA(asked, "6.3.4", "6.2.11.4.1", "6.2.10.4.1", "name a registered family, whose font is embedded");
            BreakPdfUA(asked, _claims.PdfUAPart == 2 ? "8.4.5.5.1" : "7.21.4.1", "name a registered family, whose font is embedded");
        }

        if (!_statesLanguage && style.Language is null)
        {
            BreakPdfUA($"{what} is text, and the document's catalog states no language for it", _claims.PdfUAPart == 2 ? "8.4.4" : "7.2", "give the style a language, or the catalog a /Lang");
        }

        Color(style.Color, what);
    }

    /// <summary>Judges a color of the device's, which the file's output intent says how to show.</summary>
    public void Color(PdfColor color, string? what = null)
    {
        var (components, name) = color switch
        {
            PdfGrayColor => (1, "gray"),
            PdfRgbColor => (3, "RGB"),
            PdfCmykColor => (4, "CMYK"),
        };

        Color(components, name, what ?? _subject.Drawing);
    }

    /// <summary>Judges a page of <paramref name="drawn"/>, another document, held to what that one claims, which is read only where it counts.</summary>
    public void Page(PdfDocument drawn)
    {
        if (!_isClaiming)
        {
            return;
        }

        var source = drawn.Claims.Read();

        if (_claims.PdfAPart > 0)
        {
            var other = source.Claims;

            if (!Covers(other))
            {
                BreakPdfA(
                    $"the page the stamp draws is of a document that claims {other.PdfA ?? "no PDF/A"}, and nothing says that it holds to {_claims.PdfA}",
                    "5", "5", "5", "draw the page of a document that claims as much");
            }
            else if (source.IntentComponents is > 1 and var brought && brought != _intent)
            {
                BreakPdfA(
                    $"the page the stamp draws has its colors as an output intent of {NameOf(brought)} shows them, and the document {Intent()}",
                    "6.2.3.3", "6.2.4.3", "6.2.4.3", "draw the page of a document of the same colors");
            }
            else if (source.IntentComponents == 1)
            {
                Color(1, "gray", "the page the stamp draws");
            }
        }

        // PDF/A-1 lets a text show the glyph a font has for a missing character.
        if (_claims.PdfUAPart > 0 && source.Claims.PdfUAPart != _claims.PdfUAPart && source.Claims.PdfAPart < 2)
        {
            BreakPdfUA(
                "the page the stamp draws is of a document that claims neither PDF/UA nor PDF/A-2 or later, and nothing says that its fonts are embedded",
                _claims.PdfUAPart == 2 ? "8.4.5" : "7.21", "draw the page of a document that claims one");
        }
    }

    /// <summary>Judges the image <paramref name="source"/>, the document made of its file, draws.</summary>
    public void Image(PdfDocument source)
    {
        if (_claims.PdfAPart == 0)
        {
            return;
        }

        if (_claims.PdfAPart == 1 && VersionNeed.Of(source).Under(needsPdf15: false) is { Version: > 14 and var version })
        {
            BreakPdfA(
                string.Create(CultureInfo.InvariantCulture, $"an image of the stamp needs PDF {PdfVersionRequirements.Format(version)}, and PDF/A-1 is PDF 1.4"),
                "6.1.2", "", "", "draw it from a file of 8 bits a component, without JPEG 2000");
        }

        foreach (var (_, value) in (source.Pages[(PdfPageIndex)0].Values.Resources as PdfDictionary).GetDictionary(PdfName.XObject) ?? new PdfDictionary(0))
        {
            if (value.Resolve() is not PdfStream image)
            {
                continue;
            }

            Space(image.Dictionary.Get(ColorSpace), "an image of the stamp");

            // A JPEG 2000 file holds its opacity itself.
            if (image.Dictionary.ContainsKey(PdfName.Get("SMask")) || image.Dictionary.Get(PdfName.Get("SMaskInData")) is PdfInteger { Value: not 0 })
            {
                Transparency("the transparency of an image of the stamp");
            }
        }
    }

    /// <inheritdoc/>
    void IContentJudge.Color(PdfColor color) => Color(color);

    /// <inheritdoc/>
    void IContentJudge.State(PdfGraphicsState state)
    {
        if (state is { FillOpacity: { } fill } && fill != PdfOpacity.Opaque
            || state is { StrokeOpacity: { } stroke } && stroke != PdfOpacity.Opaque
            || state.BlendMode is { } mode && mode != PdfBlendMode.Normal)
        {
            Transparency($"what {_subject.Drawing} lets show through");
        }
    }

    /// <inheritdoc/>
    void IContentJudge.InlineImage(PdfDictionary parameters)
    {
        var held = $"an image {_subject.Drawing} holds";

        if (_claims.PdfAPart == 0)
        {
            return;
        }

        Space(parameters.Get(ColorSpace) ?? parameters.Get(PdfName.Get("CS")), held);

        if ((parameters.Get(PdfName.Get("Interpolate")) ?? parameters.Get(PdfName.Get("I"))) is PdfBoolean { Value: true })
        {
            BreakPdfA($"{held} is to be interpolated, which PDF/A forbids", "6.2.4", "6.2.8", "6.2.7.1", "leave its /Interpolate out");
        }

        var filters = parameters.Get(PdfName.Filter) ?? parameters.Get(PdfName.Get("F"));

        foreach (var filter in filters as PdfArray ?? new PdfArray([filters ?? PdfNull.Instance]))
        {
            if (filter.Resolve() is PdfName { Value: ("LZW" or "LZWDecode" or "Crypt") and var name })
            {
                BreakPdfA($"{held} has the filter {name}, which PDF/A forbids", "6.1.10", "6.1.10", "6.1.9", "compress it with Flate");
            }
        }
    }

    /// <summary>Judges the content of a drawing before it says a color, which is the device's black.</summary>
    public void Start() => Color(1, "gray", _subject.Drawing);

    /// <summary>Judges a color space: the device's own, or an indexed one's under it. Any other says itself how it shows.</summary>
    private void Space(PdfObject? space, string what)
    {
        if (space is PdfArray { Count: > 1 } array && array[0].Resolve() is PdfName { Value: "Indexed" or "I" })
        {
            space = array[1].Resolve();
        }

        if (space is PdfName { Value: var name })
        {
            switch (name)
            {
                case "DeviceGray" or "G":
                    Color(1, "gray", what);
                    break;
                case "DeviceRGB" or "RGB":
                    Color(3, "RGB", what);
                    break;
                case "DeviceCMYK" or "CMYK":
                    Color(4, "CMYK", what);
                    break;
            }
        }
    }

    private void Color(int components, string name, string what)
    {
        if (_claims.PdfAPart > 0 && (_intent == 0 || (components > 1 && components != _intent)))
        {
            BreakPdfA(
                $"{what} is in the device's {name}, and the document {Intent()}",
                "6.2.3.3", "6.2.4.3", "6.2.4.3", _intent == 0 ? "give the document an output intent" : "draw it in gray, or in a color of the output intent's kind");
        }
    }

    private void Transparency(string what)
    {
        if (_claims.PdfAPart == 1)
        {
            BreakPdfA($"{what} is transparency, which PDF/A-1 forbids", "6.4", "", "", _subject.Opaque);
        }
        else if (_claims.PdfAPart > 0 && _intent == 0)
        {
            BreakPdfA(
                $"{what} is transparency, and the document has no output intent to blend its colors by",
                "", "6.2.10", "6.2.9", "draw it opaque, or give the document an output intent");
        }
    }

    /// <summary>
    /// Gives whether a page that holds to <paramref name="other"/> holds to the document's PDF/A claim: the same part — PDF/A-2 and PDF/A-3 ask
    /// the same of a page —, and characters that text says, where the level asks for them.
    /// </summary>
    private bool Covers(ConformanceClaims other) =>
        (other.PdfAPart == _claims.PdfAPart || (other.PdfAPart is 2 or 3 && _claims.PdfAPart is 2 or 3))
        && (_claims.PdfAPart > 3 || _claims.PdfAConformance == "B" || other.PdfAConformance is "A" or "U");

    private string Intent() => _intent == 0 ? "has no output intent that says how to show it" : $"has an output intent of {NameOf(_intent)}";

    private static string NameOf(int components) => components switch { 1 => "gray", 3 => "RGB", _ => "CMYK" };

    private void BreakPdfA(string reason, string clause1, string clause2, string clause4, string remedy)
    {
        if (_claims.PdfAPart > 0)
        {
            var clause = _claims.PdfAPart switch { 1 => clause1, 2 or 3 => clause2, _ => clause4 };
            BrokenPdfA ??= Broken(_claims.PdfA!, reason, string.Create(CultureInfo.InvariantCulture, $"ISO 19005-{_claims.PdfAPart}, {clause}"), remedy);
        }
    }

    private void BreakPdfUA(string reason, string clause, string remedy)
    {
        if (_claims.PdfUAPart > 0)
        {
            BrokenPdfUA ??= Broken(_claims.PdfUA!, reason, string.Create(CultureInfo.InvariantCulture, $"ISO 14289-{_claims.PdfUAPart}, {clause}"), remedy);
        }
    }

    /// <summary>Throws again what was refused, where the caller's drawing caught it: a save does not go on past it.</summary>
    /// <exception cref="PdfConformanceException">Something the drawing drew was refused.</exception>
    public void ThrowIfRefused()
    {
        if (_refused is { } refused)
        {
            ExceptionDispatchInfo.Throw(refused);
        }
    }

    /// <summary>Refuses what breaks a claim, or says it of the claim to take out.</summary>
    private string Broken(string claim, string reason, string clause, string remedy)
    {
        if (Removes)
        {
            return $"{reason} ({clause})";
        }

        var otherwise = isHeld
            ? $"the claim cannot be taken out of this document as it is: put {_subject.Noun} on the file a full save writes of it"
            : $"to put {_subject.Noun} all the same, have {_subject.Service} take the claim out (RemoveBrokenClaims)";
        _refused ??= new PdfConformanceException($"The document claims {claim}, which {_subject.Noun} breaks: {reason} ({clause}). To keep the claim, {remedy}; {otherwise}.");
        throw _refused;
    }
}
