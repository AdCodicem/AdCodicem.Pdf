using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf stamp IN -o OUT</c>: puts marks on pages through <see cref="IPdfStamper"/>, one the options give, or all those of a plan
/// (<see cref="StampPlan"/>), and writes them in one save; or, with <c>--remove</c>, takes one out.
/// </summary>
internal sealed class StampCommand(IDocumentOpener opener, Func<PdfStampOptions, IPdfStamper> stampers, Func<PdfAnnotatorOptions, IPdfAnnotator> annotators) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-1.json";

    private static readonly ToolOption Output = new("--output", "The file to write; it may be the input.", "OUT", "-o");
    private static readonly ToolOption Text = new("--text", "Stamp a line of text; {page}, {pages}, {label} and {title} are each page's own, and a brace is written twice.", "TEXT");
    private static readonly ToolOption Image = new("--image", "Stamp an image, at its true size.", "FILE");
    private static readonly ToolOption Page = new("--pdf", "Stamp a page of another document, its first by default, at its true size: a letterhead, with --under.", "FILE[:PAGE]");
    private static readonly ToolOption Barcode = new("--barcode", "Stamp a barcode, a specification such as \"qr?data=ABC-1&width=80\".", "SPEC");
    private static readonly ToolOption Header = new("--header", "Write a header, SLOT being left, center or right; given once for each slot. TEXT is as --text takes it.", "SLOT=TEXT") { Repeats = true };
    private static readonly ToolOption Footer = new("--footer", "Write a footer, as --header does a header; the two go together.", "SLOT=TEXT") { Repeats = true };
    private static readonly ToolOption Piece = new("--piece", "Stamp a piece of a case file with its number, as in 2.1, and its pages with theirs, in the French wording; with --firm.", "N");
    private static readonly ToolOption Firm = new("--firm", "The firm the stamp of --piece names.", "FIRM");
    private static readonly ToolOption Plan = new("--plan", "Put every mark a JSON file describes, in one save.", "PLAN");
    private static readonly ToolOption Position = new("--position", "Where a stamp goes: top-left, top-center, top-right, middle-left, center, the default, middle-right, bottom-left, bottom-center or bottom-right; top-right by default for a piece.", "PLACE");
    private static readonly ToolOption Pages = new("--pages", "The pages to mark, or those of the piece, as in 1-3,r1; every page by default.", "PAGES");
    private static readonly ToolOption Under = new("--under", "Put the mark under what the page shows, instead of over it.");
    private static readonly ToolOption Opacity = new("--opacity", "How opaque the mark is, from 0 to 1, the default.", "N");
    private static readonly ToolOption Angle = new("--angle", "How far a stamp is turned, in degrees counterclockwise.", "DEGREES");
    private static readonly ToolOption Id = new("--id", "The name the mark is known by in the file; stamp, header-footer or exhibit by default.", "ID");
    private static readonly ToolOption PrintOnly = new("--print-only", "Have the mark printed, and not shown on a screen.");
    private static readonly ToolOption ScreenOnly = new("--screen-only", "Have the mark shown on a screen, and not printed.");
    private static readonly ToolOption Layer = new("--layer", "Put the mark in the layer of that name, made where the document has none; layers lists and removes it.", "NAME");
    private static readonly ToolOption AsAnnotation = new("--as-annotation", "Put a stamp as an annotation, which a reader lists and can take out, instead of drawing it in the page.");
    private static readonly ToolOption By = new("--by", "Who puts the stamp of --as-annotation, as the annotation says it.", "AUTHOR");
    private static readonly ToolOption RemoveBrokenClaims = new("--remove-broken-claims", "Put a mark that breaks the PDF/A or PDF/UA conformance the document claims, and take the claim out.");
    private static readonly ToolOption RefuseReplacement = new("--refuse-replacement", "Refuse a mark where a page has one of the same ID, instead of putting it in its place.");
    private static readonly ToolOption Remove = new("--remove", "Take out the mark known as ID, put by this tool or this library, from every page that has it; no mark is put.", "ID");
    private static readonly ToolOption Incremental = new("--incremental", "Save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Write the marks even where they void a signature.");

    /// <summary>What a mark is made of: one is given, and a header and a footer are one mark.</summary>
    private static readonly ToolOption[] Marks = [Text, Image, Page, Barcode, Header, Footer, Piece, Plan];

    /// <summary>What says how a mark is put.</summary>
    private static readonly ToolOption[] HowPut = [Position, Pages, Under, Opacity, Angle, Id, PrintOnly, ScreenOnly, Layer];

    /// <inheritdoc/>
    public string Name => "stamp";

    /// <inheritdoc/>
    public string Summary => "Put text, an image, a barcode, a letterhead, headers and footers or a piece's number on pages, or take them out.";

    /// <inheritdoc/>
    public string Synopsis => "stamp IN -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("a file the marks are drawn from is never replaced"), .. Marks, Firm, .. HowPut, AsAnnotation, By, RemoveBrokenClaims, RefuseReplacement, Remove, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("IN");
        var output = arguments.Required(Output);
        CheckTogether(arguments);
        CheckAnnotation(arguments);
        var result = arguments.Has(Remove.Name) ? TakeOut(arguments, console, input, output, cancellationToken) : Put(arguments, console, input, output, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            WriteText(console.Out, result, output);
        }

        return ToolExitCode.Success;
    }

    private StampResult Put(ToolArguments arguments, ToolConsole console, string input, string output, CancellationToken cancellationToken)
    {
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var stamper = stampers(new PdfStampOptions
        {
            Conformance = arguments.Has(RemoveBrokenClaims.Name) ? PdfConformancePolicy.RemoveBrokenClaims : PdfConformancePolicy.RefuseConformanceLoss,
            ReplacesMarks = !arguments.Has(RefuseReplacement.Name),
        });
        using var sources = new StampSources(opener, unbounded);
        var plan = arguments.Value(Plan.Name);
        var marks = plan is null ? [MarkOf(arguments, sources)] : StampPlan.Read(plan, sources);
        var annotated = arguments.Has(AsAnnotation.Name) ? ((PlannedStamp)marks[0]).Stamp : null;

        foreach (var read in plan is null ? sources.Paths : [plan, .. sources.Paths])
        {
            if (OutputFile.SameFile(read, output))
            {
                throw new ToolUsageException($"{output}: is a file the marks are drawn from; name another file after -o.");
            }
        }

        using var file = OutputFile.For(output, arguments, console, input);
        StampResult result;

        using (var document = opener.Open(input, allowEncrypted: false, unbounded))
        {
            DocumentOpener.RequirePages(document, input);

            StampChange change = annotated is null ? PutMarks(stamper, document, marks, plan, input, sources) : Annotate(arguments, document, annotated, input, sources);
            result = new StampResult(change, document.Pages.Count, DocumentSaver.Save(document, file, Edits.Saving(arguments), input, cancellationToken));
        }

        file.Commit();
        return result;
    }

    private static MarksPut PutMarks(IPdfStamper stamper, IPdfDocument document, IReadOnlyList<PlannedMark> marks, string? plan, string input, StampSources sources)
    {
        var put = new List<PutMark>(marks.Count);

        // By the numbers of their objects: the separators of a later mark move the pages.
        var marked = new HashSet<int>(SeededComparer.Instance);

        foreach (var mark in marks)
        {
            var where = plan is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{plan}: marks[{put.Count}]");
            var done = Put(stamper, document, mark, input, where, sources);

            foreach (var page in done.Pages)
            {
                if (document.Pages[page].Id is { } id)
                {
                    marked.Add(id.Number);
                }
            }

            put.Add(new PutMark(mark, done));
        }

        // Pages rather than objects: a page tree may list one object twice.
        var count = document.Pages.Count(page => page.Id is { } id && marked.Contains(id.Number));
        return new MarksPut(put, count);
    }

    private StampAnnotated Annotate(ToolArguments arguments, IPdfDocument document, PdfStamp stamp, string input, StampSources sources)
    {
        var annotator = annotators(Edits.Annotating(arguments));
        var author = arguments.Value(By.Name);
        var options = author is null ? PdfStampAnnotationOptions.Default : arguments.Made(By, string.Empty, static text => PdfStampAnnotationOptions.Default with { Author = text });

        // Said as for a mark, before the library refuses it as the caller of an API.
        _ = stamp.Pages.ResolveIn(document);

        try
        {
            return new StampAnnotated(author, annotator.Stamp(document, stamp, options).Count);
        }
        catch (Exception exception) when (IsOfImage(exception, sources))
        {
            throw new ToolInputException($"{sources.LastImage}: {exception.Message}", exception);
        }

        // A page that cannot be edited, which the library says how to repair.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {MarkRefusals.PagesFromOne(exception.Message)}", exception);
        }
    }

    private StampResult TakeOut(ToolArguments arguments, ToolConsole console, string input, string output, CancellationToken cancellationToken)
    {
        var id = arguments.Made(Remove, string.Empty, PdfMarkId.Create);
        var stamper = stampers(PdfStampOptions.Default);
        using var file = OutputFile.For(output, arguments, console, input);
        StampResult result;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            int pages;

            try
            {
                pages = stamper.Remove(document, id);
            }
            // A page that cannot be edited, which the library says how to repair.
            catch (InvalidOperationException exception)
            {
                throw new ToolInputException($"{input}: {MarkRefusals.PagesFromOne(exception.Message)}", exception);
            }

            if (pages == 0)
            {
                var known = stamper.Find(document);
                throw new ToolUsageException(known.Count == 0
                    ? $"{input}: no page has a mark this tool or this library put."
                    : $"{input}: no page has a mark known as '{id.Value}'; the document has: {string.Join(", ", known.Select(static mark => mark.Id.Value))}.");
            }

            result = new StampResult(new MarkTakenOut(id, pages), document.Pages.Count, DocumentSaver.Save(document, file, Edits.Saving(arguments), input, cancellationToken));
        }

        file.Commit();
        return result;
    }

    /// <summary>Refuses options that say nothing of the mark asked, or no mark, or several.</summary>
    private static void CheckTogether(ToolArguments arguments)
    {
        if (arguments.Has(Remove.Name))
        {
            foreach (var option in (ReadOnlySpan<ToolOption>)[.. Marks, Firm, .. HowPut, AsAnnotation, By, RemoveBrokenClaims, RefuseReplacement])
            {
                if (arguments.Has(option.Name))
                {
                    throw new ToolUsageException($"Option '{option.Name}' does not go with {Remove.Name}, which puts no mark.");
                }
            }

            return;
        }

        if (arguments.Has(PrintOnly.Name) && arguments.Has(ScreenOnly.Name))
        {
            throw new ToolUsageException($"Options '{PrintOnly.Name}' and '{ScreenOnly.Name}' leave the mark nowhere: give one, or none for both.");
        }

        var given = Array.FindAll(Marks, option => arguments.Has(option.Name));

        if (given.Length == 0)
        {
            if (arguments.Has(Firm.Name))
            {
                throw new ToolUsageException($"Options '{Piece.Name}' and '{Firm.Name}' go together: give both.");
            }

            throw new ToolUsageException($"No mark is given: {Text.Name}, {Image.Name}, {Page.Name}, {Barcode.Name}, {Header.Name}, {Footer.Name}, {Piece.Name} or {Plan.Name}; or {Remove.Name} to take one out.");
        }

        if (given is [var first, var second, ..] && (first, second) != (Header, Footer))
        {
            throw new ToolUsageException($"Options '{first.Name}' and '{second.Name}' give a mark each: put several with {Plan.Name}.");
        }

        if (given[0] != Piece && arguments.Has(Firm.Name))
        {
            throw new ToolUsageException($"Option '{Firm.Name}' goes with {Piece.Name}, not with {given[0].Name}.");
        }

        if (arguments.Has(Piece.Name) && !arguments.Has(Firm.Name))
        {
            throw new ToolUsageException($"Options '{Piece.Name}' and '{Firm.Name}' go together: give both.");
        }

        ReadOnlySpan<ToolOption> foreign = given[0] == Plan ? HowPut
            : given[0] == Header || given[0] == Footer ? [Position, Angle]
            : given[0] == Piece ? [Angle]
            : [];

        foreach (var option in foreign)
        {
            if (arguments.Has(option.Name))
            {
                throw new ToolUsageException(given[0] == Plan
                    ? $"Option '{option.Name}' does not go with {Plan.Name}: the plan says it of each mark."
                    : $"Option '{option.Name}' goes with a stamp, not with {given[0].Name}: {Text.Name}, {Image.Name}, {Page.Name} or {Barcode.Name}.");
            }
        }
    }

    /// <summary>Refuses what a stamp put as an annotation is not, or does not have.</summary>
    private static void CheckAnnotation(ToolArguments arguments)
    {
        if (!arguments.Has(AsAnnotation.Name))
        {
            if (arguments.Has(By.Name))
            {
                throw new ToolUsageException($"Option '{By.Name}' goes with {AsAnnotation.Name}: a stamp drawn in the page has no author.");
            }

            return;
        }

        foreach (var option in (ReadOnlySpan<ToolOption>)[Header, Footer, Piece, Plan])
        {
            if (arguments.Has(option.Name))
            {
                throw new ToolUsageException($"Option '{AsAnnotation.Name}' goes with one stamp, not with {option.Name}: {Text.Name}, {Image.Name}, {Page.Name} or {Barcode.Name}.");
            }
        }

        foreach (var (option, reason) in (ReadOnlySpan<(ToolOption, string)>)[
            (Under, "an annotation is always over the page"),
            (Id, "an annotation is no mark this tool finds by its ID"),
            (RefuseReplacement, "an annotation takes the place of none")])
        {
            if (arguments.Has(option.Name))
            {
                throw new ToolUsageException($"Option '{option.Name}' does not go with {AsAnnotation.Name}: {reason}.");
            }
        }
    }

    private static PlannedMark MarkOf(ToolArguments arguments, StampSources sources) => arguments.Has(Piece.Name) ? PieceOf(arguments)
        : arguments.Has(Header.Name) || arguments.Has(Footer.Name)
        ? new PlannedHeaderFooter(Common(arguments, new PdfHeaderFooter(SlotsOf(arguments, Header), SlotsOf(arguments, Footer)) { Pages = Selected(arguments) }))
        : new PlannedStamp(Common(arguments, new PdfStamp([ElementOf(arguments, sources)])
        {
            Place = arguments.Value(Position.Name) is { } place ? MarkPlaces.Named(place, Position) : PdfMarkPlace.Center,
            Angle = arguments.Made(Angle, "0", static text => PdfMarkAngle.Create(Points.Signed(text) ?? throw new ArgumentException("It is no number of degrees."))),
            Pages = Selected(arguments),
        }));

    private static PlannedExhibit PieceOf(ToolArguments arguments)
    {
        var exhibit = Common(arguments, arguments.Made(Firm, string.Empty, PdfExhibitStamp.French));

        return new PlannedExhibit(
            arguments.Value(Position.Name) is { } place ? exhibit with { Place = MarkPlaces.Named(place, Position) } : exhibit,
            [new PdfPiece(arguments.Made(Piece, string.Empty, PdfExhibitNumber.Create), Selected(arguments))]);
    }

    /// <summary>Gives <paramref name="mark"/> with what the options say of every kind of mark.</summary>
    private static TMark Common<TMark>(ToolArguments arguments, TMark mark)
        where TMark : PdfMark
    {
        var layer = arguments.Value(Layer.Name);
        PdfMark given = layer is null ? mark : arguments.Made(Layer, string.Empty, name => mark with { Layer = PdfLayerName.Create(name) });
        return (TMark)(given with
        {
            Visibility = arguments.Has(PrintOnly.Name) ? PdfVisibility.OnlyWhenPrinted : arguments.Has(ScreenOnly.Name) ? PdfVisibility.OnlyOnScreen : PdfVisibility.EverywhereAlike,
            Id = arguments.Made(Id, mark.Id.Value, PdfMarkId.Create),
            Depth = arguments.Has(Under.Name) ? PdfMarkDepth.Under : PdfMarkDepth.Over,
            Opacity = arguments.Made(Opacity, "1", static text => PdfOpacity.Create(Points.Distance(text) ?? throw new ArgumentException("It is no number from 0 to 1."))),
        });
    }

    private static PdfStampElement ElementOf(ToolArguments arguments, StampSources sources)
    {
        if (arguments.Value(Image.Name) is { } image)
        {
            return sources.Image(image, PdfStampSize.TrueSize);
        }

        if (arguments.Has(Barcode.Name))
        {
            return BarcodeMarks.ElementOf(arguments.Made(Barcode, string.Empty, BarcodeSpecification.Parse));
        }

        return arguments.Value(Page.Name) is { } page ? sources.Page(page) : new PdfStampLine(TextOf(Text, arguments.Required(Text)));
    }

    private static PdfHeaderFooterSlots SlotsOf(ToolArguments arguments, ToolOption option)
    {
        var slots = PdfHeaderFooterSlots.Empty;
        var given = new HashSet<string>(StringComparer.Ordinal);

        foreach (var value in arguments.Values(option.Name))
        {
            var equals = value.IndexOf('=', StringComparison.Ordinal);
            var slot = equals < 0 ? value : value[..equals];

            if (equals < 0 || slot is not ("left" or "center" or "right"))
            {
                throw new ToolUsageException($"Invalid value '{value.Printable()}' of {option.Name}: SLOT=TEXT, SLOT being left, center or right.");
            }

            if (!given.Add(slot))
            {
                throw new ToolUsageException($"Option '{option.Name}' gives its {slot} text twice.");
            }

            var text = TextOf(option, value[(equals + 1)..]);
            slots = slot switch
            {
                "left" => slots with { Left = text },
                "center" => slots with { Center = text },
                _ => slots with { Right = text },
            };
        }

        return slots;
    }

    /// <summary>Reads a text of a mark, which has none of the fields an exhibit's piece fills.</summary>
    private static PdfStampText TextOf(ToolOption option, string text)
    {
        try
        {
            return ((PdfStampLine)PdfStamp.CreateBuilder().Line(text).Build().Elements[0]).Text;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ToolUsageException($"Invalid text '{text.Printable()}' of {option.Name}: {exception.WithoutParameter()}");
        }
    }

    private static PdfPageSelection Selected(ToolArguments arguments) =>
        arguments.Value(Pages.Name) is { } named ? PageSelections.Parse(named) : PdfPageSelection.EveryPage;

    /// <summary>Tells whether <paramref name="exception"/> is of the image last read for a mark.</summary>
    private static bool IsOfImage(Exception exception, StampSources sources) =>
        exception is PdfImageException or IOException or UnauthorizedAccessException && sources.LastImage is not null;

    private static MarkPut Put(IPdfStamper stamper, IPdfDocument document, PlannedMark mark, string input, string where, StampSources sources)
    {
        try
        {
            return mark.PutOn(document, stamper, where);
        }
        // An image is read once its stamp is put, after the pages of documents: opened already, they are read no further.
        catch (Exception exception) when (IsOfImage(exception, sources))
        {
            throw new ToolInputException($"{sources.LastImage}: {exception.Message}", exception);
        }
        catch (InvalidOperationException exception)
        {
            const string Known = " (KnownAs)";

            if (MarkRefusals.OfReplacement(exception, input) is { } refused)
            {
                throw refused;
            }

            // Two marks of a plan under one name on a page; or a page that cannot be marked, which the library says how to repair.
            throw where.Length > 0 && exception.Message.Contains(Known, StringComparison.Ordinal)
                ? new ToolUsageException($"{where}: {MarkRefusals.PagesFromOne(exception.Message).Replace(Known, " with its id", StringComparison.Ordinal)}")
                : new ToolInputException($"{input}: {MarkRefusals.PagesFromOne(exception.Message)}", exception);
        }
    }

    private static void WriteText(TextWriter writer, StampResult result, string output)
    {
        var mode = result.Saved.ModeInWords;
        var change = result.Change switch
        {
            MarksPut { Marks.Count: var marks } put => $"Put {marks} {(marks == 1 ? "mark" : "marks")} on {put.Marked}",
            StampAnnotated stamped => $"Put a stamp as an annotation{(stamped.Author is { } author ? $" by {author.Printable()}" : string.Empty)} on {stamped.Pages}",
            MarkTakenOut taken => $"Took '{taken.Id.Value}' out of {taken.Pages}",
        };
        writer.WriteLine($"{change} of {result.Count} {(result.Count == 1 ? "page" : "pages")} into {output.Printable()}: {mode}, {result.Saved.BytesWritten} bytes.");
        writer.WriteCountsByCode(result.Saved);
    }

    private static void WriteJson(Utf8JsonWriter writer, StampResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);

        switch (result.Change)
        {
            case MarksPut put:
                writer.WriteStartArray("marks");

                foreach (var (mark, done) in put.Marks)
                {
                    writer.WriteStartObject();
                    writer.WriteString("kind", mark.Kind);
                    writer.WriteString("id", mark.Mark.Id.Value);
                    writer.WriteNumber("pages", done.Pages.Count);
                    WritePieces(writer, done.Pieces);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteNumber("marked", put.Marked);
                break;
            case StampAnnotated stamped:
                writer.WriteStartObject("annotated");

                if (stamped.Author is { } author)
                {
                    writer.WriteString("by", author);
                }

                writer.WriteNumber("pages", stamped.Pages);
                writer.WriteEndObject();
                break;
            case MarkTakenOut taken:
                writer.WriteStartObject("removed");
                writer.WriteString("id", taken.Id.Value);
                writer.WriteNumber("pages", taken.Pages);
                writer.WriteEndObject();
                break;
        }

        writer.WriteNumber("pages", result.Count);
        writer.WriteSaved(result.Saved);
        writer.WriteEndObject();
    }

    /// <summary>Writes where each piece now is, its pages counted from 1, as <c>--pages</c> takes them.</summary>
    private static void WritePieces(Utf8JsonWriter writer, IReadOnlyList<PdfStampedPiece> pieces)
    {
        if (pieces.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("pieces");

        foreach (var piece in pieces)
        {
            writer.WriteStartObject();
            writer.WriteString("number", piece.Piece.Number.Value);
            writer.WriteString("pages", Selection(piece.Pages));

            if (piece.Separator is { } separator)
            {
                writer.WriteNumber("separator", separator.Value + 1);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Gives <paramref name="pages"/> as a page selection, those that follow each other as a range.</summary>
    private static string Selection(IReadOnlyList<PdfPageIndex> pages)
    {
        var ranges = new List<PdfPageSelectionItem>();
        var first = 0;

        for (var at = 1; at <= pages.Count; at++)
        {
            if (at == pages.Count || pages[at].Value != pages[at - 1].Value + 1)
            {
                ranges.Add(new PdfPageRange(pages[first], pages[at - 1]));
                first = at;
            }
        }

        return PdfPageSelection.Create([.. ranges]).ToString();
    }

    /// <summary>A mark, and what putting it did.</summary>
    private sealed record PutMark(PlannedMark Mark, MarkPut Done);

    /// <summary>What a run changed.</summary>
    private closed record StampChange;

    /// <summary>The marks put, and how many pages have one at least.</summary>
    private sealed record MarksPut(IReadOnlyList<PutMark> Marks, int Marked) : StampChange;

    /// <summary>A stamp put as an annotation: who by, null where the caller does not say, and on how many pages.</summary>
    private sealed record StampAnnotated(string? Author, int Pages) : StampChange;

    /// <summary>The mark taken out, and how many pages had it.</summary>
    private sealed record MarkTakenOut(PdfMarkId Id, int Pages) : StampChange;

    private sealed record StampResult(StampChange Change, int Count, PdfSaveResult Saved);
}
