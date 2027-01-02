using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pikepdf — qpdf's reading, through its Python binding — as a referee (<c>Referees/pikepdf_referee.py</c>).</summary>
/// <remarks>
/// Paths are corpus-relative, as the manifest names a document, or files of the output directory
/// (<see cref="RefereeOutput.PathOf"/>). An answer pikepdf cannot give — a file it cannot open — throws, with what it said.
/// </remarks>
public sealed class PikepdfReferee(PythonRefereeContainer container)
{
    private const string Script = "pikepdf_referee.py";

    /// <summary>Says whether the object graphs of two documents, walked from their trailers, are isomorphic.</summary>
    /// <remarks>
    /// The graph starts at the trailer's <c>/Root</c>, <c>/Info</c> and <c>/Encrypt</c>: what else a trailer holds
    /// describes the file a writer made. Two graphs are isomorphic when their indirect objects pair one to one, each pair
    /// of the same type and value — names, strings and stream data byte for byte, stream data as stored, encoded;
    /// numbers by type and value; a stream's dictionary without <c>/Length</c>. An object direct on one side and indirect
    /// on the other differs; a null is a null however it is reached, and a dictionary entry whose value is null is one
    /// that does not exist (ISO 32000-2, 7.3.7 and 7.3.10). The graphs compared are the ones qpdf recovers: what it had to
    /// repair in each is in the answer, and a sound output is one with no warning (<see cref="PikepdfIsomorphism"/>).
    /// </remarks>
    /// <param name="first">The first document.</param>
    /// <param name="second">The second document.</param>
    /// <param name="withoutMetadata">
    /// Whether the trailer's <c>/Info</c> and the catalog's <c>/Metadata</c> are left out: a save that carried <c>/Info</c>
    /// into XMP rewrote them, which the metadata tests hold instead.
    /// </param>
    public async Task<PikepdfIsomorphism> AreIsomorphicAsync(string first, string second, bool withoutMetadata = false)
    {
        string[] arguments = withoutMetadata
            ? ["isomorphic", container.Map(first), container.Map(second), "without-metadata"]
            : ["isomorphic", container.Map(first), container.Map(second)];
        using var answer = await RunAsync(arguments).ConfigureAwait(false);
        var root = answer.RootElement;
        return new PikepdfIsomorphism(
            root.GetProperty("isomorphic").GetBoolean(),
            root.GetProperty("objects").GetInt32(),
            root.GetProperty("difference").GetString(),
            Strings(root.GetProperty("warningsA")),
            Strings(root.GetProperty("warningsB")));
    }

    /// <summary>
    /// What keeps pikepdf from opening a document at all — a page tree or a catalog it cannot find, which qpdf's repair does
    /// not supply —, or null when it opens it. A test about a document pikepdf cannot open skips it: the referee cannot
    /// judge it, nor anything written from it that keeps what it could not read.
    /// </summary>
    public async Task<string?> CannotReadAsync(string path)
    {
        using var answer = await RunAsync("readable", container.Map(path)).ConfigureAwait(false);
        var root = answer.RootElement;
        return root.GetProperty("readable").GetBoolean() ? null : root.GetProperty("reason").GetString();
    }

    /// <summary>Reads a document's header version, its developer extension level and its XMP packet's properties.</summary>
    public async Task<PikepdfDescription> DescribeAsync(string path)
    {
        using var answer = await RunAsync("describe", container.Map(path)).ConfigureAwait(false);
        var root = answer.RootElement;
        var xmp = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var property in root.GetProperty("xmp").EnumerateObject())
        {
            xmp.Add(property.Name, property.Value.Clone());
        }

        return new PikepdfDescription(
            root.GetProperty("version").GetString()!, root.GetProperty("extensionLevel").GetInt32(), xmp, Strings(root.GetProperty("warnings")));
    }

    /// <summary>Reads an object's value in qpdf's JSON (version 2): names as <c>/Name</c>, references as <c>n g R</c>.</summary>
    public async Task<JsonElement> ObjectAsync(string path, int number, int generation)
    {
        using var answer = await RunAsync(
            "object", container.Map(path), number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            generation.ToString(System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
        return answer.RootElement.GetProperty("json").Clone();
    }

    /// <summary>Writes qpdf's own full rewrite of a document — objects renumbered, streams copied as stored — to a file
    /// of the output directory: a writer we did not write, against which the isomorphism itself is checked.</summary>
    public async Task RewriteAsync(string source, string destination)
    {
        using var _ = await RunAsync("rewrite", container.Map(source), container.Map(destination)).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens a revision's copy on its own, with <paramref name="password"/> when it is encrypted: its page count, the object
    /// numbers its index holds in use — an object in the file or in an object stream —, and what qpdf repaired to read it.
    /// </summary>
    public async Task<(int Pages, IReadOnlyList<int> Objects, IReadOnlyList<string> Warnings)> RevisionAsync(string path, string? password = null)
    {
        using var answer = await RunAsync("revision", container.Map(path), password ?? string.Empty).ConfigureAwait(false);
        var root = answer.RootElement;
        var objects = new List<int>();

        foreach (var number in root.GetProperty("objects").EnumerateArray())
        {
            objects.Add(number.GetInt32());
        }

        return (root.GetProperty("pages").GetInt32(), objects, Strings(root.GetProperty("warnings")));
    }

    /// <summary>
    /// Lists the objects two revisions' copies differ by: added or changed in <paramref name="newer"/>, freed from
    /// <paramref name="older"/>; how many objects the newer copy indexes inside the older copy's bytes that the older copy
    /// alone does not index; and what qpdf repaired to read either. Both are opened with <paramref name="password"/> when they
    /// are encrypted.
    /// </summary>
    public async Task<(IReadOnlyList<int> Differing, IReadOnlyList<int> Freed, int Hidden, IReadOnlyList<string> Warnings)> DifferencesAsync(
        string older, string newer, string? password = null)
    {
        using var answer = await RunAsync("differences", container.Map(older), container.Map(newer), password ?? string.Empty).ConfigureAwait(false);
        var root = answer.RootElement;
        return (Numbers(root.GetProperty("differing")), Numbers(root.GetProperty("freed")), root.GetProperty("hidden").GetInt32(), Strings(root.GetProperty("warnings")));
    }

    /// <summary>
    /// Follows every marked-content identifier of a document's pages, and of the form XObjects they paint, to the element its
    /// holder's parent tree entry names, and says which the structure tree, walked from its root, does not reach from that
    /// element, or reaches twice.
    /// </summary>
    public async Task<PikepdfMarkedContent> MarkedContentAsync(string path)
    {
        using var answer = await RunAsync("marked-content", container.Map(path)).ConfigureAwait(false);
        var root = answer.RootElement;
        return new PikepdfMarkedContent(
            root.GetProperty("marked").GetInt32(), Strings(root.GetProperty("unnamed")), Strings(root.GetProperty("unreached")),
            Strings(root.GetProperty("twice")), Strings(root.GetProperty("dangling")), Strings(root.GetProperty("warnings")));
    }

    /// <summary>
    /// Lists the fields qpdf's form helper finds — each field that has a widget —, in its order: the fully qualified name,
    /// the type and the value each inherits, the value in qpdf's JSON (version 2) as text, null where there is none; and
    /// what qpdf repaired to read the document.
    /// </summary>
    public async Task<(IReadOnlyList<(string Name, string Type, string? Value)> Fields, IReadOnlyList<string> Warnings)> FieldsAsync(string path)
    {
        using var answer = await RunAsync("fields", container.Map(path)).ConfigureAwait(false);
        var root = answer.RootElement;
        var fields = new List<(string, string, string?)>();

        foreach (var field in root.GetProperty("fields").EnumerateArray())
        {
            var value = field.GetProperty("value");
            fields.Add((field.GetProperty("name").GetString()!, field.GetProperty("type").GetString()!,
                value.ValueKind == JsonValueKind.Null ? null : value.GetRawText()));
        }

        return (fields, Strings(root.GetProperty("warnings")));
    }

    /// <summary>
    /// Reads where each document's bookmarks and links lead, as qpdf resolves them — explicit destinations, names in the
    /// catalog's <c>/Dests</c> and strings in its name tree —, with each page's rotation, how many problems qpdf's
    /// <c>--check</c> finds in it, and what qpdf repaired to read it. One run of the referee reads them all.
    /// </summary>
    public async Task<IReadOnlyList<(NavigationView View, int Problems, IReadOnlyList<string> Warnings)>> NavigationAsync(params IReadOnlyList<string> paths)
    {
        var arguments = new string[paths.Count + 1];
        arguments[0] = "navigation";

        for (var index = 0; index < paths.Count; index++)
        {
            arguments[index + 1] = container.Map(paths[index]);
        }

        using var answer = await RunAsync(arguments).ConfigureAwait(false);
        var documents = new List<(NavigationView, int, IReadOnlyList<string>)>();

        foreach (var document in answer.RootElement.GetProperty("documents").EnumerateArray())
        {
            documents.Add((NavigationView.FromJson(document), document.GetProperty("problems").GetInt32(), Strings(document.GetProperty("warnings"))));
        }

        return documents;
    }

    /// <summary>
    /// Lists the annotations of each document, what names one no page lists, and how many problems qpdf's <c>--check</c> finds. One run of the referee
    /// reads them all.
    /// </summary>
    public async Task<IReadOnlyList<PikepdfAnnotationTies>> AnnotationTiesAsync(IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["annotation-ties", .. paths.Select(container.Map)]).ConfigureAwait(false);
        return [.. answer.RootElement.GetProperty("documents").EnumerateArray().Select(static document => new PikepdfAnnotationTies(
            [.. document.GetProperty("annotations").EnumerateArray().Select(static annotation =>
                (annotation.GetProperty("page").GetInt32(), annotation.GetProperty("subtype").GetString(), annotation.GetProperty("author").GetString()))],
            Strings(document.GetProperty("dangling")),
            document.GetProperty("unowned").GetInt32(),
            document.GetProperty("problems").GetInt32() + document.GetProperty("warnings").GetArrayLength()))];
    }

    /// <summary>
    /// Gives how many signature dictionaries the objects of each document hold, whatever reaches them.
    /// </summary>
    public async Task<IReadOnlyList<int>> SignatureDictionariesAsync(params IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["signature-dictionaries", .. paths.Select(container.Map)]).ConfigureAwait(false);
        return Numbers(answer.RootElement.GetProperty("documents"));
    }

    /// <summary>
    /// Has qpdf take out of each document the fonts and XObjects it finds no content to use, and says which, by the page or the
    /// form that gives them, and how many it leaves. One run of the referee judges them all.
    /// </summary>
    public async Task<IReadOnlyList<(IReadOnlyList<string> Removed, int Kept, IReadOnlyList<string> Warnings)>> UnreferencedAsync(IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["unreferenced", .. paths.Select(container.Map)]).ConfigureAwait(false);
        return [.. answer.RootElement.GetProperty("documents").EnumerateArray().Select(document =>
            ((IReadOnlyList<string>)Strings(document.GetProperty("removed")), document.GetProperty("kept").GetInt32(), (IReadOnlyList<string>)Strings(document.GetProperty("warnings"))))];
    }

    /// <summary>
    /// Reads each document's links to another file — the page each is on, the file, and the name it opens there — and the page
    /// each name of the document's own name tree opens, as qpdf resolves them, with how many problems and warnings it has.
    /// </summary>
    public async Task<IReadOnlyList<(IReadOnlyList<(int Page, string? File, string? Name)> Links, IReadOnlyDictionary<string, int?> Names, int Problems)>> RemoteLinksAsync(params IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["remote-links", .. paths.Select(container.Map)]).ConfigureAwait(false);
        var documents = new List<(IReadOnlyList<(int, string?, string?)>, IReadOnlyDictionary<string, int?>, int)>();

        foreach (var document in answer.RootElement.GetProperty("documents").EnumerateArray())
        {
            var links = document.GetProperty("links").EnumerateArray()
                .Select(link => (link.GetProperty("page").GetInt32(), link.GetProperty("file").GetString(), link.GetProperty("name").GetString())).ToList();
            var names = document.GetProperty("names").EnumerateObject()
                .ToDictionary(name => name.Name, name => name.Value.ValueKind == JsonValueKind.Null ? null : (int?)name.Value.GetInt32(), StringComparer.Ordinal);
            documents.Add((links, names, document.GetProperty("problems").GetInt32() + document.GetProperty("warnings").GetArrayLength()));
        }

        return documents;
    }

    /// <summary>
    /// Reads each document's annotations: the page of each, its subtype, its <c>/Contents</c>, the type of the structure element that
    /// holds it, null where the structure tree and the parent tree do not agree on one, and its page's <c>/Tabs</c>. A problem qpdf finds fails.
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyList<(int Page, string Subtype, string? Contents, string? Element, string? Tabs)>>> TaggedAnnotationsAsync(params IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["tagged-annotations", .. paths.Select(container.Map)]).ConfigureAwait(false);
        var documents = new List<IReadOnlyList<(int, string, string?, string?, string?)>>();

        foreach (var document in answer.RootElement.GetProperty("documents").EnumerateArray())
        {
            Strings(document.GetProperty("problems")).Should().BeEmpty();
            documents.Add([.. document.GetProperty("annotations").EnumerateArray().Select(annotation => (
                annotation.GetProperty("page").GetInt32(), annotation.GetProperty("subtype").GetString()!, annotation.GetProperty("contents").GetString(),
                annotation.GetProperty("element").GetString(), annotation.GetProperty("tabs").GetString()))]);
        }

        return documents;
    }

    /// <summary>
    /// Reads the content of each page of each document, as qpdf's tokenizer and pikepdf's <c>parse_content_stream</c> have it; null for
    /// a document pikepdf cannot open. One run of the referee reads them all.
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyList<PikepdfContent>?>> ContentAsync(IReadOnlyList<string> paths)
    {
        using var answer = await RunAsync(["content", .. paths.Select(container.Map)]).ConfigureAwait(false);
        return [.. answer.RootElement.GetProperty("documents").EnumerateArray().Select(document =>
            document.TryGetProperty("pages", out var pages) ? pages.EnumerateArray().Select(Content).ToList() : null)];

        static PikepdfContent Content(JsonElement page) =>
            page.TryGetProperty("refused", out var refused)
                ? new PikepdfContent(refused.GetString(), 0, null, [])
                : new PikepdfContent(null, page.GetProperty("operations").GetInt32(), page.GetProperty("digest").GetString(), Numbers(page.GetProperty("balance")));
    }

    /// <summary>
    /// Reads the operations of one page's content, written one a line as <see cref="ContentLines"/> writes the library's, and the
    /// content itself as qpdf decodes it.
    /// </summary>
    public async Task<(IReadOnlyList<string> Lines, byte[] Content)> ContentLinesAsync(string path, int page)
    {
        using var answer = await RunAsync("content", container.Map(path), "--page", page.ToString(System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
        return (Strings(answer.RootElement.GetProperty("lines")), answer.RootElement.GetProperty("data").GetBytesFromBase64());
    }

    /// <summary>Reads what each page of a document marks as no part of what it says, and how large and which way up the page is.</summary>
    /// <param name="path">The document.</param>
    /// <returns>The pages, and what qpdf repaired.</returns>
    public async Task<(IReadOnlyList<PikepdfArtifactPage> Pages, IReadOnlyList<string> Warnings)> ArtifactsAsync(string path)
    {
        using var answer = await RunAsync("artifacts", container.Map(path)).ConfigureAwait(false);
        return (answer.RootElement.GetProperty("pages").Deserialize<List<PikepdfArtifactPage>>(JsonSerializerOptions.Web)!, Strings(answer.RootElement.GetProperty("warnings")));
    }

    private static List<int> Numbers(JsonElement array)
    {
        var numbers = new List<int>();

        foreach (var value in array.EnumerateArray())
        {
            numbers.Add(value.GetInt32());
        }

        return numbers;
    }

    private static List<string> Strings(JsonElement array)
    {
        var strings = new List<string>();

        foreach (var value in array.EnumerateArray())
        {
            strings.Add(value.GetString()!);
        }

        return strings;
    }

    private async Task<JsonDocument> RunAsync(params string[] arguments)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(Script, arguments).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pikepdf could not answer {string.Join(' ', arguments)}:\n{stderr}");
        }

        return JsonDocument.Parse(stdout);
    }
}
