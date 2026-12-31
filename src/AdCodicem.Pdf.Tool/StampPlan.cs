using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// What <c>adpdf stamp --plan PLAN</c> reads, as <c>adpdf-stamp-plan-1.json</c> describes it: the marks, put in its order and written by one
/// save. A member left out keeps the library's default; one the schema does not name, or that goes with another kind of mark, is refused.
/// </summary>
internal static class StampPlan
{
    /// <summary>The schema a plan follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json";

    private const string SchemaName = "adpdf-stamp-plan-1.json";

    private delegate PlannedMark MarkReading(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources);

    private delegate PdfStampElement ElementReading(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style);

    private static readonly (string Name, MarkReading Value)[] Kinds = [("stamp", Stamp), ("headerFooter", HeaderFooter), ("exhibit", Exhibit)];

    private static readonly (string Name, PdfExhibitExtent Value)[] Extents = [("firstPage", PdfExhibitExtent.FirstPage), ("everyPage", PdfExhibitExtent.EveryPage)];

    private static readonly (string Name, ElementReading Value)[] ElementKinds = [("text", Line), ("rule", Rule), ("image", Image), ("page", Page), ("barcode", Barcode)];

    private static readonly (string Name, PdfVisibility Value)[] Visibilities =
        [("everywhereAlike", PdfVisibility.EverywhereAlike), ("onlyWhenPrinted", PdfVisibility.OnlyWhenPrinted), ("onlyOnScreen", PdfVisibility.OnlyOnScreen)];

    private static readonly (string Name, PdfMarkPlace Value)[] Places = Array.ConvertAll(MarkPlaces.All, static place => (place.Name, place.Value));

    private static readonly (string Name, PdfMarkArea Value)[] Areas =
        [("visibleArea", PdfMarkArea.VisibleArea), ("trimBox", PdfMarkArea.TrimBox), ("mediaBox", PdfMarkArea.MediaBox)];

    private static readonly (string Name, PdfFrameCorners Value)[] Corners = [("squared", PdfFrameCorners.Squared), ("rounded", PdfFrameCorners.Rounded)];

    private static readonly (string Name, PdfTextPainting Value)[] Paintings =
        [("filled", PdfTextPainting.Filled), ("outlined", PdfTextPainting.Outlined), ("invisible", PdfTextPainting.Invisible)];

    private static readonly (string Name, PdfFontSlope Value)[] Slopes =
        [("upright", PdfFontSlope.Upright), ("italic", PdfFontSlope.Italic), ("oblique", PdfFontSlope.Oblique)];

    private static readonly (string Name, PdfStampSize Value)[] Sizes = [("trueSize", PdfStampSize.TrueSize), ("fitPage", PdfStampSize.FitPage)];

    /// <summary>Reads the plan at <paramref name="path"/>, the files its marks draw opened through <paramref name="sources"/>.</summary>
    /// <returns>The marks, in the plan's order.</returns>
    /// <exception cref="ToolInputException">The plan, or a document a mark draws a page of, cannot be read.</exception>
    /// <exception cref="ToolUsageException">The plan is not JSON, holds a string that is no text, or does not follow its schema.</exception>
    public static IReadOnlyList<PlannedMark> Read(string path, StampSources sources) => PlanFile.Read(path, SchemaName, (reader, root, folder) => Of(reader, root, folder, sources));

    private static List<PlannedMark> Of(PlanReader reader, JsonElement root, string? folder, StampSources sources)
    {
        const string Where = "the plan";
        reader.Expect(root, JsonValueKind.Object, Where);
        List<PlannedMark>? marks = null;

        foreach (var member in root.EnumerateObject())
        {
            switch (member.Name)
            {
                case "$schema":
                    if (reader.String(member.Value, member.Name) != SchemaUri)
                    {
                        throw reader.Invalid(member.Name, $"names another schema than {SchemaUri}.");
                    }

                    break;
                case "marks":
                    marks = reader.Items(member.Value, member.Name, (element, where) => reader.Kind(element, where, Kinds)(reader, element, where, folder, sources));
                    break;
                default:
                    throw reader.Unknown(member.Name, Where);
            }
        }

        return marks ?? throw reader.Invalid(Where, "names no marks: give its marks.");
    }

    private static PlannedStamp Stamp(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources)
    {
        // The style and the elements first, whatever their places: a line starts from the one, and there is no stamp without the others.
        var style = StyleOf(reader, element, where, PdfTextStyle.Default);
        var elements = element.TryGetProperty("elements", out var listed)
            ? reader.Items(listed, $"{where}.elements", (item, at) => reader.Kind(item, at, ElementKinds)(reader, item, at, folder, sources, style))
            : throw reader.Invalid(where, "draws nothing: give its elements.");
        var stamp = reader.Made($"{where}.elements", elements, given => new PdfStamp(given) { Style = style });

        foreach (var member in element.EnumerateObject())
        {
            var (name, value) = ($"{where}.{member.Name}", member.Value);
            stamp = member.Name switch
            {
                "kind" or "style" or "elements" => stamp,
                "place" => stamp with { Place = Place(reader, value, name) },
                "angle" => stamp with { Angle = reader.Made(name, reader.Measure(value, name), PdfMarkAngle.Create) },
                "frame" => stamp with { Frame = Frame(reader, value, name) },
                "pages" => stamp with { Pages = reader.Pages(value, name) },
                _ => Common(reader, member, where, stamp),
            };
        }

        return new PlannedStamp(stamp);
    }

    private static PlannedHeaderFooter HeaderFooter(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources)
    {
        var header = element.TryGetProperty("header", out var top) ? Slots(reader, top, $"{where}.header") : PdfHeaderFooterSlots.Empty;
        var footer = element.TryGetProperty("footer", out var bottom) ? Slots(reader, bottom, $"{where}.footer") : PdfHeaderFooterSlots.Empty;
        var mark = header.IsEmpty && footer.IsEmpty
            ? throw reader.Invalid(where, "says nothing: give a text to its header or its footer.")
            : new PdfHeaderFooter(header, footer) { Style = StyleOf(reader, element, where, PdfTextStyle.Default) };

        foreach (var member in element.EnumerateObject())
        {
            var (name, value) = ($"{where}.{member.Name}", member.Value);
            mark = member.Name switch
            {
                "kind" or "style" or "header" or "footer" => mark,
                "sideMargin" => reader.Made(name, reader.Measure(value, name), margin => mark with { SideMargin = margin }),
                "edgeMargin" => reader.Made(name, reader.Measure(value, name), margin => mark with { EdgeMargin = margin }),
                "skipFirstPage" => mark with { SkipFirstPage = reader.Boolean(value, name) },
                "pages" => mark with { Pages = reader.Pages(value, name) },
                _ => Common(reader, member, where, mark),
            };
        }

        return new PlannedHeaderFooter(mark);
    }

    private static PlannedExhibit Exhibit(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources)
    {
        // What it says first: the preset gives a frame and page numbers, which the other members change.
        var style = StyleOf(reader, element, where, PdfTextStyle.Default);
        var exhibit = (element.TryGetProperty("lines", out var lines), element.TryGetProperty("french", out var french)) switch
        {
            (true, true) => throw reader.Invalid(where, "gives its lines and french, which writes them: give one."),
            (false, false) => throw reader.Invalid(where, "says nothing: give its lines, or french."),
            (true, false) => new PdfExhibitStamp(reader.Items(lines, $"{where}.lines", (item, at) => LineOf(reader, item, at, style))),
            (false, true) => French(reader, french, $"{where}.french"),
        };
        exhibit = exhibit with { Style = style };
        IReadOnlyList<PdfPiece>? pieces = null;

        foreach (var member in element.EnumerateObject())
        {
            var (name, value) = ($"{where}.{member.Name}", member.Value);

            if (member.Name == "pieces")
            {
                pieces = reader.Items(value, name, (item, at) => Piece(reader, item, at));
                continue;
            }

            exhibit = member.Name switch
            {
                "kind" or "style" or "lines" or "french" => exhibit,
                "place" => exhibit with { Place = Place(reader, value, name) },
                "frame" => exhibit with { Frame = Frame(reader, value, name) },
                "extent" => exhibit with { Extent = reader.Choice(value, name, Extents) },
                "pageNumbers" => reader.Made(name, Text(reader, value, name), text => exhibit with { PageNumbers = text }),
                "separators" => reader.Made(name, Text(reader, value, name), text => exhibit with { Separators = text }),
                _ => Common(reader, member, where, exhibit),
            };
        }

        return new PlannedExhibit(exhibit, pieces ?? throw reader.Invalid(where, "names no pieces: give the pieces the document holds."));
    }

    private static PdfStampLine LineOf(PlanReader reader, JsonElement element, string where, PdfTextStyle style)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        return element.TryGetProperty("kind", out _) ? throw reader.Unknown("kind", where) : Line(reader, element, where, style);
    }

    /// <summary>Reads what the French wording is given: the firm, and the date where the stamp has one.</summary>
    private static PdfExhibitStamp French(PlanReader reader, JsonElement element, string where)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        string? firm = null;
        DateOnly? date = null;

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";

            switch (member.Name)
            {
                case "firm":
                    firm = reader.String(member.Value, name);
                    break;
                case "date":
                    var text = reader.String(member.Value, name);
                    date = DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                        ? day
                        : throw reader.Invalid(name, $"is '{text.Printable()}', which is no date: 2026-12-29.");
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        return firm is null
            ? throw reader.Invalid(where, "names no firm: give its firm.")
            : reader.Made($"{where}.firm", firm, given => date is { } day ? PdfExhibitStamp.French(given, day) : PdfExhibitStamp.French(given));
    }

    private static PdfPiece Piece(PlanReader reader, JsonElement element, string where)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        var piece = element.TryGetProperty("number", out var number)
            ? new PdfPiece(reader.Made($"{where}.number", reader.String(number, $"{where}.number"), PdfExhibitNumber.Create))
            : throw reader.Invalid(where, "has no number: give its number.");

        foreach (var member in element.EnumerateObject())
        {
            var (name, value) = ($"{where}.{member.Name}", member.Value);
            piece = member.Name switch
            {
                "number" => piece,
                "title" => reader.Made(name, reader.String(value, name), title => piece with { Title = title }),
                "pages" => piece with { Pages = reader.Pages(value, name) },
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return piece;
    }

    /// <summary>Gives <paramref name="mark"/> with a member every kind of mark has.</summary>
    private static TMark Common<TMark>(PlanReader reader, JsonProperty member, string where, TMark mark)
        where TMark : PdfMark
    {
        var (name, value) = ($"{where}.{member.Name}", member.Value);
        PdfMark given = mark;
        return (TMark)(member.Name switch
        {
            "id" => given with { Id = reader.Made(name, reader.String(value, name), PdfMarkId.Create) },
            "under" => given with { Depth = reader.Boolean(value, name) ? PdfMarkDepth.Under : PdfMarkDepth.Over },
            "opacity" => given with { Opacity = reader.Made(name, reader.Number(value, name), PdfOpacity.Create) },
            "layer" => reader.Made(name, reader.String(value, name), layer => given with { Layer = PdfLayerName.Create(layer) }),
            "visibility" => given with { Visibility = reader.Choice(value, name, Visibilities) },
            _ => throw reader.Unknown(member.Name, where),
        });
    }

    private static PdfHeaderFooterSlots Slots(PlanReader reader, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Object, where);
        var slots = PdfHeaderFooterSlots.Empty;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            slots = member.Name switch
            {
                "left" => reader.Made(name, Text(reader, member.Value, name), text => slots with { Left = text }),
                "center" => reader.Made(name, Text(reader, member.Value, name), text => slots with { Center = text }),
                "right" => reader.Made(name, Text(reader, member.Value, name), text => slots with { Right = text }),
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return slots;
    }

    private static PdfStampText Text(PlanReader reader, JsonElement value, string where) => reader.Made(where, reader.String(value, where), PdfStampText.Create);

    private static PdfStampLine Line(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style) =>
        Line(reader, element, where, style);

    private static PdfStampLine Line(PlanReader reader, JsonElement element, string where, PdfTextStyle style)
    {
        PdfStampText? text = null;

        foreach (var member in element.EnumerateObject())
        {
            text = member.Name switch
            {
                "kind" or "style" => text,
                "text" => Text(reader, member.Value, $"{where}.text"),
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return text is { } line
            ? reader.Made(where, line, given => element.TryGetProperty("style", out _) ? new PdfStampLine(given, StyleOf(reader, element, where, style)) : new PdfStampLine(given))
            : throw reader.Invalid(where, "names no text: give its text.");
    }

    private static PdfStampRule Rule(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style)
    {
        var rule = new PdfStampRule();

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            rule = member.Name switch
            {
                "kind" => rule,
                "thickness" => reader.Made(name, reader.Measure(member.Value, name), thickness => rule with { Thickness = thickness }),
                "color" => rule with { Color = Color(reader, member.Value, name) },
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return rule;
    }

    private static PdfStampImage Image(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style)
    {
        string? file = null;
        var size = PdfStampSize.TrueSize;

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";

            switch (member.Name)
            {
                case "kind":
                    break;
                case "file":
                    file = reader.File(member.Value, name, folder);
                    break;
                case "size":
                    size = Size(reader, member.Value, name);
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        return sources.Image(file ?? throw reader.Invalid(where, "names no file: give its file."), size);
    }

    private static PdfStampElement Barcode(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style)
    {
        BarcodeSpecification? barcode = null;

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            barcode = member.Name switch
            {
                "kind" => barcode,
                "barcode" => reader.Made(name, reader.String(member.Value, name), BarcodeSpecification.Parse),
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return BarcodeMarks.ElementOf(barcode ?? throw reader.Invalid(where, "names no barcode: give its barcode."));
    }

    private static PdfStampPage Page(PlanReader reader, JsonElement element, string where, string? folder, StampSources sources, PdfTextStyle style)
    {
        string? file = null;
        var page = 1;
        var size = PdfStampSize.TrueSize;

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";

            switch (member.Name)
            {
                case "kind":
                    break;
                case "file":
                    file = reader.File(member.Value, name, folder);
                    break;
                case "page":
                    page = (int)reader.Integer(member.Value, name, 1, int.MaxValue);
                    break;
                case "size":
                    size = Size(reader, member.Value, name);
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        if (file is null)
        {
            throw reader.Invalid(where, "names no file: give its file.");
        }

        try
        {
            return sources.Page(file, page, size);
        }
        catch (ToolUsageException exception)
        {
            throw reader.Rejected(where, exception.Message);
        }
        catch (ToolInputException exception)
        {
            throw new ToolInputException(reader.Rejected(where, exception.Message).Message, exception);
        }
    }

    private static PdfStampSize Size(PlanReader reader, JsonElement value, string where)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return reader.Choice(value, where, Sizes);
        }

        const string What = "trueSize, fitPage, or an object giving its width or its height";
        reader.Expect(value, JsonValueKind.Object, where, What);
        PdfStampSize? size = null;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            var given = member.Name switch
            {
                "width" => reader.Made(name, reader.Measure(member.Value, name), PdfStampSize.Wide),
                "height" => reader.Made(name, reader.Measure(member.Value, name), PdfStampSize.High),
                _ => throw reader.Unknown(member.Name, where),
            };
            size = size is null ? given : throw reader.Invalid(where, "gives a width and a height: proportions are kept, give one.");
        }

        return size ?? throw reader.Invalid(where, $"is not {What}.");
    }

    private static PdfMarkPlace Place(PlanReader reader, JsonElement value, string where)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return reader.Choice(value, where, Places);
        }

        reader.Expect(value, JsonValueKind.Object, where, "the name of a place, or an object giving its anchor");

        // The anchor first, whatever its place: it says how far from the edges a mark is where no offset is given.
        var place = value.TryGetProperty("anchor", out var anchor) ? reader.Choice(anchor, $"{where}.anchor", Places) : PdfMarkPlace.Center;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            place = member.Name switch
            {
                "anchor" => place,
                "horizontalOffset" => reader.Made(name, reader.Measure(member.Value, name), offset => place with { HorizontalOffset = offset }),
                "verticalOffset" => reader.Made(name, reader.Measure(member.Value, name), offset => place with { VerticalOffset = offset }),
                "area" => place with { Area = reader.Choice(member.Value, name, Areas) },
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return place;
    }

    private static PdfLineFrame Frame(PlanReader reader, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Object, where);
        var frame = PdfLineFrame.Default;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            frame = member.Name switch
            {
                "corners" => frame with { Corners = reader.Choice(member.Value, name, Corners) },
                "lines" => frame with { Lines = reader.Integer(member.Value, name, 1, 2) == 1 ? PdfFrameLines.One : PdfFrameLines.Two },
                "color" => frame with { Color = Color(reader, member.Value, name) },
                "fill" => frame with { Fill = Color(reader, member.Value, name) },
                "padding" => reader.Made(name, reader.Measure(member.Value, name), padding => frame with { Padding = padding }),
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return frame;
    }

    /// <summary>Reads the <c>style</c> of <paramref name="element"/>, what it leaves out as in <paramref name="style"/>.</summary>
    private static PdfTextStyle StyleOf(PlanReader reader, JsonElement element, string of, PdfTextStyle style)
    {
        if (!element.TryGetProperty("style", out var value))
        {
            return style;
        }

        var where = $"{of}.style";
        reader.Expect(value, JsonValueKind.Object, where);

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            style = member.Name switch
            {
                "font" => style with { Font = Font(reader, member.Value, name) },
                "size" => reader.Made(name, reader.Measure(member.Value, name), size => style with { Size = PdfLength.Create(size) }),
                "color" => style with { Color = Color(reader, member.Value, name) },
                "painting" => style with { Painting = reader.Choice(member.Value, name, Paintings) },
                "characterSpacing" => reader.Made(name, reader.Measure(member.Value, name), spacing => style with { CharacterSpacing = spacing }),
                "wordSpacing" => reader.Made(name, reader.Measure(member.Value, name), spacing => style with { WordSpacing = spacing }),
                "horizontalScale" => reader.Made(name, reader.Measure(member.Value, name), scale => style with { HorizontalScale = scale }),
                "language" => style with { Language = reader.Made(name, reader.String(member.Value, name), PdfLanguage.Create) },
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return style;
    }

    /// <summary>Reads a font: <c>standard</c>, one of the 14 every reader has, alone; or <c>families</c>, with a <c>weight</c> and a <c>slope</c>.</summary>
    private static PdfTextFont Font(PlanReader reader, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Object, where);
        PdfTextFont? standard = null;
        var font = PdfTextFont.OfFamily(PdfFontFamily.SansSerif);
        string? family = null;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";

            if (member.Name == "standard")
            {
                standard = PdfTextFont.Standard(reader.Made(name, reader.String(member.Value, name), PdfStandardFont.Create));
                continue;
            }

            family = name;
            font = member.Name switch
            {
                "families" => new PdfFamilyTextFont([.. reader.Items(member.Value, name, (item, at) => reader.Made(at, reader.String(item, at), PdfFontFamily.Create))]) { Weight = font.Weight, Slope = font.Slope },
                "weight" => font with { Weight = (PdfFontWeight)(int)reader.Integer(member.Value, name, PdfFontWeight.Minimum, PdfFontWeight.Maximum) },
                "slope" => font with { Slope = reader.Choice(member.Value, name, Slopes) },
                _ => throw reader.Unknown(member.Name, where),
            };
        }

        return standard is null ? font
            : family is null ? standard
            : throw reader.Invalid(family, "does not go with a standard font, whose name says it all.");
    }

    /// <summary>Reads a color: <c>#RRGGBB</c>, or a number from 0, black, to 1, white.</summary>
    private static PdfColor Color(PlanReader reader, JsonElement value, string where)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            return reader.Made(where, reader.Number(value, where), static level => new PdfGrayColor(level));
        }

        return value.ValueKind == JsonValueKind.String
            && value.GetString() is ['#', .. { Length: 6 } digits]
            && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color)
                ? new PdfRgbColor((color >> 16) / 255d, ((color >> 8) & 0xFF) / 255d, (color & 0xFF) / 255d)
                : throw reader.Invalid(where, "is not a color: \"#RRGGBB\", or a gray from 0, black, to 1, white.");
    }
}
