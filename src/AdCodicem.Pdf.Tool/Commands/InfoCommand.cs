using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf info FILE</c>: what a file says about itself — its version, its encryption, its document information, its
/// revisions and its signatures' coverage (M04), its pages, their labels, its page mode and layout and the files it carries
/// (M06), its bookmarks (M07), and what the reader met opening it. The form fields and the conformance claims join when the
/// library reads them through a public API.
/// </summary>
internal sealed class InfoCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json";

    private static readonly (string Json, PdfName Key)[] InfoKeys =
    [
        ("title", PdfName.Get("Title")),
        ("author", PdfName.Get("Author")),
        ("subject", PdfName.Get("Subject")),
        ("keywords", PdfName.Get("Keywords")),
        ("creator", PdfName.Get("Creator")),
        ("producer", PdfName.Get("Producer")),
        ("creationDate", PdfName.Get("CreationDate")),
        ("modDate", PdfName.Get("ModDate")),
    ];

    /// <inheritdoc/>
    public string Name => "info";

    /// <inheritdoc/>
    public string Summary => "Describe a file: version, encryption, metadata, pages, bookmarks, attachments, revisions, signatures.";

    /// <inheritdoc/>
    public string Synopsis => "info FILE";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var path = arguments.Single("FILE");

        using var document = opener.Open(path, allowEncrypted: true, arguments.Has(ToolOption.NoLimits.Name));
        var summary = Summarize(document, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(summary, WriteJson);
        }
        else
        {
            WriteText(console.Out, summary);
        }

        return ToolExitCode.Success;
    }

    private static DocumentSummary Summarize(IPdfDocument document, CancellationToken cancellationToken)
    {
        var metadata = new List<(string Name, string Value)>();

        // An encrypted document's information strings are encrypted as its other strings are, which the library cannot
        // decrypt yet (M16): read as they stand they are ciphertext, and none is given, as the library's own descriptions
        // withhold a signature's time and field name.
        if (!document.IsEncrypted)
        {
            foreach (var (name, key) in InfoKeys)
            {
                if (document.Info.GetText(key) is { } value)
                {
                    metadata.Add((name, value));
                }
            }
        }

        var history = document.GetRevisions(cancellationToken: cancellationToken);
        var signatures = document.GetSignatures(cancellationToken: cancellationToken);

        // An encrypted document's page tree may sit in object streams, and its labels, bookmarks and files are strings and streams,
        // which the library cannot decrypt yet (M16): none is described.
        var encrypted = document.IsEncrypted;
        var labels = encrypted ? null : document.Pages.Labels;
        PdfAttachment[]? attachments = encrypted ? null : [.. document.Attachments];
        var associated = 0;

        foreach (var attachment in attachments ?? [])
        {
            associated += attachment.IsAssociated ? 1 : 0;
        }

        var outline = encrypted ? null : document.Outline;

        var contents = new DocumentContents(
            encrypted ? null : document.Pages.Count,
            labels,
            document.PageMode?.Value,
            document.PageLayout?.Value,
            outline is null ? null : (outline.Count, outline.Depth),
            attachments is null ? null : (attachments.Length, associated));

        // Read last: what the reader met reading all the above is reported too.
        return new DocumentSummary(document.Version?.Value, document.IsEncrypted, document.ObjectCount, metadata, contents, history, signatures, document.WasRepaired, document.Diagnostics);
    }

    private static void WriteText(TextWriter writer, DocumentSummary summary)
    {
        writer.WriteLine($"{"Version:",-16}{(summary.Version is null ? "unknown" : summary.Version.Printable())}");
        writer.WriteLine($"{"Encrypted:",-16}{(summary.Encrypted ? "yes" : "no")}");
        writer.WriteLine($"{"Objects:",-16}{summary.Objects}");

        foreach (var (name, value) in summary.Metadata)
        {
            writer.WriteLine($"{char.ToUpperInvariant(name[0]) + name[1..] + ":",-16}{value.Printable()}");
        }

        var contents = summary.Contents;
        var ranges = contents.Labels?.Ranges.Count ?? 0;
        if (contents.Pages is { } pages)
        {
            writer.WriteLine($"{"Pages:",-16}{pages}{(ranges == 0 ? "" : ranges == 1 ? ", labeled in 1 range" : $", labeled in {ranges} ranges")}");
        }

        if (contents.PageMode is { } mode)
        {
            writer.WriteLine($"{"Page mode:",-16}{mode.Printable()}");
        }

        if (contents.PageLayout is { } layout)
        {
            writer.WriteLine($"{"Page layout:",-16}{layout.Printable()}");
        }

        if (contents.Outline is var (bookmarks, depth))
        {
            writer.WriteLine($"{"Bookmarks:",-16}{bookmarks}{(depth > 1 ? $", {depth} levels deep" : "")}");
        }

        if (contents.Attachments is var (count, associated))
        {
            writer.WriteLine($"{"Attachments:",-16}{count}{(associated > 0 ? $", {associated} associated" : "")}");
        }

        var history = summary.History;
        writer.WriteLine($"{"Revisions:",-16}{history.Revisions.Count}{(history.IsReliable ? "" : " (history unreliable)")}{(history.TrailingBytes > 0 ? $", {history.TrailingBytes} bytes past the last" : "")}");
        writer.WriteLine($"{"Signatures:",-16}{summary.Signatures.Count}");

        foreach (var signature in summary.Signatures)
        {
            var field = signature.FieldName is null ? "" : $" '{signature.FieldName.Printable()}'";
            var revision = signature.Revision is { } index ? $", closes revision {index}" : "";
            writer.WriteLine($"  {signature.Kind.ToCamelCase()}{field}: {signature.Coverage.ToCamelCase()}{revision}");
        }

        writer.WriteLine($"{"Reader:",-16}{(summary.Repaired ? "repaired on opening" : "read as written")}, {summary.Diagnostics.Count} diagnostics");

        writer.WriteDiagnosticLines(summary.Diagnostics);
    }

    private static void WriteJson(Utf8JsonWriter writer, DocumentSummary summary)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);

        if (summary.Version is null)
        {
            writer.WriteNull("version");
        }
        else
        {
            writer.WriteString("version", summary.Version);
        }

        writer.WriteBoolean("encrypted", summary.Encrypted);
        writer.WriteNumber("objects", summary.Objects);

        writer.WriteStartObject("metadata");

        foreach (var (name, value) in summary.Metadata)
        {
            writer.WriteString(name, value);
        }

        writer.WriteEndObject();

        var contents = summary.Contents;
        if (contents.Pages is { } pages)
        {
            writer.WriteNumber("pages", pages);
        }

        if (contents.Labels is { Ranges.Count: > 0 } labels)
        {
            writer.WriteStartArray("pageLabels");

            foreach (var range in labels.Ranges)
            {
                writer.WriteStartObject();
                writer.WriteNumber("startIndex", range.StartIndex);
                writer.WriteString("style", range.Style.ToCamelCase());

                if (range.Prefix.Length > 0)
                {
                    writer.WriteString("prefix", range.Prefix);
                }

                writer.WriteNumber("firstNumber", range.FirstNumber);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        if (contents.PageMode is { } mode)
        {
            writer.WriteString("pageMode", mode);
        }

        if (contents.PageLayout is { } layout)
        {
            writer.WriteString("pageLayout", layout);
        }

        if (contents.Outline is var (bookmarks, depth))
        {
            writer.WriteStartObject("outline");
            writer.WriteNumber("count", bookmarks);
            writer.WriteNumber("depth", depth);
            writer.WriteEndObject();
        }

        if (contents.Attachments is var (count, associated))
        {
            writer.WriteStartObject("attachments");
            writer.WriteNumber("count", count);
            writer.WriteNumber("associated", associated);
            writer.WriteEndObject();
        }

        writer.WriteStartObject("revisions");
        writer.WriteNumber("count", summary.History.Revisions.Count);
        writer.WriteBoolean("reliable", summary.History.IsReliable);
        writer.WriteNumber("trailingBytes", summary.History.TrailingBytes);
        writer.WriteEndObject();

        writer.WriteStartArray("signatures");

        foreach (var signature in summary.Signatures)
        {
            WriteSignature(writer, signature);
        }

        writer.WriteEndArray();

        writer.WriteStartObject("reader");
        writer.WriteBoolean("repaired", summary.Repaired);
        writer.WriteDiagnostics("diagnostics", summary.Diagnostics);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteSignature(Utf8JsonWriter writer, PdfSignatureInfo signature)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", signature.Kind.ToCamelCase());

        if (signature.FieldName is { } field)
        {
            writer.WriteString("field", field);
        }

        if (signature.SubFilter is { } subFilter)
        {
            writer.WriteString("subFilter", subFilter);
        }

        writer.WriteString("coverage", signature.Coverage.ToCamelCase());

        if (signature.Revision is { } revision)
        {
            writer.WriteNumber("revision", revision);
        }

        if (signature.Permissions.DocMdp is { } docMdp)
        {
            writer.WriteNumber("docMdp", docMdp);
        }

        if (signature.SigningTime is { } time)
        {
            writer.WriteString("signingTime", time);
        }

        writer.WriteEndObject();
    }

    private sealed record DocumentSummary(
        string? Version,
        bool Encrypted,
        int Objects,
        IReadOnlyList<(string Name, string Value)> Metadata,
        DocumentContents Contents,
        IPdfRevisionHistory History,
        IReadOnlyList<PdfSignatureInfo> Signatures,
        bool Repaired,
        PdfDiagnostics Diagnostics);

    /// <summary>What the document holds: its pages, their labels, how it opens, its bookmarks, and the files it carries.</summary>
    private sealed record DocumentContents(int? Pages, PdfPageLabels? Labels, string? PageMode, string? PageLayout, (int Count, int Depth)? Outline, (int Count, int Associated)? Attachments);
}
