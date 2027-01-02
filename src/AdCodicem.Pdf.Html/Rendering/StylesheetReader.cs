using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Reads the stylesheets of a render into its rules, and those they import, each where it is imported.</summary>
/// <remarks>
/// A stylesheet named twice is loaded and parsed once, but its rules are in the list as often as it is named, as the cascade has it: two that each import the next
/// one twice would ask for billions. So what is bounded is how long the stylesheets of a set of rules are together, each counted as often as it is named: what they
/// are read into, tokens, rules and layers, follows it. What names one counts the address that one is relative to as well, which is resolved each time. What comes in
/// bytes counts them, before it is decoded: no encoding gives more characters, and one left out costs nothing, in whatever encoding it is asked.
/// </remarks>
internal sealed class StylesheetReader : ICssReport, IDisposable
{
    private readonly ResourceLoader _resources;
    private readonly LimitGuard _guard;
    private readonly RenderFindings _findings;
    private readonly CssConditions _conditions;

    /// <summary>The stylesheets loaded, by their address and the encoding they are decoded with, which what names them may decide.</summary>
    private readonly Dictionary<(string Address, string Encoding), Parsed> _trees = [];

    /// <summary>Those of them that the rules every section has were read from, which are in use to the end.</summary>
    private readonly Dictionary<(string Address, string Encoding), Parsed> _common = [];

    /// <summary>How long those of <see cref="_trees"/> are together.</summary>
    private long _held;

    /// <summary>The stylesheets being read, each imported by the one before it.</summary>
    private readonly Stack<Sheet> _importing = [];

    /// <summary>Makes the reader of a render.</summary>
    /// <param name="resources">What loads the stylesheets.</param>
    /// <param name="guard">The limits, and what is told when one is reached.</param>
    /// <param name="findings">Where what they have that is not read goes.</param>
    /// <param name="conditions">What answers their conditions.</param>
    public StylesheetReader(ResourceLoader resources, LimitGuard guard, RenderFindings findings, CssConditions conditions) =>
        (_resources, _guard, _findings, _conditions) = (resources, guard, findings, conditions);

    /// <summary>Gets how many stylesheets are held, to be read again where they are named again.</summary>
    internal int Held => _common.Count + _trees.Count;

    /// <summary>Gives whether what a <c>media</c> attribute conditions applies.</summary>
    /// <param name="media">The attribute; null where there is none, which conditions nothing.</param>
    /// <returns>Whether it does.</returns>
    public bool Applies(string? media) => media is null || _conditions.Media.Match(media);

    /// <summary>Reads a stylesheet a document names.</summary>
    /// <param name="address">Its address, as it is written.</param>
    /// <param name="from">The address of what names it.</param>
    /// <param name="location">Where it is named.</param>
    /// <param name="encoding">The encoding of the document, or the one the element that names it says it has.</param>
    /// <param name="rules">Where its rules go.</param>
    /// <param name="cancellationToken">Cancels the loading.</param>
    public async ValueTask ReadAsync(string address, ResourceAddress from, HtmlLocation location, string encoding, CssRuleSet rules, CancellationToken cancellationToken)
    {
        if (await LoadAsync(address, from, location, encoding, rules, cancellationToken).ConfigureAwait(false) is { } loaded)
        {
            await ReadAsync(loaded.Sheet, loaded.Address, rules, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Reads a stylesheet that is a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">What it was taken from.</param>
    /// <param name="from">The address its own are relative to.</param>
    /// <param name="encoding">The encoding it was written in, which those it imports have where they say no other.</param>
    /// <param name="rules">Where its rules go.</param>
    /// <param name="cancellationToken">Cancels the loading of those it imports.</param>
    public async ValueTask ReadAsync(string text, CssSource source, ResourceAddress from, string encoding, CssRuleSet rules, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (text.Length == 0 || !HasRoom("A stylesheet", text.Length, rules, new HtmlLocation(source.Name, source.Line, source.Column)))
        {
            return;
        }

        var tree = CssParser.ParseStylesheet(text, source, this);
        rules.Keep(tree);
        await ReadAsync(new Parsed(tree, encoding, null), from, rules, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a stylesheet of the options that is a file. Where it imports itself, it is the one being read.</summary>
    /// <param name="bytes">What the file has.</param>
    /// <param name="path">Its path, as the application gave it.</param>
    /// <param name="address">Its address, which those it imports are relative to.</param>
    /// <param name="rules">Where its rules go.</param>
    /// <param name="cancellationToken">Cancels the loading of those it imports.</param>
    public async ValueTask ReadFileAsync(ReadOnlyMemory<byte> bytes, string path, ResourceAddress address, CssRuleSet rules, CancellationToken cancellationToken)
    {
        if (Parse(address.Text, bytes, string.Empty, path, rules, new HtmlLocation(path, 1, 1)) is { } parsed)
        {
            await ReadAsync(parsed, address, rules, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Keeps the stylesheets loaded so far to the end of the render: rules read from them are in use as long.</summary>
    public void KeepLoaded()
    {
        foreach (var (key, sheet) in _trees)
        {
            _common.Add(key, sheet);
        }

        _trees.Clear();
        _held = 0;
    }

    /// <summary>
    /// Gives back the stylesheets loaded since <see cref="KeepLoaded"/> where they are longer together than those of a set of rules may be: each section of a document may name others. Call it
    /// when no set of rules read from them is in use.
    /// </summary>
    public void EndPart()
    {
        if (_held > _guard.Limits.MaxTotalStylesheetLength)
        {
            GiveBack(_trees);
            _held = 0;
        }
    }

    /// <inheritdoc/>
    public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column) =>
        _findings.Record(severity, code, message, new HtmlLocation(source.Name, line, column));

    /// <inheritdoc/>
    public void Dispose()
    {
        GiveBack(_trees);
        GiveBack(_common);
        _held = 0;
    }

    private static void GiveBack(Dictionary<(string Address, string Encoding), Parsed> trees)
    {
        foreach (var sheet in trees.Values)
        {
            sheet.Tree.Dispose();
        }

        trees.Clear();
    }

    private async ValueTask ReadAsync(Parsed parsed, ResourceAddress address, CssRuleSet rules, CancellationToken cancellationToken)
    {
        _importing.Push(new Sheet(new CssRuleReader(parsed.Tree, _conditions, rules.Layers.None, rules, this), address, parsed.Address, parsed.Encoding));

        while (_importing.TryPeek(out var sheet))
        {
            if (sheet.Reader.ReadOn(cancellationToken) is not { } import)
            {
                _importing.Pop();
                continue;
            }

            var location = new HtmlLocation(sheet.Reader.Tree.Source.Name, import.Line, import.Column);

            if (_importing.Count > _guard.Limits.MaxImportDepth)
            {
                ReportDepth(location);
            }
            else if (await LoadAsync(import.Address, sheet.Address, location, sheet.Encoding, rules, cancellationToken).ConfigureAwait(false) is { } loaded)
            {
                _importing.Push(new Sheet(new CssRuleReader(loaded.Sheet.Tree, _conditions, import.Layer, rules, this), loaded.Address, loaded.Sheet.Address, loaded.Sheet.Encoding));
            }
        }
    }

    /// <summary>Loads a stylesheet, and parses it the first time.</summary>
    private async ValueTask<(Parsed Sheet, ResourceAddress Address)?> LoadAsync(
        string address, ResourceAddress from, HtmlLocation location, string encoding, CssRuleSet rules, CancellationToken cancellationToken)
    {
        if (address.Length == 0 || !HasRoom($"The stylesheet {AddressQuote.Of(address)}", LengthOf(from), rules, location))
        {
            return null;
        }

        if (await _resources.LoadAsync(address, from, HtmlResourceKind.Stylesheet, location, cancellationToken).ConfigureAwait(false) is not { } resource)
        {
            return null;
        }

        var name = AddressQuote.Of(resource.Address.Text);

        // What is not said to be anything else is taken for what it is named for (Cascade 5, section 2.3). That a page with no doctype takes any other type is not followed.
        if (resource.MediaType is { } type && !type.Value.Equals("text/css", StringComparison.OrdinalIgnoreCase))
        {
            _findings.Record(
                PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.ResourceTypeMismatch, $"The resource {name} is not applied: it is {type.Value}, and a stylesheet is text/css.", location);
            return null;
        }

        if (_importing.Any(sheet => sheet.OwnAddress == resource.Address.Text))
        {
            _findings.Record(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.ResourceRefused, $"The resource {name} is refused: It imports itself, directly or through another.", location);
            return null;
        }

        // One in a data: address is part of what names it, and may differ in each section: it goes with the rules read from it.
        var parsed = resource.Address is DataAddress
            ? ParseData(resource, AddressQuote.NameOf(resource.Address.Text), encoding, rules, location)
            : Parse(resource.Address.Text, resource.Bytes, encoding, AddressQuote.NameOf(resource.Address.Text), rules, location);

        return parsed is null ? null : (parsed, resource.Address);
    }

    /// <summary>Parses what came from an address, the first time it does.</summary>
    /// <returns>The stylesheet; null where there is no room for it.</returns>
    private Parsed? Parse(string address, ReadOnlyMemory<byte> bytes, string encoding, string name, CssRuleSet rules, HtmlLocation location)
    {
        var key = (address, CssEncoding.EncodingOf(bytes.Span, documentLabel: encoding).WebName);

        var isHeld = _common.TryGetValue(key, out var parsed) || _trees.TryGetValue(key, out parsed);

        if (!HasRoom($"The stylesheet {name}", bytes.Length, rules, location))
        {
            return null;
        }

        if (!isHeld)
        {
            var tree = CssParser.ParseStylesheet(CssEncoding.Decode(bytes.Span, documentLabel: encoding), new CssSource(name), this);
            parsed = new Parsed(tree, key.WebName, address);
            _trees.Add(key, parsed);
            _held += bytes.Length;
        }

        return parsed;
    }

    private Parsed? ParseData(LoadedResource resource, string name, string encoding, CssRuleSet rules, HtmlLocation location)
    {
        if (!HasRoom($"The stylesheet {name}", resource.Bytes.Length, rules, location))
        {
            return null;
        }

        var tree = CssParser.ParseStylesheet(CssEncoding.Decode(resource.Bytes.Span, resource.Charset, encoding), new CssSource(name), this);
        rules.Keep(tree);
        return new Parsed(tree, CssEncoding.EncodingOf(resource.Bytes.Span, resource.Charset, encoding).WebName, null);
    }

    /// <summary>Gives how long an address is to what is resolved against it: nothing is, against one that holds data or leads nowhere.</summary>
    private static int LengthOf(ResourceAddress from) => from switch
    {
        DataAddress or RefusedAddress or UnreadableAddress => 0,
        PlacedAddress or FileAddress or OtherAddress => from.Text.Length,
    };

    /// <summary>Counts a stylesheet among those of a set of rules, where there is room for it.</summary>
    private bool HasRoom(string what, int length, CssRuleSet rules, HtmlLocation location)
    {
        var limit = _guard.Limits.MaxTotalStylesheetLength;

        if (length > limit - rules.Length)
        {
            _guard.Report(
                PdfDiagnosticCode.LimitStylesheetTotalLength,
                nameof(PdfRenderLimits.MaxTotalStylesheetLength),
                limit,
                string.Create(CultureInfo.InvariantCulture, $"{what} takes the length of those that apply with it, and of the addresses they are relative to, past {limit}: it is left out."),
                location);
            return false;
        }

        rules.Length += length;
        return true;
    }

    private void ReportDepth(HtmlLocation location)
    {
        var limit = _guard.Limits.MaxImportDepth;
        _guard.Report(
            PdfDiagnosticCode.LimitImportDepth,
            nameof(PdfRenderLimits.MaxImportDepth),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"Stylesheets import one another more than {limit} deep: the one named here is left out."),
            location);
    }

    /// <summary>A stylesheet being read.</summary>
    /// <param name="Reader">Its rules.</param>
    /// <param name="Address">The address its own are relative to.</param>
    /// <param name="OwnAddress">The address it came from; null where no address leads to it, and it cannot import itself.</param>
    /// <param name="Encoding">The encoding of those it imports, where they say no other.</param>
    private sealed record Sheet(CssRuleReader Reader, ResourceAddress Address, string? OwnAddress, string Encoding);

    /// <summary>A stylesheet parsed.</summary>
    /// <param name="Tree">What it says.</param>
    /// <param name="Encoding">The encoding it was decoded with.</param>
    /// <param name="Address">The address it came from; null for a text, and what a <c>data:</c> address holds.</param>
    private sealed record Parsed(CssSyntaxTree Tree, string Encoding, string? Address);
}
