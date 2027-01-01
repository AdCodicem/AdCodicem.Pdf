using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>
/// Loads the resources of a render, and is the only thing that does: each is asked of the places allowed in their order, once, held until the render ends, and
/// reported where it does not come.
/// </summary>
/// <remarks>Used by one render, a call at a time. What a document asks for is its author's choice: how many, how long and where they are bounded is here.</remarks>
internal sealed class ResourceLoader
{
    private const string PastTotal = "takes the resources of the document past";

    private readonly LimitGuard _guard;
    private readonly RenderFindings _findings;
    private readonly IResourcePlace[] _places;

    /// <summary>What became of each resource asked for. The kind counts: a resolver may give as an image what it refuses to attach.</summary>
    /// <remarks>So does whether the address resolves: one that does not is as it was written, which may be what another resolves to.</remarks>
    private readonly Dictionary<(string Address, bool IsResolved, HtmlResourceKind Kind), Entry> _entries = [];

    private readonly List<HtmlResourceUse> _uses = [];
    private long _length;
    private bool _isFull;

    /// <summary>Makes the loader of a render.</summary>
    /// <param name="options">The places allowed.</param>
    /// <param name="guard">The limits, and what is told when one is reached.</param>
    /// <param name="findings">Where what does not come is reported.</param>
    public ResourceLoader(HtmlResourceOptions options, LimitGuard guard, RenderFindings findings)
    {
        (_guard, _findings) = (guard, findings);
        _places = [.. options.Places.Select(static place => (IResourcePlace)(place switch
        {
            HtmlFolderPlace folder => new FolderPlace(folder.Path),
            HtmlEmbeddedPlace embedded => new EmbeddedPlace(embedded.Assembly, embedded.Prefix),
            HtmlResolverPlace own => new ResolverPlace(own.Resolver),
        }))];
    }

    /// <summary>Gets the resources asked for so far, in their order; not what a <c>data:</c> address holds, nor what has no address a place could be asked for.</summary>
    public IReadOnlyList<HtmlResourceUse> Uses => _uses;

    /// <summary>Loads a resource.</summary>
    /// <param name="text">Its address, as it is written.</param>
    /// <param name="from">The address of what names it.</param>
    /// <param name="kind">What it is for.</param>
    /// <param name="location">Where it is named.</param>
    /// <param name="cancellationToken">Cancels the loading.</param>
    /// <returns>The resource; null where it does not come, which is reported, or where the address is empty, which asks for nothing.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    public async ValueTask<LoadedResource?> LoadAsync(string text, ResourceAddress from, HtmlResourceKind kind, HtmlLocation location, CancellationToken cancellationToken)
    {
        if (text.Length == 0)
        {
            // Neither HTML nor CSS asks for anything there.
            return null;
        }

        // A document may name what is not loaded as often as it has room for.
        cancellationToken.ThrowIfCancellationRequested();
        var address = AddressResolver.Resolve(text, from);

        if (address is DataAddress data)
        {
            // It is part of what names it, whose length is bounded: it is asked of nobody, and counted by nothing.
            var decoded = DataDecoder.Decode(data);

            if (decoded is null)
            {
                Report(PdfDiagnosticCode.ResourceFailed, "could not be loaded", address, "It is no data: address that can be decoded.", location);
            }

            return decoded;
        }

        var key = (address.Text, address is not (RefusedAddress or UnreadableAddress), kind);

        if (!_entries.TryGetValue(key, out var entry))
        {
            if (_entries.Count >= _guard.Limits.MaxResourceCount)
            {
                ReportCount(location);
                return null;
            }

            if (address is RefusedAddress or UnreadableAddress)
            {
                // Nobody is asked: the findings alone say so.
                entry = new NotCome(new HtmlResourceRefused(address is RefusedAddress refused ? refused.Reason : "It is no address."));
            }
            else
            {
                var request = new HtmlResourceRequest((HtmlResourceAddress)address.Text, kind, location);
                entry = await AskAsync(address, request, cancellationToken).ConfigureAwait(false);
                _uses.Add(new HtmlResourceUse(request, entry.Outcome));
            }

            _entries.Add(key, entry);
        }

        if (entry is NotCome)
        {
            Report(entry.Outcome, address, location);
        }

        return entry switch
        {
            Came came => came.Resource,
            NotCome or TooLong => null,
        };
    }

    private async ValueTask<Entry> AskAsync(ResourceAddress address, HtmlResourceRequest request, CancellationToken cancellationToken)
    {
        var isMissing = false;

        foreach (var place in _places)
        {
            switch (await place.AskAsync(address, request, cancellationToken).ConfigureAwait(false))
            {
                case HtmlResourceContent content:
                    await using (content.Stream.ConfigureAwait(false))
                    {
                        return await ReadAsync(address, content, request.Location, cancellationToken).ConfigureAwait(false);
                    }

                case HtmlResourceRefused answer:
                    return new NotCome(answer);

                case HtmlResourceFailed answer:
                    return new NotCome(answer);

                case HtmlResourceMissing:
                    isMissing = true;
                    break;

                case ResourceElsewhere or null:
                    break;
            }
        }

        return new NotCome(isMissing ? new HtmlResourceMissing() : new HtmlResourceRefused(address switch
        {
            FileAddress => "It is a file outside every folder allowed.",
            OtherAddress other => $"No place allowed answers for the scheme {AddressQuote.Of(other.Uri.Scheme)}.",
            PlacedAddress or DataAddress or RefusedAddress or UnreadableAddress => "No place is allowed to load resources from.",
        }));
    }

    private async ValueTask<Entry> ReadAsync(ResourceAddress address, HtmlResourceContent content, HtmlLocation location, CancellationToken cancellationToken)
    {
        var limits = _guard.Limits;
        var left = limits.MaxTotalResourceLength - _length;
        byte[]? bytes;

        try
        {
            bytes = await BoundedRead.ReadAsync(content.Stream, (int)Math.Min(limits.MaxResourceLength, left), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return new NotCome(new HtmlResourceFailed("It could not be read to its end."));
        }

        if (bytes is not null)
        {
            _length += bytes.Length;
            return new Came(new HtmlResourceLoaded(bytes.Length, content.MediaType), new LoadedResource(address, bytes, content.MediaType));
        }

        var (code, name, limit, what) = limits.MaxResourceLength <= left
            ? (PdfDiagnosticCode.LimitResourceLength, nameof(PdfRenderLimits.MaxResourceLength), limits.MaxResourceLength, "is longer than")
            : (PdfDiagnosticCode.LimitResourceTotalLength, nameof(PdfRenderLimits.MaxTotalResourceLength), limits.MaxTotalResourceLength, PastTotal);

        ReportLength(code, name, limit, what, address, location);
        return new TooLong(new HtmlResourceRefused($"It {what} {nameof(PdfRenderLimits)}.{name}."));
    }

    private void Report(HtmlResourceOutcome outcome, ResourceAddress address, HtmlLocation location)
    {
        switch (outcome)
        {
            case HtmlResourceRefused refused:
                Report(PdfDiagnosticCode.ResourceRefused, "is refused", address, refused.Reason, location);
                break;

            case HtmlResourceMissing:
                Report(PdfDiagnosticCode.ResourceNotFound, "is not found", address, "No place allowed has it.", location);
                break;

            case HtmlResourceFailed failed:
                Report(PdfDiagnosticCode.ResourceFailed, "could not be loaded", address, failed.Reason, location);
                break;

            case HtmlResourceLoaded or null:
                break;
        }
    }

    private void Report(PdfDiagnosticCode code, string what, ResourceAddress address, string reason, HtmlLocation location) =>
        _findings.Record(PdfDiagnosticSeverity.Warning, code, $"The resource {AddressQuote.Of(address.Text)} {what}: {reason}", location);

    private void ReportLength(PdfDiagnosticCode code, string name, int limit, string what, ResourceAddress address, HtmlLocation location) =>
        _guard.Report(code, name, limit, string.Create(CultureInfo.InvariantCulture, $"The resource {AddressQuote.Of(address.Text)} {what} {limit} bytes: it is left out."), location);

    private void ReportCount(HtmlLocation location)
    {
        // Once: a document may name as many more as it has room for.
        if (!_isFull)
        {
            _isFull = true;
            var limit = _guard.Limits.MaxResourceCount;
            _guard.Report(
                PdfDiagnosticCode.LimitResourceCount,
                nameof(PdfRenderLimits.MaxResourceCount),
                limit,
                string.Create(CultureInfo.InvariantCulture, $"The document asks for more than {limit} resources: those after are left out."),
                location);
        }
    }

    /// <summary>What became of a resource.</summary>
    /// <param name="Outcome">What the result says of it.</param>
    private closed record Entry(HtmlResourceOutcome Outcome);

    /// <summary>It came.</summary>
    private sealed record Came(HtmlResourceOutcome Outcome, LoadedResource Resource) : Entry(Outcome);

    /// <summary>It did not come, which is reported at each place that names it.</summary>
    private sealed record NotCome(HtmlResourceOutcome Outcome) : Entry(Outcome);

    /// <summary>It came and was left out for its length, which is reported once.</summary>
    private sealed record TooLong(HtmlResourceOutcome Outcome) : Entry(Outcome);
}
