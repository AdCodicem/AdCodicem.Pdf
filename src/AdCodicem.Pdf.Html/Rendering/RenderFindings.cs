using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>
/// Collects what a render finds: each thing once for each place, counted, and no more of them than the options keep. Of the others it counts the codes, of which
/// there are as many as the library has: a limit reached is known however much was found before.
/// </summary>
/// <param name="capacity">The most findings kept; those past it are counted.</param>
internal sealed class RenderFindings(int capacity)
{
    private readonly Dictionary<Key, int> _indexes = [];
    private readonly List<PdfRenderFinding> _findings = [];
    private readonly Dictionary<PdfDiagnosticCode, int> _suppressedOf = [];
    private int _suppressed;

    /// <summary>Records a finding.</summary>
    /// <param name="severity">How much it should worry the caller.</param>
    /// <param name="code">Its code.</param>
    /// <param name="message">What was found.</param>
    /// <param name="location">Where; null where it relates to no place of the document.</param>
    public void Record(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, HtmlLocation? location = null)
    {
        var key = new Key(code, location, message);

        if (_indexes.TryGetValue(key, out var index))
        {
            ref var found = ref CollectionsMarshal.AsSpan(_findings)[index];
            found = found with { Count = Added(found.Count, 1) };
        }
        else if (_findings.Count < capacity)
        {
            _indexes.Add(key, _findings.Count);
            _findings.Add(new PdfRenderFinding(severity, code, message, location));
        }
        else
        {
            _suppressed = Added(_suppressed, 1);
            ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(_suppressedOf, code, out _);
            count = Added(count, 1);
        }
    }

    /// <summary>Records what the document's writer reports, which relates to no place of the HTML.</summary>
    /// <param name="report">The writer's report.</param>
    public void Record(PdfOperationReport report)
    {
        foreach (var (diagnostic, _) in report.Diagnostics)
        {
            Record(diagnostic.Severity, diagnostic.Code, diagnostic.Message);
        }

        _suppressed = Added(_suppressed, report.SuppressedCount);
    }

    /// <summary>Gives what was found so far.</summary>
    public PdfRenderReport ToReport() => new(_findings, _suppressed, _suppressedOf);

    /// <summary>Adds to a count, which stops at the most an <see cref="int"/> holds: a document is as long as whoever wrote it wishes.</summary>
    private static int Added(int count, int more) => (int)Math.Min((long)count + more, int.MaxValue);

    private readonly record struct Key(PdfDiagnosticCode Code, HtmlLocation? Location, string Message);
}
