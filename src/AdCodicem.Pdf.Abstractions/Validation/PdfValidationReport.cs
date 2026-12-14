using System.Collections.ObjectModel;
using System.Globalization;

namespace AdCodicem.Pdf.Validation;

/// <summary>What a validation profile found in a document: the findings in the order they were found, and
/// how many there were of each severity.</summary>
/// <remarks>
/// <para>
/// The report is bounded: it keeps at most <see cref="PdfValidatorOptions.FindingCapacity"/> findings, so a
/// hostile file with a fault in every object cannot make it grow without limit. The counts by severity, and
/// <see cref="Contains"/>, cover every finding, kept or not; <see cref="SuppressedCount"/> says how many were
/// not kept. What builds it is bounded alike: the validator writes no finding past those the report can keep — it
/// counts them —, so that a lower capacity also makes validating a hostile file cheaper, and the report is the same
/// whatever the capacity, but for the findings it keeps (#168). A count past what an <see langword="int"/> holds stays at
/// <see cref="int.MaxValue"/>, <see cref="SuppressedCount"/> included.
/// </para>
/// <para>
/// Two validations of the same document under the same profile give the same report: rules run in the
/// profile's order and report in the order they find, and nothing in a report depends on the time or on the
/// machine.
/// </para>
/// </remarks>
public sealed class PdfValidationReport
{
    private readonly HashSet<string> _ruleIds;
    private readonly IReadOnlyList<PdfValidationRuleId> _profileRuleIds;

    /// <summary>
    /// Initializes the report a validation under <paramref name="profile"/> would give that kept every finding of
    /// <paramref name="findings"/>: a caller's test builds with it what a substitute of <see cref="IPdfValidator"/> returns
    /// (ADR 64).
    /// </summary>
    /// <param name="profile">The profile the report names, such as <see cref="ValidationProfile.Structural"/>.</param>
    /// <param name="findings">The findings, in the order the report lists them; each is counted under its severity.</param>
    /// <param name="skippedRuleIds">The identifiers of the profile's rules that did not run, or null for none.</param>
    /// <remarks>
    /// The report keeps every finding: <see cref="SuppressedCount"/> is 0, and <see cref="Contains"/> answers true for the
    /// rule of each.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="profile"/> or <paramref name="findings"/> is null, or one of <paramref name="findings"/> is.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A finding's rule, or a skipped rule, is not one of <paramref name="profile"/>'s <see cref="ValidationProfile.RuleIds"/>;
    /// or a skipped rule reported a finding.
    /// </exception>
    public PdfValidationReport(
        ValidationProfile profile, IEnumerable<PdfValidationFinding> findings, IEnumerable<PdfValidationRuleId>? skippedRuleIds = null)
        : this(profile, Copy(profile, findings, skippedRuleIds, out var ruleIds, out var counts, out var skipped), ruleIds, counts[0], counts[1], counts[2], 0, skipped)
    {
    }

    internal PdfValidationReport(
        ValidationProfile profile,
        List<PdfValidationFinding> findings,
        HashSet<string> ruleIds,
        int errorCount,
        int warningCount,
        int informationCount,
        int suppressedCount,
        IReadOnlyList<PdfValidationRuleId> skippedRuleIds)
    {
        _profileRuleIds = profile.RuleIds;
        ProfileName = profile.Name;
        ProfileVersion = profile.Version;
        Findings = new ReadOnlyCollection<PdfValidationFinding>(findings);
        _ruleIds = ruleIds;
        ErrorCount = errorCount;
        WarningCount = warningCount;
        InformationCount = informationCount;
        SuppressedCount = suppressedCount;
        SkippedRuleIds = skippedRuleIds;
    }

    /// <summary>Gets the name of the profile the document was validated against, such as <c>structural</c>.</summary>
    public string ProfileName { get; }

    /// <summary>Gets the version of that profile.</summary>
    public int ProfileVersion { get; }

    /// <summary>
    /// Gets the identifiers of the profile's rules that did not run, in the profile's order: its content rules when
    /// <see cref="PdfValidatorOptions.IncludeContentRules"/> left them out, none otherwise. A rule skipped found nothing
    /// because it looked at nothing.
    /// </summary>
    public IReadOnlyList<PdfValidationRuleId> SkippedRuleIds { get; }

    /// <summary>Gets the findings kept, in the order they were found.</summary>
    public IReadOnlyList<PdfValidationFinding> Findings { get; }

    /// <summary>Gets the number of error findings, kept or not.</summary>
    public int ErrorCount { get; }

    /// <summary>Gets the number of warning findings, kept or not.</summary>
    public int WarningCount { get; }

    /// <summary>Gets the number of information findings, kept or not.</summary>
    public int InformationCount { get; }

    /// <summary>Gets the number of findings not kept because <see cref="PdfValidatorOptions.FindingCapacity"/> was reached.</summary>
    public int SuppressedCount { get; }

    /// <summary>
    /// Gets a value indicating whether the index holds in use part of the page tree the reader could not produce — its root, a
    /// node, or a node's array of kids —, as the validation's walk of the tree found: the repair derives the tree again where
    /// pages nothing reaches are found beside it (#865).
    /// </summary>
    internal bool PageTreeLostToIndex { get; init; }

    /// <summary>
    /// Gets a value indicating whether any finding is an error: the reader cannot vouch that it reads the document
    /// as it was written.
    /// </summary>
    public bool HasErrors => ErrorCount > 0;

    /// <summary>Gets a value indicating whether any finding is a warning.</summary>
    public bool HasWarnings => WarningCount > 0;

    /// <summary>Determines whether a rule reported anything, whether or not its findings were kept.</summary>
    /// <param name="ruleId">A rule's identifier, such as one of <see cref="PdfValidationRuleId"/>'s named values.</param>
    public bool Contains(PdfValidationRuleId ruleId) => _ruleIds.Contains(ruleId.Value);

    /// <summary>
    /// Gets the identifiers of the rules that reported anything, kept or not, in the order the profile runs them: the rules
    /// <see cref="Contains"/> answers true for.
    /// </summary>
    internal IReadOnlyList<PdfValidationRuleId> ReportingRuleIds
    {
        get
        {
            var reporting = new List<PdfValidationRuleId>(_ruleIds.Count);

            foreach (var id in _profileRuleIds)
            {
                if (_ruleIds.Contains(id.Value))
                {
                    reporting.Add(id);
                }
            }

            return reporting.AsReadOnly();
        }
    }

    /// <summary>
    /// Writes the report as one JSON object, as <c>validation-report-1.json</c> describes it: the schema, the profile, the
    /// counts, the rules that reported, the rules skipped and the findings kept, in the report's order, and nothing that
    /// depends on the time, the machine or the file's path.
    /// </summary>
    /// <param name="writer">Where to write; its options decide the layout and the escaping, and it is flushed, not disposed.</param>
    /// <remarks>
    /// The members are written in a fixed order, a location's members only where they are known. The rules that reported,
    /// <c>rules</c>, are the profile's <see cref="ValidationProfile.RuleIds"/> that <see cref="Contains"/> answers true for,
    /// in the profile's order. Written through a writer with the same options, the same document validated with the same
    /// options gives the same bytes.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="writer"/> is where no value can start, such as inside an object before a property's name.</exception>
    public void WriteJson(System.Text.Json.Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ValidationReportJson.Write(this, writer);
        writer.Flush();
    }

    /// <summary>
    /// Writes the report as JSON to <paramref name="stream"/>, in UTF-8 without a byte order mark, indented by two spaces,
    /// each line ended by a line feed whatever the platform, so that the same report gives the same bytes everywhere.
    /// </summary>
    /// <param name="stream">Where to write; left open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be written to.</exception>
    public void WriteJson(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var writer = new System.Text.Json.Utf8JsonWriter(stream, ValidationReportJson.Options);
        WriteJson(writer);
    }

    /// <summary>
    /// Copies what a caller gives the public constructor, checked against the profile, and counts the findings by severity:
    /// errors, warnings, then information.
    /// </summary>
    private static List<PdfValidationFinding> Copy(
        ValidationProfile profile,
        IEnumerable<PdfValidationFinding> findings,
        IEnumerable<PdfValidationRuleId>? skippedRuleIds,
        out HashSet<string> ruleIds,
        out int[] counts,
        out IReadOnlyList<PdfValidationRuleId> skipped)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(findings);

        var known = new HashSet<string>(profile.RuleIds.Select(id => id.Value), StringComparer.Ordinal);
        var kept = new List<PdfValidationFinding>();
        ruleIds = new HashSet<string>(StringComparer.Ordinal);
        counts = new int[3];

        foreach (var finding in findings)
        {
            ArgumentNullException.ThrowIfNull(finding, nameof(findings));

            if (!known.Contains(finding.RuleId.Value))
            {
                throw new ArgumentException($"The rule {finding.RuleId} is not one of the profile {profile.Name}'s.", nameof(findings));
            }

            kept.Add(finding);
            ruleIds.Add(finding.RuleId.Value);
            counts[finding.Severity switch
            {
                PdfValidationSeverity.Error => 0,
                PdfValidationSeverity.Warning => 1,
                _ => 2,
            }]++;
        }

        var skips = new List<PdfValidationRuleId>();

        foreach (var id in skippedRuleIds ?? [])
        {
            if (!known.Contains(id.Value))
            {
                throw new ArgumentException($"The rule {id} is not one of the profile {profile.Name}'s.", nameof(skippedRuleIds));
            }

            if (ruleIds.Contains(id.Value))
            {
                throw new ArgumentException($"The rule {id} reported a finding, so it ran.", nameof(skippedRuleIds));
            }

            skips.Add(id);
        }

        skipped = skips.AsReadOnly();
        return kept;
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{ProfileName} {ProfileVersion}: errors {ErrorCount}, warnings {WarningCount}, information {InformationCount}");
}
