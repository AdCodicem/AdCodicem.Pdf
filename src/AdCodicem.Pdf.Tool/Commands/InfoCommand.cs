using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf info FILE</c>: what a file says about itself — its version, its encryption, its document information, its
/// revisions and its signatures' coverage (M04), and what the reader met opening it. Pages, labels, the outline, fields,
/// attachments and conformance claims join as the slices that read them land.
/// </summary>
internal sealed class InfoCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = ToolJson.SchemaBase + "adpdf-info-1.json";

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
    public string Summary => "Describe a file: version, encryption, metadata, revisions, signatures.";

    /// <inheritdoc/>
    public string Synopsis => "info FILE";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var path = ToolCommandArguments.Single(arguments, "FILE");

        using var document = opener.Open(path, allowEncrypted: true);
        var summary = Summarize(document, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            ToolJson.Write(console, summary, WriteJson);
        }
        else
        {
            WriteText(console.Out, summary);
        }

        return ToolExitCode.Success;
    }

    private static DocumentSummary Summarize(PdfDocument document, CancellationToken cancellationToken)
    {
        var metadata = new List<(string Name, string Value)>();

        foreach (var (name, key) in InfoKeys)
        {
            if (document.Info.GetText(key) is { } value)
            {
                metadata.Add((name, value));
            }
        }

        var history = document.GetRevisions(cancellationToken: cancellationToken);
        var signatures = document.GetSignatures(cancellationToken: cancellationToken);

        // Read last: the revisions and the signatures may read objects, and what the reader met doing so is reported too.
        return new DocumentSummary(document.Version, document.IsEncrypted, document.ObjectCount, metadata, history, signatures, document.WasRepaired, document.Diagnostics);
    }

    private static void WriteText(TextWriter writer, DocumentSummary summary)
    {
        writer.WriteLine($"{"Version:",-16}{(summary.Version is null ? "unknown" : ToolText.Printable(summary.Version))}");
        writer.WriteLine($"{"Encrypted:",-16}{(summary.Encrypted ? "yes" : "no")}");
        writer.WriteLine($"{"Objects:",-16}{summary.Objects}");

        foreach (var (name, value) in summary.Metadata)
        {
            writer.WriteLine($"{char.ToUpperInvariant(name[0]) + name[1..] + ":",-16}{ToolText.Printable(value)}");
        }

        var history = summary.History;
        writer.WriteLine($"{"Revisions:",-16}{history.Revisions.Count}{(history.IsReliable ? "" : " (history unreliable)")}{(history.TrailingBytes > 0 ? $", {history.TrailingBytes} bytes past the last" : "")}");
        writer.WriteLine($"{"Signatures:",-16}{summary.Signatures.Count}");

        foreach (var signature in summary.Signatures)
        {
            var field = signature.FieldName is null ? "" : $" '{ToolText.Printable(signature.FieldName)}'";
            var revision = signature.Revision is { } index ? $", closes revision {index}" : "";
            writer.WriteLine($"  {ToolText.Camel(signature.Kind)}{field}: {ToolText.Camel(signature.Coverage)}{revision}");
        }

        writer.WriteLine($"{"Reader:",-16}{(summary.Repaired ? "repaired on opening" : "read as written")}, {summary.Diagnostics.Count} diagnostics");

        foreach (var diagnostic in summary.Diagnostics)
        {
            writer.WriteLine($"  {ToolText.Camel(diagnostic.Severity),-17}{diagnostic.Code}  {ToolText.Printable(diagnostic.Message)}");
        }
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
        ToolJsonObjects.WriteDiagnostics(writer, "diagnostics", summary.Diagnostics);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteSignature(Utf8JsonWriter writer, PdfSignatureInfo signature)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", ToolText.Camel(signature.Kind));

        if (signature.FieldName is { } field)
        {
            writer.WriteString("field", field);
        }

        if (signature.SubFilter is { } subFilter)
        {
            writer.WriteString("subFilter", subFilter);
        }

        writer.WriteString("coverage", ToolText.Camel(signature.Coverage));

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
        PdfRevisionHistory History,
        IReadOnlyList<PdfSignatureInfo> Signatures,
        bool Repaired,
        PdfDiagnostics Diagnostics);
}
