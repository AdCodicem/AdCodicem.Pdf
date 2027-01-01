using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pyHanko as a referee: what each embedded signature's byte range covers (<c>Referees/pyhanko_referee.py</c>).</summary>
/// <remarks>
/// No trust is needed and none is checked: <c>evaluate_signature_coverage()</c> says how much of the file a signature
/// covers, which an incremental update must leave as it was. A document pyHanko cannot read — a signature whose
/// contents are no CMS structure, as the unsigned placeholder's — throws, with what it said.
/// </remarks>
public sealed class PyHankoReferee(PythonRefereeContainer container)
{
    /// <summary>Gives each embedded signature, in the file's order, with its byte range and its coverage.</summary>
    public async Task<IReadOnlyList<PyHankoSignature>> CoverageAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "coverage", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not evaluate the signatures of {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        var signatures = new List<PyHankoSignature>();

        foreach (var signature in answer.RootElement.GetProperty("signatures").EnumerateArray())
        {
            var range = new List<long>();

            foreach (var value in signature.GetProperty("byteRange").EnumerateArray())
            {
                range.Add(value.GetInt64());
            }

            signatures.Add(new PyHankoSignature(
                signature.GetProperty("field").GetString()!,
                range,
                Enum.Parse<PyHankoCoverage>(signature.GetProperty("coverage").GetString()!.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true)));
        }

        return signatures;
    }

    /// <summary>
    /// Gives each signature field's value as pyHanko reads it, decrypted with <paramref name="password"/> when the file is
    /// encrypted: its field, the revision it closes (<c>signed_revision</c>) and its coverage
    /// (<c>evaluate_signature_coverage()</c>, in pyHanko's names), each null where pyHanko cannot tell it.
    /// </summary>
    public async Task<IReadOnlyList<(string Field, int? Revision, string? Coverage)>> SignaturesAsync(string path, string? password = null)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "signatures", container.Map(path), password ?? string.Empty).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not list the signatures of {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        var signatures = new List<(string Field, int? Revision, string? Coverage)>();

        foreach (var signature in answer.RootElement.GetProperty("signatures").EnumerateArray())
        {
            var revision = signature.GetProperty("revision");
            signatures.Add((
                signature.GetProperty("field").GetString()!,
                revision.ValueKind == JsonValueKind.Null ? null : revision.GetInt32(),
                signature.GetProperty("coverage").GetString()));
        }

        return signatures;
    }

    /// <summary>
    /// Gives how many revisions pyHanko's cross-reference reader counts (<c>XRefCache.total_revisions</c>); null for a file
    /// it cannot read.
    /// </summary>
    public async Task<int?> RevisionsAsync(string path)
    {
        var (exitCode, stdout, _) = await container.RunScriptAsync("pyhanko_referee.py", "revisions", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            return null;
        }

        using var answer = JsonDocument.Parse(stdout);
        return answer.RootElement.GetProperty("revisions").GetInt32();
    }

    /// <summary>
    /// Gives each embedded signature's field and the level pyHanko's default difference policy gives what follows it —
    /// <c>NONE</c> to <c>OTHER</c>, or <c>SUSPICIOUS</c> —, in the file's order; null where pyHanko cannot read the file, a
    /// signature's CMS it cannot parse included.
    /// </summary>
    public async Task<IReadOnlyList<(string Field, string Level)>?> ModificationsAsync(string path)
    {
        var (exitCode, stdout, _) = await container.RunScriptAsync("pyhanko_referee.py", "modifications", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            return null;
        }

        using var answer = JsonDocument.Parse(stdout);
        var levels = new List<(string Field, string Level)>();

        foreach (var signature in answer.RootElement.GetProperty("signatures").EnumerateArray())
        {
            levels.Add((signature.GetProperty("field").GetString()!, signature.GetProperty("level").GetString()!));
        }

        return levels;
    }

    /// <summary>
    /// Gives each embedded signature's field, whether its digest matches the bytes it covers (<c>intact</c>) and whether its
    /// signature value checks against its certificate (<c>valid</c>), in the file's order, trust left aside: a document time
    /// stamp is validated as one.
    /// </summary>
    public async Task<IReadOnlyList<(string Field, bool Intact, bool Valid)>> IntegrityAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "integrity", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not validate the signatures of {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        return Integrity(answer.RootElement.GetProperty("signatures"));
    }

    /// <summary>
    /// Gives each file of the document's <c>/EmbeddedFiles</c> name tree, as pikepdf takes it out, by name: its length and
    /// the integrity of each signature it embeds, as <see cref="IntegrityAsync"/> gives it.
    /// </summary>
    public async Task<IReadOnlyList<(string Name, long Length, IReadOnlyList<(string Field, bool Intact, bool Valid)> Signatures)>> AttachedAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "attached", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not validate the files attached to {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        var attached = new List<(string Name, long Length, IReadOnlyList<(string Field, bool Intact, bool Valid)> Signatures)>();

        foreach (var file in answer.RootElement.GetProperty("attachments").EnumerateArray())
        {
            attached.Add((file.GetProperty("name").GetString()!, file.GetProperty("length").GetInt64(), Integrity(file.GetProperty("signatures"))));
        }

        return attached;
    }

    /// <summary>Gives the file as pyHanko certifies it.</summary>
    /// <param name="path">The file.</param>
    /// <param name="permission">What it then allows (DocMDP, P): 1, no change; 2, fields filled in and signed; 3, annotations too.</param>
    public async Task<byte[]> CertifiedAsync(string path, int permission = 3)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "certify", container.Map(path), permission.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not certify {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        return answer.RootElement.GetProperty("file").GetBytesFromBase64();
    }

    /// <summary>
    /// Gives the numbers of the objects pyHanko finds changed after the one signature of a file without a rule that explains it: its default policy has none for annotations.
    /// </summary>
    public async Task<IReadOnlyList<int>> UnexplainedAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "unexplained", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not compare the revisions of {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        return [.. answer.RootElement.GetProperty("signatures").EnumerateArray().Single().GetProperty("objects").EnumerateArray().Select(static number => number.GetInt32())];
    }

    private static List<(string Field, bool Intact, bool Valid)> Integrity(JsonElement signatures)
    {
        var found = new List<(string Field, bool Intact, bool Valid)>();

        foreach (var signature in signatures.EnumerateArray())
        {
            found.Add((signature.GetProperty("field").GetString()!, signature.GetProperty("intact").GetBoolean(), signature.GetProperty("valid").GetBoolean()));
        }

        return found;
    }
}
