using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf stamp IN -o OUT</c>: puts marks on pages through <see cref="IPdfStamper"/>, one the options give, or all those of a plan
/// (<see cref="StampPlan"/>), and writes them in one save.
/// </summary>
internal sealed class StampCommand(IDocumentOpener opener, Func<PdfStampOptions, IPdfStamper> stampers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-1.json";

    private static readonly ToolOption Output = new("--output", "The file to write; it may be the input.", "OUT", "-o");
    private static readonly ToolOption Text = new("--text", "Stamp a line of text; {page}, {pages}, {label} and {title} are each page's own, and a brace is written twice.", "TEXT");
    private static readonly ToolOption Image = new("--image", "Stamp an image, at its true size.", "FILE");
    private static readonly ToolOption Page = new("--pdf", "Stamp a page of another document, its first by default, at its true size: a letterhead, with --under.", "FILE[:PAGE]");
    private static readonly ToolOption Header = new("--header", "Write a header, SLOT being left, center or right; given once for each slot. TEXT is as --text takes it.", "SLOT=TEXT") { Repeats = true };
    private static readonly ToolOption Footer = new("--footer", "Write a footer, as --header does a header; the two go together.", "SLOT=TEXT") { Repeats = true };
    private static readonly ToolOption Plan = new("--plan", "Put every mark a JSON file describes, in one save.", "PLAN");
    private static readonly ToolOption Position = new("--position", "Where a stamp goes: top-left, top-center, top-right, middle-left, center, the default, middle-right, bottom-left, bottom-center or bottom-right.", "PLACE");
    private static readonly ToolOption Pages = new("--pages", "The pages to mark, as in 1-3,r1; every page by default.", "PAGES");
    private static readonly ToolOption Under = new("--under", "Put the mark under what the page shows, instead of over it.");
    private static readonly ToolOption Opacity = new("--opacity", "How opaque the mark is, from 0 to 1, the default.", "N");
    private static readonly ToolOption Angle = new("--angle", "How far a stamp is turned, in degrees counterclockwise.", "DEGREES");
    private static readonly ToolOption Id = new("--id", "The name the mark is known by in the file; stamp or header-footer by default.", "ID");
    private static readonly ToolOption RemoveBrokenClaims = new("--remove-broken-claims", "Put a mark that breaks the PDF/A or PDF/UA conformance the document claims, and take the claim out.");
    private static readonly ToolOption Incremental = new("--incremental", "Save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Write the marks even where they void a signature.");

    /// <summary>What a mark is made of: one is given, and a header and a footer are one mark.</summary>
    private static readonly ToolOption[] Marks = [Text, Image, Page, Header, Footer, Plan];

    /// <inheritdoc/>
    public string Name => "stamp";

    /// <inheritdoc/>
    public string Summary => "Put text, an image, a letterhead, headers and footers on pages.";

    /// <inheritdoc/>
    public string Synopsis => "stamp IN -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("a file the marks are drawn from is never replaced"), .. Marks, Position, Pages, Under, Opacity, Angle, Id, RemoveBrokenClaims, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("IN");
        var output = arguments.Required(Output);
        CheckTogether(arguments);
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var stamper = stampers(new PdfStampOptions
        {
            Conformance = arguments.Has(RemoveBrokenClaims.Name) ? PdfConformancePolicy.RemoveBrokenClaims : PdfConformancePolicy.RefuseConformanceLoss,
        });
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var sources = new StampSources(opener, unbounded);
        var plan = arguments.Value(Plan.Name);
        var marks = plan is null ? [MarkOf(arguments, sources)] : StampPlan.Read(plan, sources);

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
            var put = new List<PutMark>(marks.Count);
            var marked = new HashSet<PdfPageIndex>();

            foreach (var mark in marks)
            {
                var where = plan is null ? null : string.Create(CultureInfo.InvariantCulture, $"{plan}: marks[{put.Count}]");
                var pages = PagesOf(mark, document, where);
                Put(stamper, document, mark, input, where, sources);
                marked.UnionWith(pages);
                put.Add(new PutMark(mark, pages.Count));
            }

            result = new StampResult(put, marked.Count, document.Pages.Count, DocumentSaver.Save(document, file, options, input, cancellationToken));
        }

        file.Commit();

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

    /// <summary>Refuses options that say nothing of the mark asked, or no mark, or several.</summary>
    private static void CheckTogether(ToolArguments arguments)
    {
        var given = Array.FindAll(Marks, option => arguments.Has(option.Name));

        if (given.Length == 0)
        {
            throw new ToolUsageException($"No mark is given: {Text.Name}, {Image.Name}, {Page.Name}, {Header.Name}, {Footer.Name} or {Plan.Name}.");
        }

        if (given is [var first, var second, ..] && (first, second) != (Header, Footer))
        {
            throw new ToolUsageException($"Options '{first.Name}' and '{second.Name}' give a mark each: put several with {Plan.Name}.");
        }

        ReadOnlySpan<ToolOption> foreign = given[0] == Plan ? [Position, Pages, Under, Opacity, Angle, Id]
            : given[0] == Header || given[0] == Footer ? [Position, Angle]
            : [];

        foreach (var option in foreign)
        {
            if (arguments.Has(option.Name))
            {
                throw new ToolUsageException(given[0] == Plan
                    ? $"Option '{option.Name}' does not go with {Plan.Name}: the plan says it of each mark."
                    : $"Option '{option.Name}' goes with a stamp, not with {given[0].Name}: {Text.Name}, {Image.Name} or {Page.Name}.");
            }
        }
    }

    private static PlannedMark MarkOf(ToolArguments arguments, StampSources sources) => arguments.Has(Header.Name) || arguments.Has(Footer.Name)
        ? new PlannedHeaderFooter(Common(arguments, new PdfHeaderFooter(SlotsOf(arguments, Header), SlotsOf(arguments, Footer)) { Pages = Selected(arguments) }))
        : new PlannedStamp(Common(arguments, new PdfStamp([ElementOf(arguments, sources)])
        {
            Place = PlaceOf(arguments.Value(Position.Name)),
            Angle = Made(arguments, Angle, "0", static text => PdfMarkAngle.Create(Points.Signed(text) ?? throw new ArgumentException("It is no number of degrees."))),
            Pages = Selected(arguments),
        }));

    /// <summary>Gives <paramref name="mark"/> with what the options say of every kind of mark.</summary>
    private static TMark Common<TMark>(ToolArguments arguments, TMark mark)
        where TMark : PdfMark
    {
        PdfMark given = mark;
        return (TMark)(given with
        {
            Id = Made(arguments, Id, mark.Id.Value, PdfMarkId.Create),
            Depth = arguments.Has(Under.Name) ? PdfMarkDepth.Under : PdfMarkDepth.Over,
            Opacity = Made(arguments, Opacity, "1", static text => PdfOpacity.Create(Points.Distance(text) ?? throw new ArgumentException("It is no number from 0 to 1."))),
        });
    }

    private static PdfStampElement ElementOf(ToolArguments arguments, StampSources sources)
    {
        if (arguments.Value(Image.Name) is { } image)
        {
            return sources.Image(image, PdfStampSize.TrueSize);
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

    private static PdfMarkPlace PlaceOf(string? value)
    {
        if (value is null)
        {
            return PdfMarkPlace.Center;
        }

        foreach (var (_, option, place) in MarkPlaces.All)
        {
            if (option == value)
            {
                return place;
            }
        }

        throw new ToolUsageException($"Invalid value '{value.Printable()}' of {Position.Name}: {string.Join(", ", Array.ConvertAll(MarkPlaces.All, static place => place.Option))}.");
    }

    private static T Made<T>(ToolArguments arguments, ToolOption option, string fallback, Func<string, T> make)
    {
        var value = arguments.Value(option.Name) ?? fallback;

        try
        {
            return make(value);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ToolUsageException($"Invalid value '{value.Printable()}' of {option.Name}: {exception.WithoutParameter()}");
        }
    }

    /// <summary>Gives the pages <paramref name="mark"/> goes on, a refusal naming its place in the plan.</summary>
    private static HashSet<PdfPageIndex> PagesOf(PlannedMark mark, IPdfDocument document, string? where)
    {
        // A document without a page has none to mark, and none to name.
        if (document.Pages.Count == 0 && mark.Pages.Equals(PdfPageSelection.EveryPage))
        {
            return [];
        }

        try
        {
            var pages = new HashSet<PdfPageIndex>(mark.Pages.ResolveIn(document));

            if (mark.SkipsFirstPage)
            {
                pages.Remove(default);
            }

            return pages;
        }
        catch (ToolUsageException exception) when (where is not null)
        {
            throw new ToolUsageException($"{where}.pages: {exception.Message}");
        }
    }

    private static void Put(IPdfStamper stamper, IPdfDocument document, PlannedMark mark, string input, string? where, StampSources sources)
    {
        try
        {
            mark.PutOn(document, stamper);
        }
        // An image is read once its stamp is put, after the pages of documents: opened already, they are read no further.
        catch (Exception exception) when (exception is PdfImageException or IOException or UnauthorizedAccessException && sources.LastImage is not null)
        {
            throw new ToolInputException($"{sources.LastImage}: {exception.Message}", exception);
        }
        catch (InvalidOperationException exception)
        {
            const string Known = " (KnownAs)";

            // Two marks of a plan under one name on a page; or a page that cannot be marked, which the library says how to repair.
            throw where is not null && exception.Message.Contains(Known, StringComparison.Ordinal)
                ? new ToolUsageException($"{where}: {exception.Message.Replace(Known, " with its id", StringComparison.Ordinal)}")
                : new ToolInputException($"{input}: {exception.Message}", exception);
        }
    }

    private static void WriteText(TextWriter writer, StampResult result, string output)
    {
        var mode = result.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
        var marks = result.Marks.Count;
        writer.WriteLine($"Put {marks} {(marks == 1 ? "mark" : "marks")} on {result.Marked} of {result.Count} pages into {output.Printable()}: {mode}, {result.Saved.BytesWritten} bytes.");
        writer.WriteCountsByCode(result.Saved.Report);
    }

    private static void WriteJson(Utf8JsonWriter writer, StampResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("marks");

        foreach (var (mark, pages) in result.Marks)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", mark.Kind);
            writer.WriteString("id", mark.Mark.Id.Value);
            writer.WriteNumber("pages", pages);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("marked", result.Marked);
        writer.WriteNumber("pages", result.Count);
        writer.WriteString("mode", result.Saved.Mode.ToCamelCase());
        writer.WriteString("version", result.Saved.Version.Value);
        writer.WriteNumber("bytesWritten", result.Saved.BytesWritten);
        writer.WriteOperationEntries("report", result.Saved.Report);
        writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
        writer.WriteEndObject();
    }

    /// <summary>A mark, and how many pages it was put on.</summary>
    private sealed record PutMark(PlannedMark Mark, int Pages);

    private sealed record StampResult(IReadOnlyList<PutMark> Marks, int Marked, int Count, PdfSaveResult Saved);
}
