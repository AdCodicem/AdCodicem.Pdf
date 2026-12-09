using System.Text.Json.Serialization;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// One signature of a corpus document as pyHanko evaluates it (M04), written by <c>build_corpus.py</c>, never by our
/// reader: its field, the revision it closes, its coverage and the modification level of what follows.
/// </summary>
/// <remarks>
/// Coverage, modification level and the FieldMDP action are pyHanko's own names (<c>ENTIRE_REVISION</c>,
/// <c>FORM_FILLING</c>), the DocMDP permission its number; the kind is the file's. A usage-rights signature, which pyHanko does not enumerate, has its
/// coverage taken from the file's <c>%%EOF</c> positions, and says so in <see cref="Referee"/>.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusSignature
{
    /// <summary>The signature field's fully qualified name; null for usage rights, which no field holds.</summary>
    public string? Field { get; init; }

    /// <summary><c>approval</c>, <c>certification</c>, <c>document-timestamp</c> or <c>usage-rights</c>.</summary>
    public required string Kind { get; init; }

    /// <summary><c>pyhanko</c>, or <c>eof-positions</c> for usage rights.</summary>
    public required string Referee { get; init; }

    /// <summary>The <c>/Perms</c> key of a usage-rights signature: <c>UR3</c> or <c>UR</c>.</summary>
    public string? PermsKey { get; init; }

    /// <summary>
    /// The revision the signature closes, counted from 0 as pyHanko counts them (<c>signed_revision</c>): for usage
    /// rights held directly, the revision whose <c>startxref</c> ends its byte range, the last one for a range over the
    /// whole file; null where neither tells.
    /// </summary>
    public int? Revision { get; init; }

    /// <summary>The <c>/ByteRange</c> as written, when every item is an integer.</summary>
    public long[]? ByteRange { get; init; }

    /// <summary>
    /// pyHanko's coverage: <c>UNCLEAR</c>, <c>CONTIGUOUS_BLOCK_FROM_START</c>, <c>ENTIRE_REVISION</c> or
    /// <c>ENTIRE_FILE</c>; null where pyHanko evaluates nothing (<see cref="NotEvaluated"/>).
    /// </summary>
    public string? Coverage { get; init; }

    /// <summary>The DocMDP permission pyHanko reads for the signature, 1 to 3.</summary>
    public int? DocMdp { get; init; }

    /// <summary>The FieldMDP lock pyHanko reads for the signature.</summary>
    public CorpusFieldLock? FieldMdp { get; init; }

    /// <summary>
    /// pyHanko's modification level of what follows the signature, under its default policy: <c>NONE</c>,
    /// <c>LTA_UPDATES</c>, <c>FORM_FILLING</c>, <c>ANNOTATIONS</c>, <c>OTHER</c>, or <c>SUSPICIOUS</c> where it finds a
    /// change it cannot explain (<see cref="ModificationNote"/>).
    /// </summary>
    public string? ModificationLevel { get; init; }

    /// <summary>pyHanko's message for a suspicious modification.</summary>
    public string? ModificationNote { get; init; }

    /// <summary>Why pyHanko gives no modification level.</summary>
    public string? NotAnalyzed { get; init; }

    /// <summary>Why pyHanko evaluates nothing of the signature.</summary>
    public string? NotEvaluated { get; init; }

    /// <summary>Where the library's coverage, index of the revision closed, or level of what follows differs from pyHanko's, and why.</summary>
    public CorpusSignatureDisagreement? Disagreement { get; init; }

    /// <summary>The level the library must give what follows the signature: pyHanko's, unless a disagreement says otherwise.</summary>
    [JsonIgnore]
    public string? ExpectedModificationLevel =>
        Disagreement is { NotAnalyzed: true } ? null : Disagreement?.ModificationLevel ?? ModificationLevel;

    /// <summary>The coverage the library must report, in pyHanko's names: pyHanko's, unless a disagreement says otherwise.</summary>
    [JsonIgnore]
    public string? ExpectedCoverage => Disagreement?.Coverage ?? Coverage;

    /// <summary>The revision the library must report the signature closes: pyHanko's, unless a disagreement says otherwise.</summary>
    [JsonIgnore]
    public int? ExpectedRevision => Disagreement is { ClosesNone: true } ? null : Disagreement?.Revision ?? Revision;
}

/// <summary>A FieldMDP lock as pyHanko reads it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusFieldLock
{
    /// <summary><c>ALL</c>, <c>INCLUDE</c> or <c>EXCLUDE</c>.</summary>
    public required string Action { get; init; }

    /// <summary>The fields the lock includes or excludes.</summary>
    public string[]? Fields { get; init; }
}

/// <summary>
/// Where the library's answer for a signature differs from pyHanko's: the index of the revision it closes, or the level of
/// what follows it, where pyHanko's default policy cannot judge the change.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusSignatureDisagreement
{
    /// <summary>The library's index, where it differs.</summary>
    public int? Revision { get; init; }

    /// <summary>
    /// The library's coverage, in pyHanko's names, where it differs: the revision the range ends with placed the dictionary,
    /// where pyHanko reads its newest definition.
    /// </summary>
    public string? Coverage { get; init; }

    /// <summary>Whether the signature closes no revision, its coverage malformed or partial, whatever pyHanko names.</summary>
    public bool ClosesNone { get; init; }

    /// <summary>The library's level of what follows the signature, in pyHanko's names, where it differs.</summary>
    public string? ModificationLevel { get; init; }

    /// <summary>Whether the library gives what follows no level, the coverage leaving nothing to compare.</summary>
    public bool NotAnalyzed { get; init; }

    /// <summary>Why it differs from pyHanko's.</summary>
    public required string Reason { get; init; }
}

/// <summary>Where the library's count of revisions differs from pyHanko's.</summary>
/// <remarks>
/// Computed by <c>build_corpus.py</c> from pyHanko's sections and the file's linearization dictionary: a linearized
/// file's first-page section and its main section are one revision.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusRevisionsDisagreement
{
    /// <summary>The library's count.</summary>
    public required int Revisions { get; init; }

    /// <summary>Why it differs from pyHanko's.</summary>
    public required string Reason { get; init; }
}

/// <summary>Where a derived corpus document comes from.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusDerivation
{
    /// <summary>The source document's path under <c>tests/corpus</c>, an entry of the manifest.</summary>
    public required string File { get; init; }

    /// <summary>The function of <c>build_corpus.py</c> that makes the variant from its source.</summary>
    public required string Transformation { get; init; }
}
